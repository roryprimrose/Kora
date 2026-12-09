using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Commands;
using InstructionMutationAnswer = Kora.Application.Definitions.IInstructionMutationReview.Answer;

namespace Kora.Application.Definitions;

public sealed partial class OwnedInstructionEditorActions(
    IOwnedInstructionStore store, InstructionControlAdmission admission,
    InstructionRevisionCatalogue revisions, ArtifactCatalogue catalogue, ISecurityAuditLog auditLog,
    BuiltInCommandRouter controls, ArtifactKind kind = ArtifactKind.Instruction)
{
    public ArtifactKind Kind { get; } = ValidateKind(kind);

    private static ArtifactKind ValidateKind(ArtifactKind value)
    {
        _ = OwnedDefinitionKind.DirectoryName(value);
        return value;
    }

    private bool Matches(ArtifactDefinition candidate, string name) =>
        candidate.Kind == Kind && string.Equals(candidate.OwnedInstructionName, name, StringComparison.Ordinal);

    public bool IsRefinementSourceObserved(OwnedInstructionSnapshot original) =>
        Kind == ArtifactKind.Instruction && !catalogue.IsReloadUnavailable
        && catalogue.Candidates.Any(candidate => Matches(candidate, original.Name)
            && string.Equals(candidate.OwnedInstructionRevision, original.Revision, StringComparison.Ordinal)
            && string.Equals(candidate.Digest, original.Document.Definition.Digest, StringComparison.Ordinal));

    public Task<OwnedInstructionSnapshot?> Inspect(string name, Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (_, _, _, admitted) => await store.Read(name, admitted).ConfigureAwait(false), token);

    public ArtifactFileDocument Validate(string name, string text, bool bom)
    {
        OwnedInstructionNames.WriteName(name);
        var document = ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(text, bom),
            Kind, "kora-profile", name);
        document.RequireEditableInstruction();
        ValidateProposal(document, name, catalogue.Candidates);
        return document;
    }

    public ArtifactFileDocument PrepareSave(string name, OwnedInstructionSnapshot? original, string draft)
    {
        var document = ArtifactFileDocument.PrepareOwnedSave(Kind, name, original, draft);
        ValidateProposal(document, name, catalogue.Candidates);
        return document;
    }

    private void ValidateProposal(ArtifactFileDocument document, string name, IReadOnlyList<ArtifactDefinition> candidates)
    {
        ArtifactPublicationValidation.RequireUnshadowed(document.Definition,
            candidates.Where(item => !Matches(item, name)).ToArray(), controls);
    }

    public Task<InstructionWriteResult> Save(string name, OwnedInstructionSnapshot? expected,
        ArtifactFileDocument? replacement, Func<CancellationToken, Task<bool>> exactConfirmation,
        Func<bool> eligible, CancellationToken token,
        Func<CancellationToken, Task<InstructionMutationAnswer>>? answerConfirmation = null) =>
        admission.Run(eligible, async (request, session, current, admitted) =>
        {
            if (expected is not null && expected.Document.Definition.Kind != Kind
                || replacement is not null && replacement.Definition.Kind != Kind)
            { throw new InvalidDataException("The exact mutation belongs to a different owned kind."); }
            var answer = answerConfirmation is null
                ? null : await answerConfirmation(admitted).ConfigureAwait(false);
            if (answer is null ? !await exactConfirmation(admitted).ConfigureAwait(false) : !answer.Accepted)
            { return new InstructionWriteResult(false, false, false, expected); }
            admitted.ThrowIfCancellationRequested();
            await admission.Publish(request, session, current, static () => true, admitted, answer).ConfigureAwait(false);
            using var commit = answer?.BeginCommit();
            var audit = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ConfigurationWrite,
                replacement is null ? Kind == ArtifactKind.Instruction ? "definition.instruction.delete" : "definition.prompt.delete"
                    : Kind == ArtifactKind.Instruction ? "definition.instruction.save" : "definition.prompt.save",
                SecurityAuditOutcome.Requested, (answer?.CommitOrigin(request.Origin) ?? request.Origin) == RequestOrigin.ActivatedVoice
                    ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
                Kind == ArtifactKind.Instruction ? "definition.owned-instruction" : "definition.owned-prompt");
            auditLog.Write(audit);
            var unchanged = expected is not null && replacement is not null
                && string.Equals(expected.Document.Definition.Digest, replacement.Definition.Digest, StringComparison.Ordinal);
            var publicationObserved = false;
            // Hold before any physical publication; failed/uncertain saves never leave old guidance current.
            try
            {
                if (!unchanged) { HoldRevision(name); }
                bool WriteCurrent() => current() && (answer is null || answer.IsCurrent());
                var result = await store.Write(name, expected, replacement, WriteCurrent,
                    operation => admission.Publish(request, session, WriteCurrent, operation, admitted, answer).AsTask(), admitted).ConfigureAwait(false);
                publicationObserved = result.Published;
                await admission.Publish(request, session, current, static () => true, admitted, answer).ConfigureAwait(false);
                if (result.Conflict) { HoldRevision(name); }
                auditLog.Write(audit.WithOutcome(result.Conflict ? SecurityAuditOutcome.Failed : SecurityAuditOutcome.Succeeded,
                    result.Conflict ? "base-conflict" : null));
                commit?.Complete(result.Conflict ? Kora.Core.Diagnostics.HostOperationOutcome.Failed : Kora.Core.Diagnostics.HostOperationOutcome.Completed);
                return result;
            }
            catch (Exception exception)
            {
                catalogue.Update(items => items.Select(item => Matches(item, name)
                    ? item with { IsUseEnabled = false } : item).ToArray());
                var observed = publicationObserved || exception is InstructionPublicationUnconfirmedException;
                commit?.Complete(observed ? Kora.Core.Diagnostics.HostOperationOutcome.Unknown
                    : exception is OperationCanceledException ? Kora.Core.Diagnostics.HostOperationOutcome.Cancelled : Kora.Core.Diagnostics.HostOperationOutcome.Failed);
                auditLog.Write(audit.WithOutcome(observed ? SecurityAuditOutcome.Unknown
                    : exception is OperationCanceledException ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed,
                    observed ? "publication-observed-unconfirmed" : "publication-not-confirmed"));
                if (unchanged) { revisions.Hold(name); }
                if (publicationObserved && exception is not InstructionPublicationUnconfirmedException)
                { throw new InstructionPublicationUnconfirmedException(admitted.IsCancellationRequested, exception); }
                throw;
            }
        }, token);

    private void HoldRevision(string name, bool existingOnly = false)
    {
        revisions.Hold(name, existingOnly, () => catalogue.Update(items => items.Select(item => Matches(item, name)
            ? item with { IsUseEnabled = false } : item).ToArray()));
    }

    public async Task<bool> IsCurrent(ArtifactDefinition candidate, Func<bool> eligible, CancellationToken token)
    {
        try
        {
            return await admission.Run(eligible, async (request, _, current, admitted) =>
            {
                if (candidate.PromptTemplate is null)
                { return await IsCurrentAdmitted(candidate, current, admitted).ConfigureAwait(false); }
                var requested = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ProtectedOperation,
                    "definition.prompt.prepare", SecurityAuditOutcome.Requested, request.Origin == RequestOrigin.ActivatedVoice
                        ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser, "definition.owned-prompt");
                auditLog.Write(requested);
                try
                {
                    var result = await IsCurrentAdmitted(candidate, current, admitted).ConfigureAwait(false);
                    auditLog.Write(requested.WithOutcome(result ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied,
                        result ? "exact-template-current" : "template-unavailable"));
                    return result;
                }
                catch
                {
                    auditLog.Write(requested.WithOutcome(SecurityAuditOutcome.Failed, "preparation-unconfirmed"));
                    throw;
                }
            }, token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException or OperationCanceledException)
        {
            revisions.HoldCandidate(candidate, catalogue);
            return false;
        }
    }

    internal async Task<bool> IsCurrentAdmitted(ArtifactDefinition candidate, Func<bool> eligible, CancellationToken token)
    {
        if (candidate.OwnedInstructionName is null) { return true; }
        if (candidate.Kind != Kind) { return false; }
        OwnedInstructionSnapshot? live;
        try
        {
            if (!eligible()) { return false; }
            live = await store.Read(candidate.OwnedInstructionName, token).ConfigureAwait(false);
            if (!eligible()) { return false; }
            if (live is not null && string.Equals(candidate.OwnedInstructionRevision, live.Revision, StringComparison.Ordinal)
                && catalogue.Candidates.Any(item => Matches(item, live.Name)
                    && string.Equals(item.OwnedInstructionRevision, live.Revision, StringComparison.Ordinal)))
            { return revisions.IsEnabled(live) && catalogue.IsCurrent(candidate.Id, candidate.Digest); }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or InvalidOperationException or OperationCanceledException)
        {
            revisions.HoldCandidate(candidate, catalogue);
            return false;
        }
        revisions.HoldCandidate(candidate, catalogue);
        return false;
    }

    /// <summary>Retires captured use of every owned revision of this kind; new requests can still use items that are switched on.</summary>
    public void RetireCapturedUse() => revisions.RetireCapturedUse();
}
