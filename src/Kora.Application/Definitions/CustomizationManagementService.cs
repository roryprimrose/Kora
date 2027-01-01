using Kora.Application.Configuration;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using InstructionMutationAnswer = Kora.Application.Definitions.IInstructionMutationReview.Answer;

namespace Kora.Application.Definitions;

public sealed partial class CustomizationManagementService(ICustomizationStore store, InstructionControlAdmission admission,
    ArtifactUsePreferences use, ArtifactCatalogue catalogue, ISecurityAuditLog audit,
    ArtifactDirectoryConfigurationService? mcpConfiguration = null)
{
    public bool IsInstructionRegistered(CustomizationSource source) => store.IsInstructionRegistered(source);
    public void RetireInstructionRegistration(CustomizationSource source) => store.WithdrawInstruction(source);

    public Task<InstructionOriginalRegistration> PrepareInstructionRegistration(CustomizationSource source,
        Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (_, _, current, admitted) =>
        {
            var proposal = await store.PrepareInstructionRegistration(source, admitted).ConfigureAwait(false);
            Require(current, admitted);
            return proposal;
        }, token);

    public Task<CustomizationSnapshot> ReadInstructionOverview(InstructionOriginalRegistration proposal,
        Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, (_, _, current, admitted) => ReadInstructionOverviewCore(proposal, current, admitted), token);

    public Func<CancellationToken, Task> CaptureInstructionOverviewValidation(InstructionOriginalRegistration proposal,
        CustomizationSnapshot expected, Func<bool> eligible) => async token =>
        {
            var live = await ReadInstructionOverviewCore(proposal, eligible, token).ConfigureAwait(false);
            if (!string.Equals(live.Revision, expected.Revision, StringComparison.Ordinal))
            { throw new InvalidOperationException("The instruction changed during its overview. Review registration again."); }
        };

    private async Task<CustomizationSnapshot> ReadInstructionOverviewCore(InstructionOriginalRegistration proposal,
        Func<bool> current, CancellationToken token)
    {
        Require(current, token);
        var overviewSource = store as IInstructionOriginalOverviewSource
            ?? throw new InvalidOperationException("Reading this instruction for a local overview is unavailable. Use the native registration review instead.");
        var snapshot = await overviewSource.ReadInstructionOverview(proposal, current, token).ConfigureAwait(false);
        Require(current, token);
        if (snapshot.Source != proposal.Source)
        { throw new InvalidOperationException("The instruction overview source changed. Review registration again."); }
        ValidatePrimary(proposal.Source, snapshot.Files);
        return snapshot;
    }

    public Task<bool> RegisterInstruction(CustomizationSource source,
        Func<InstructionOriginalRegistration, CancellationToken, Task<bool>> confirm,
        Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (request, session, current, admitted) =>
        {
            var proposal = await store.PrepareInstructionRegistration(source, admitted).ConfigureAwait(false);
            Require(current, admitted);
            if (!await confirm(proposal, admitted).ConfigureAwait(false)) { return false; }
            await RegisterInstructionCore(proposal, request, session, current, admitted).ConfigureAwait(false);
            return true;
        }, token);

    public Task<bool> RegisterInstruction(InstructionOriginalRegistration proposal, Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (request, session, current, admitted) =>
        {
            await RegisterInstructionCore(proposal, request, session, current, admitted).ConfigureAwait(false);
            return true;
        }, token);

    private async Task RegisterInstructionCore(InstructionOriginalRegistration proposal, HostRequest request,
        Kora.Core.Authorization.WorkSessionAuthorization session, Func<bool> current, CancellationToken token)
    {
        Require(current, token);
        var entry = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ConfigurationWrite,
            "definition.instruction.register-original", SecurityAuditOutcome.Requested,
            request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            proposal.Source.Id);
        audit.Write(entry);
        try
        {
            await store.RegisterInstruction(proposal, current, token).ConfigureAwait(false);
            await admission.Publish(request, session, current, static () => true, token).ConfigureAwait(false);
            audit.Write(entry.WithOutcome(SecurityAuditOutcome.Succeeded));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            store.WithdrawInstruction(proposal.Source);
            audit.Write(entry.WithOutcome(SecurityAuditOutcome.Failed, "registration-not-confirmed"));
            throw;
        }
    }

    public Task WithdrawInstruction(CustomizationSource source, Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, (request, session, current, admitted) =>
            admission.Publish(request, session, current, () =>
            {
                var entry = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ConfigurationWrite,
                    "definition.instruction.withdraw-original", SecurityAuditOutcome.Requested,
                    request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser, source.Id);
                try { audit.Write(entry); }
                finally { store.WithdrawInstruction(source); }
                audit.Write(entry.WithOutcome(SecurityAuditOutcome.Succeeded));
                return true;
            }, admitted).AsTask(), token);

    public bool IsDisabled(CustomizationSource source) => use.IsDisabled(source.Id);

    /// <summary>Whether the item changed outside Kora since it was last turned on or saved in Kora.</summary>
    public bool IsChangedOutside(CustomizationSource source) =>
        source.Scope != CustomizationScope.BuiltIn && ObservedArtifact(source) is { } observed
        && use.IsChangedOutside(source.Id, observed.Digest);
    public event EventHandler? UseChanged
    {
        add => use.Changed += value;
        remove => use.Changed -= value;
    }

    public Task<IReadOnlyList<CustomizationSource>> List(Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (_, _, current, admitted) =>
        {
            var sources = await store.List(admitted).ConfigureAwait(false);
            Require(current, admitted);
            return sources;
        }, token);

    // The already-open editor may update its metadata without creating a write-capable control session.
    internal async Task<IReadOnlyList<CustomizationSource>> ListObserved(Func<bool> presented, CancellationToken token)
    {
        var host = HostActivity.RequireCurrent();
        if (host.Request.Origin != RequestOrigin.HostSystem || host.Request.InvocationId is not null)
        { throw new InvalidOperationException("Passive inventory refresh requires a host-owned request."); }
        bool Current() => presented() && host.Outcome == HostOperationOutcome.Unknown;
        Require(Current, token);
        var inventory = await store.List(token).ConfigureAwait(false);
        Require(Current, token);
        return inventory;
    }

    private IUserInstructionCreation InstructionCreation => store as IUserInstructionCreation
        ?? throw new InvalidOperationException("Choosing a User instruction folder is unavailable in this editor.");

    public Task<IReadOnlyList<InstructionDestination>> ListInstructionDestinations(Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (_, _, current, admitted) =>
        {
            var destinations = await InstructionCreation.ListInstructionDestinations(admitted).ConfigureAwait(false);
            Require(current, admitted);
            return destinations;
        }, token);

    public Task<CustomizationSource> CreateInstruction(InstructionDestination destination, string name,
        Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (_, _, current, admitted) =>
        {
            var source = await InstructionCreation.CreateInstruction(destination, name, admitted).ConfigureAwait(false);
            Require(current, admitted);
            return source;
        }, token);

    public Task<CustomizationSource> Create(CustomizationKind kind, CustomizationScope scope, string name,
        Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (_, _, current, admitted) =>
        {
            var source = await store.Create(kind, scope, name, admitted).ConfigureAwait(false);
            Require(current, admitted);
            return source;
        }, token);

    public Task<CustomizationSnapshot> Read(CustomizationSource source, bool recovery, Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (_, _, current, admitted) =>
        {
            var snapshot = recovery ? await store.ReadRecovery(source, admitted).ConfigureAwait(false)
                : await store.Read(source, admitted).ConfigureAwait(false);
            Require(current, admitted);
            return snapshot;
        }, token);

    public Task RequireUnchangedSource(CustomizationSource source, CustomizationSnapshot? expected,
        Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (_, _, current, admitted) =>
        {
            await RequireUnchangedSourceCore(source, expected, current, admitted).ConfigureAwait(false);
            return true;
        }, token);

    public Func<CancellationToken, Task> CaptureAuthoringSourceValidation(CustomizationSource source,
        CustomizationSnapshot? expected, Func<bool> eligible) =>
        token => RequireUnchangedSourceCore(source, expected, eligible, token);

    private async Task RequireUnchangedSourceCore(CustomizationSource source, CustomizationSnapshot? expected,
        Func<bool> current, CancellationToken token)
    {
        Require(current, token);
        if (expected is null && source is { Scope: CustomizationScope.User, Kind: CustomizationKind.Instruction })
        { await InstructionCreation.RequireInstructionDestination(source, token).ConfigureAwait(false); }
        else if (expected is null)
        {
            var destination = await store.Create(source.Kind, source.Scope, source.Name, token).ConfigureAwait(false);
            if (destination != source) { throw new InvalidOperationException("The original draft destination changed."); }
        }
        else
        {
            var live = await store.Read(source, token).ConfigureAwait(false);
            if (live.Source != source || !string.Equals(live.Revision, expected.Revision, StringComparison.Ordinal))
            { throw new InvalidOperationException("The original editor source changed. Reload and start a fresh request."); }
        }
        Require(current, token);
    }

    public Task<bool> SetDisabled(CustomizationSource source, bool disabled,
        Func<CustomizationSnapshot?, CancellationToken, Task<bool>> confirm, Func<bool> eligible, CancellationToken token) =>
        admission.Run(eligible, async (request, session, current, admitted) =>
        {
            var controlRevision = use.Revision;
            var snapshot = !disabled && source.Scope != CustomizationScope.BuiltIn
                ? await store.Read(source, admitted).ConfigureAwait(false) : null;
            if (snapshot is not null)
            {
                if (snapshot.Source != source) { throw new InvalidOperationException("The selected definition source changed. Review it again."); }
                ValidatePrimary(source, snapshot.Files);
            }
            Require(current, admitted);
            if (!await confirm(snapshot, admitted).ConfigureAwait(false)) { return false; }
            if (snapshot is not null)
            {
                var live = await store.Read(source, admitted).ConfigureAwait(false);
                if (live.Source != source || !string.Equals(live.Revision, snapshot.Revision, StringComparison.Ordinal))
                { throw new InvalidOperationException("The reviewed source changed before use control. Review it again; nothing was enabled."); }
            }
            return await admission.Publish(request, session, current, () =>
            {
                if (use.Revision != controlRevision)
                { throw new InvalidOperationException("Use control changed during review. Start a fresh review."); }
                var entry = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ConfigurationWrite,
                    disabled ? "definition.use.disable" : "definition.use.allow", SecurityAuditOutcome.Requested,
                    request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser, source.Id);
                audit.Write(entry);
                try
                {
                    use.SetDisabled(source.Id, disabled,
                        snapshot is not null && source.Kind != CustomizationKind.McpServer
                            ? snapshot.Files.Single(file => string.Equals(file.Name, source.PrimaryFile, StringComparison.Ordinal)).Digest : null);
                    audit.Write(entry.WithOutcome(SecurityAuditOutcome.Succeeded));
                    return true;
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    try { use.SetDisabled(source.Id, true); }
                    catch (Exception failure) when (failure is not OutOfMemoryException)
                    { exception = new AggregateException(exception, failure); }
                    audit.Write(entry.WithOutcome(SecurityAuditOutcome.Unknown, "use-control-unconfirmed"));
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception).Throw();
                    throw;
                }
            }, admitted).ConfigureAwait(false);
        }, token);

    public Task<CustomizationSnapshot?> Save(CustomizationSource source, CustomizationSnapshot? original,
        IReadOnlyList<CustomizationFile> files, Func<CancellationToken, Task<bool>> confirm,
        Func<bool> eligible, CancellationToken token, Func<CancellationToken, Task>? validateSource = null,
        CustomizationSnapshot? copiedFrom = null,
        Func<CancellationToken, Task<InstructionMutationAnswer>>? answerConfirmation = null)
    {
        if (source.IsBuiltInInstruction)
        { throw new InvalidOperationException("This built-in instruction is read-only. Add a separate instruction to give your own guidance."); }
        var proposal = CustomizationSnapshot.ValidateFiles(source, files).ToArray();
        ValidatePrimary(source, proposal);
        if (source.Kind == CustomizationKind.McpServer
            && (source.Scope != CustomizationScope.Kora || mcpConfiguration is null))
        { throw new InvalidOperationException("Saving requires Kora's canonical MCP source and the host's independent MCP inclusion control."); }
        return admission.Run<CustomizationSnapshot?>(eligible, async (request, session, current, admitted) =>
        {
            if (validateSource is not null) { await validateSource(admitted).ConfigureAwait(false); }
            var answer = answerConfirmation is null ? null : await answerConfirmation(admitted).ConfigureAwait(false);
            if (answer is null ? !await confirm(admitted).ConfigureAwait(false) : !answer.Accepted) { return null; }
            if (validateSource is not null) { await validateSource(admitted).ConfigureAwait(false); }
            bool WriteCurrent() => current() && (answer is null || answer.IsCurrent());
            if (original is null && source is { Scope: CustomizationScope.User, Kind: CustomizationKind.Instruction })
            { await InstructionCreation.RequireInstructionDestination(source, admitted).ConfigureAwait(false); }
            await admission.Publish(request, session, WriteCurrent, static () => true, admitted, answer).ConfigureAwait(false);
            if (source is { Scope: CustomizationScope.User, Kind: CustomizationKind.Instruction }
                && original is not null && proposal.Single().CopyBytes().AsSpan().SequenceEqual(original.Files.Single().CopyBytes()))
            {
                var live = await store.Read(source, admitted).ConfigureAwait(false);
                Require(current, admitted);
                if (live.Source != source)
                { throw new InvalidOperationException("The unchanged original no longer matches the selected source. Reopen it explicitly; the draft is retained."); }
                if (!string.Equals(live.Revision, original.Revision, StringComparison.Ordinal))
                { throw new InstructionOriginalConflictException(); }
                return live;
            }
            using var commit = answer?.BeginCommit();
            var entry = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ResourceWrite,
                "definition.source.save", SecurityAuditOutcome.Requested,
                (answer?.CommitOrigin(request.Origin) ?? request.Origin) == RequestOrigin.ActivatedVoice
                    ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
                source.Id);
            var attempted = false;
            var wasDisabled = use.IsDisabled(source.Id);
            audit.Write(entry);
            try
            {
                await admission.Publish(request, session, WriteCurrent, () =>
                {
                    use.SetDisabled(source.Id, true);
                    if (source.Kind == CustomizationKind.McpServer)
                    {
                        mcpConfiguration!.SetMcpServerIncluded(ArtifactUseIdentity.McpServerId(source.Location, source.Name), false,
                            answer is null ? SecurityAuditInitiator.LocalUser : entry.Initiator);
                    }
                    return true;
                }, admitted, answer).ConfigureAwait(false);
                var saved = await store.Save(source, original, proposal, WriteCurrent,
                    async operation =>
                    {
                        if (validateSource is not null) { await validateSource(admitted).ConfigureAwait(false); }
                        return await admission.Publish(request, session, WriteCurrent, () =>
                        {
                            attempted = true;
                            return operation();
                        }, admitted, answer).ConfigureAwait(false);
                    }, admitted, copiedFrom).ConfigureAwait(false);
                // Content saved in Kora keeps the item's switch, and becomes its known version.
                if (saved is not null && !wasDisabled && source.Kind != CustomizationKind.McpServer)
                {
                    var digest = saved.Files.Single(file => string.Equals(file.Name, source.PrimaryFile, StringComparison.Ordinal)).Digest;
                    await admission.Publish(request, session, WriteCurrent, () =>
                    {
                        use.SetDisabled(source.Id, false, digest);
                        return true;
                    }, admitted, answer).ConfigureAwait(false);
                }
                else { await admission.Publish(request, session, WriteCurrent, static () => true, admitted, answer).ConfigureAwait(false); }
                audit.Write(entry.WithOutcome(SecurityAuditOutcome.Succeeded));
                commit?.Complete(Kora.Core.Diagnostics.HostOperationOutcome.Completed);
                return saved;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                commit?.Complete(attempted ? Kora.Core.Diagnostics.HostOperationOutcome.Unknown
                    : exception is OperationCanceledException ? Kora.Core.Diagnostics.HostOperationOutcome.Cancelled : Kora.Core.Diagnostics.HostOperationOutcome.Failed);
                audit.Write(entry.WithOutcome(exception is InstructionOriginalConflictException ? SecurityAuditOutcome.Failed
                    : attempted ? SecurityAuditOutcome.Unknown
                    : exception is OperationCanceledException ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed,
                    exception is InstructionOriginalConflictException ? "base-changed-not-published"
                        : attempted ? "publication-requires-inspection" : "not-published"));
                throw;
            }
        }, token);
    }

    public ArtifactDefinition? ObservedArtifact(CustomizationSource source) => catalogue.Candidates.FirstOrDefault(candidate =>
        string.Equals(candidate.Id, source.Id, StringComparison.Ordinal)
        || string.Equals(candidate.UseControlId, source.Id, StringComparison.Ordinal));

    public static void ValidatePrimary(CustomizationSource source, IReadOnlyList<CustomizationFile> files)
    {
        var primary = files.Single(file => string.Equals(file.Name, source.PrimaryFile, StringComparison.Ordinal));
        if (source.Kind == CustomizationKind.McpServer) { _ = McpDefinitionDocument.ValidateHttpsServer(primary.CopyBytes()); }
        else
        {
            var originalInstruction = source.Scope == CustomizationScope.User && source.Kind == CustomizationKind.Instruction;
            var document = ArtifactFileDocument.Parse(primary.CopyBytes(), CustomizationLayout.ArtifactKind(source.Kind),
                source.Scope == CustomizationScope.Kora ? "kora-profile" : originalInstruction ? "profile-instruction" : "user-profile", source.Name);
            if (originalInstruction) { document.RequireProfileInstructionSource(); }
            if (source.Scope == CustomizationScope.Kora && source.Kind is CustomizationKind.Instruction or CustomizationKind.Prompt)
            { document.RequireEditableInstruction(); }
        }
    }

    private static void Require(Func<bool> eligible, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!eligible()) { throw new InvalidOperationException("Definition admission expired; the operation did not complete."); }
    }
}