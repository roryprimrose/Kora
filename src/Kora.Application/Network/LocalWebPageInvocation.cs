using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kora.Application.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Network;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Tools.Network;

namespace Kora.Application.Network;

/// <summary>One original local request, one destination, one approval and at most one governed retrieval.</summary>
internal sealed class LocalWebPageInvocation(
    WebPageGet action, IHostInteractionStore store, WebPageApprovalPresenter present,
    HostRequest original, HostRevision generation, Uri destination, DateTimeOffset expiresAt,
    Func<bool> admitted, TimeProvider time, HostId<InvocationIdentity>? workflowInvocation = null,
    LocalWebPageScope? workflowScope = null, Func<CancellationToken, Task>? validateSource = null,
    ConversationWebPageReview? conversationReview = null)
{
    private int used;
    private ModelTurnLifetime? turnLifetime;
    internal Uri Destination => destination;
    internal bool Completed { get; private set; }
    private Func<CancellationToken, ValueTask<bool>>? validateGranted;

    internal ValueTask<bool> CurrentAsync(CancellationToken token) =>
        validateGranted?.Invoke(token) ?? ValueTask.FromResult(true);

    internal async Task ValidateAsync(CancellationToken token)
    {
        if (!await CurrentAsync(token).ConfigureAwait(false))
        { throw new InvalidOperationException("The exact page approval was revoked, expired or retired."); }
    }

    internal async ValueTask<CapabilityReply> InvokeAsync(ModelTurnProvenance provenance, string id,
        string input, CancellationToken token)
    {
        var parsed = CapabilityInputPolicy.Read(LocalWebPageTool.Descriptor, input);
        // Bind before admission: earlier cards in the same turn may already have paused (extended) its clocks.
        turnLifetime ??= ModelTurnLifetime.For(original);
        if (provenance.Request != original
            || (conversationReview is null ? provenance.Selection.Provider != ModelProviderIdentity.Ollama
                : provenance != conversationReview.Execution)
            || !string.Equals(id, WebPageCapability.Id, StringComparison.Ordinal)
            || parsed.DenialReason is not null || parsed.WebPageAddress != destination
            || !Live(token) || Interlocked.Exchange(ref used, 1) != 0)
        { return new(CapabilityOutcome.Denied, "exact-local-page-not-admitted"); }

        var invocation = conversationReview?.Proposal.Request ?? new HostRequest(original.RequestId, original.SessionId, original.TaskId,
            original.Origin, workflowInvocation ?? new(Guid.NewGuid()));
        var parent = HostActivity.RequireCurrent();
        using var activity = HostActivity.BeginRoot(invocation, HostActivityLayer.Application, HostOperation.Tool,
            [new ActivityLink(parent.Activity!.Context)]);
        try
        {
            var proposal = CreateProposal(invocation);
            // Native review owns its own activity; presentation freshness is not executable host context.
            WebPageApprovalPresentation presented;
            // The approval card has no time limit; the owning turn's clocks pause until it is decided.
            using (turnLifetime?.BeginHostWait())
            {
                presented = await present(proposal, generation, destination,
                    () => Admitted(token) && activity.Outcome == HostOperationOutcome.Unknown, token).ConfigureAwait(false);
            }
            if (!Live(token))
            { activity.Complete(HostOperationOutcome.Failed); return new(CapabilityOutcome.Denied, "exact-page-approval-required"); }
            var authorization = new HostAuthorizationService(store, time);
            var consumed = await ExternalOperationGrantUse.ConsumeAsync(authorization, proposal, generation,
                presented.Presented, presented.Completed, requireLocalApproval: false, token).ConfigureAwait(false);
            if (consumed.Outcome != HostInteractionOutcome.Consumed || consumed.Admission is not { } admission
                || admission.Basis != Kora.Core.Authorization.SessionPermission.SessionPermissionBasis.ApproveAll && consumed.Grant is null)
            { activity.Complete(HostOperationOutcome.Failed); return new(CapabilityOutcome.Denied, "page-approval-not-current"); }
            var receipt = consumed.Grant;
            var dispatched = await authorization.DispatchAsync(invocation, admission, token).ConfigureAwait(false);
            if (dispatched.Outcome != HostInteractionOutcome.Consumed || dispatched.Admission is not { } dispatch)
            { activity.Complete(HostOperationOutcome.Failed); return new(CapabilityOutcome.Denied, "page-admission-retired"); }

            ValueTask<bool> Current(Uri address, CancellationToken checkToken) => Check(address, checkToken, false);
            async ValueTask<bool> Check(Uri address, CancellationToken checkToken, bool continuation)
            {
                if (address != destination || !Live(checkToken)) { return false; }
                if (validateSource is not null)
                {
                    var cause = HostActivity.RequireCurrent();
                    using var sourceCheck = HostActivity.BeginRoot(original, HostActivityLayer.Application, HostOperation.Policy,
                        [new ActivityLink(cause.Activity!.Context)]);
                    try
                    {
                        await validateSource(checkToken).ConfigureAwait(false);
                        sourceCheck.Complete(HostOperationOutcome.Completed);
                    }
                    catch (OperationCanceledException) { sourceCheck.Complete(HostOperationOutcome.Cancelled); throw; }
                    catch { sourceCheck.Complete(HostOperationOutcome.Failed); throw; }
                }
                var transaction = new InteractionTransaction(store);
                var observed = await transaction.RunAsync(invocation, "approval.web-page-revalidate", snapshot =>
                {
                    var automatic = dispatch.Basis == Kora.Core.Authorization.SessionPermission.SessionPermissionBasis.ApproveAll;
                    var current = automatic ? null : snapshot.Grants.SingleOrDefault(item => item.Id == receipt!.Id);
                    // A later finite page observation may replace this proposal, never its consumed grant or exact dispatch.
                    return Live(checkToken) && snapshot.Session.Generation == generation
                        && InteractionTransaction.CanInteract(snapshot) && snapshot.Policy.OtherMandatoryGatesSatisfied
                        && (snapshot.Proposal == proposal
                            || continuation && workflowScope is not null && snapshot.Proposal is { } next
                                && next.Request == invocation && HostInteractionLifetime.IsUntilAnswered(next.ExpiresAt)
                                && next.Effect == HostOperationEffect.BoundedRead && next.Revision == new HostRevision(1)
                                && workflowScope.Destinations.Any(item => next.Binding == CreateBinding(invocation, item)))
                        && snapshot.EffectivePermission == dispatch.Policy && snapshot.Admissions.Contains(dispatch)
                        && (automatic && dispatch.GrantId is null && receipt is null
                            || current is not null && current == receipt
                                && current.Status == (current.Scope == OperationGrantScope.Once
                                    ? OperationGrantStatus.Consumed : OperationGrantStatus.Active))
                        ? (snapshot, new(HostInteractionOutcome.Approved, "exact-page-use-current"))
                        : InteractionTransaction.Reject(snapshot, "exact-page-use-retired");
                }, checkToken).ConfigureAwait(false);
                return observed.Outcome == HostInteractionOutcome.Approved && Live(checkToken);
            }
            validateGranted = async checkToken =>
            {
                var current = HostActivity.RequireCurrent();
                using var validation = HostActivity.BeginRoot(invocation, HostActivityLayer.Application, HostOperation.Policy,
                    [new ActivityLink(current.Activity!.Context)]);
                try
                {
                    var valid = await Check(destination, checkToken, true).ConfigureAwait(false);
                    validation.Complete(valid ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                    return valid;
                }
                catch (OperationCanceledException)
                { validation.Complete(HostOperationOutcome.Cancelled); throw; }
                catch
                { validation.Complete(HostOperationOutcome.Failed); throw; }
            };

            var result = await action.ExecuteAsync(new(destination),
                original.Origin == RequestOrigin.Scheduled ? SecurityAuditInitiator.System
                    : original.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand,
                Current, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!await Current(destination, token).ConfigureAwait(false))
            { activity.Complete(HostOperationOutcome.Failed); return new(CapabilityOutcome.Denied, "page-approval-retired"); }
            if (result.Outcome != WebPageGetOutcome.Succeeded)
            {
                activity.Complete(HostOperationOutcome.Failed);
                return new(result.Outcome == WebPageGetOutcome.Denied ? CapabilityOutcome.Denied : CapabilityOutcome.Failed, result.Reason);
            }
            var page = new LocalWebPageResult(original, destination, result.FinalAddress!, time.GetUtcNow(),
                result.Text!, result.Truncated, result.MediaType!, LocalOnly: conversationReview is null);
            var reply = Bound(page);
            if (conversationReview is not null && reply.Outcome == CapabilityOutcome.Succeeded)
            {
                reply = reply with { ResourceUse = ConversationResourceResultUse.Create(provenance,
                    invocation.InvocationId!.Value, reply) };
            }
            Completed = reply.Outcome == CapabilityOutcome.Succeeded;
            activity.Complete(reply.Outcome == CapabilityOutcome.Succeeded ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return reply;
        }
        catch (OperationCanceledException)
        { activity.Complete(HostOperationOutcome.Cancelled); throw; }
        catch
        { activity.Complete(HostOperationOutcome.Failed); throw; }
    }

    private bool Admitted(CancellationToken token) => !token.IsCancellationRequested && admitted()
        && time.GetUtcNow() < (turnLifetime?.Extend(expiresAt) ?? expiresAt);

    private bool Live(CancellationToken token) => Admitted(token) && HostActivity.Current is { } current
        && current.Request.IsWithinIntent(original) && current.Outcome == HostOperationOutcome.Unknown
        && !current.Activity!.IsStopped;

    private HostOperationProposal CreateProposal(HostRequest invocation) =>
        conversationReview?.Proposal ?? new(invocation, new(Guid.NewGuid()), new(1), CreateBinding(invocation, destination), HostOperationEffect.BoundedRead,
            HostInteractionLifetime.UntilAnswered);

    private ExactOperationBinding CreateBinding(HostRequest invocation, Uri destination)
    {
        var definition = Hash(JsonSerializer.Serialize(LocalWebPageTool.Descriptor));
        var address = WebPageAccessBinding.DestinationDigest(destination);
        return new(WebPageAccessBinding.ActionId, "builtin", "local-web-page",
            definition, Hash("exact-public-page-destination-v2"), Hash("page-not-yet-retrieved"),
            Hash(typeof(WebPageGet).Module.ModuleVersionId.ToString("D")),
            Hash("exact-page-retrieval-v2"), address,
            Hash("original-local-user"), address,
            Hash("inert-local-only-text-v1"), new(1),
            new(PermissionGrantArtifactKind.Tool, Kora.Core.Customizations.CustomizationScope.BuiltIn));
    }

    internal static CapabilityReply Bound(LocalWebPageResult page)
    {
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, "retrieved-inert-local-page", WebPage: page);
        while (CapabilityReplyWire.GetSerializedSize(reply) > LocalWebPageTool.Descriptor.Limits.MaximumOutputUtf8Bytes)
        {
            if (page.Text.Length == 0) { return new(CapabilityOutcome.Failed, "page-provenance-exceeds-result-limit"); }
            var length = page.Text.Length / 2;
            if (length > 0 && char.IsHighSurrogate(page.Text[length - 1])) { length--; }
            page = page with { Text = page.Text[..length], Truncated = true };
            reply = reply with { WebPage = page };
        }
        return reply;
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
