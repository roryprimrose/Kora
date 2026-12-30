using System.Diagnostics;
using Kora.Application.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    /// <summary>
    /// The exact measured Claude first round (history, original request and tool declarations) may fill the measured
    /// history round; the cumulative tool-loop budget reserves every later round separately.
    /// </summary>
    internal const int ClaudeToolHistoryInputUtf8Bytes = ModelToolProtocol.ClaudeConversationHistoryRoundUtf8Bytes;

    private Task<ConversationSubmissionReceipt> SubmitHostedHistoryAsync(SessionWorkspaceEntry target, string body,
        Func<bool> admitted, Func<CancellationToken, Task>? beforeRetain, IEnumerable<ActivityLink>? links,
        RequestOrigin origin, ConversationProviderRoute route, PendingConversation? pending, CancellationToken token,
        bool includeHistory = true, ScheduledConversation? scheduled = null)
    {
        HostedConversationHistoryContext? history = null;
        ClaudeHistoryInputBudget? claudeBudget = null;
        ProviderProfileTuple? copilotToolProfile = null;
        ModelTurn? admittedTurn = null;
        ModelToolContext? capturedToolContext = null;
        var retryProfile = pending?.NativeRetry is { SameModel: true } retry ? retry.Provider.Profile : null;
        var claudeTools = route == ConversationProviderRoute.Claude && retryProfile is null;
        var control = access.ControlRevision;
        bool Live() => (scheduled is not null || access.CanInspect && access.CanControl && access.ControlRevision == control)
            && admitted();

        HostedConversationHistoryContext Create(HostRequest request, DateTimeOffset now)
        {
            var initial = new HostedConversationHistoryContext(request, body, now,
                now.Add(HostedTurnAuthorization.MaximumDuration),
                claudeTools || copilotToolProfile is not null
                    ? ModelToolMode.InteractiveConversation : ModelToolMode.None,
                claudeTools ? ResourceConstraints(ModelProviderIdentity.Claude, isRetry: pending?.IsRetry == true)
                    : copilotToolProfile is not null
                        ? ResourceConstraints(ModelProviderIdentity.Copilot, includeScript: false, isRetry: pending?.IsRetry == true)
                            ?? CopilotConversationConstraints : null);
            var restricted = mcpConfiguration?.RestrictTools(initial.Context) ?? initial.Context;
            return ReferenceEquals(restricted, initial.Context) ? initial
                : new(request, body, now, initial.Context.ExpiresAt, restricted.ToolMode, restricted.Constraints);
        }

        async ValueTask<bool> Current(CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!Live() || history is null) { return false; }
            if (await store.ReadMetadataAsync(target.Authority.SessionId, cancellation).ConfigureAwait(false) != target)
            { return false; }
            if (copilotToolProfile is not null)
            {
                var valid = capturedToolContext is null
                    ? await copilotToolAdmission!.ResolveAsync(target.Authority, cancellation).ConfigureAwait(false) == copilotToolProfile
                    : await copilotToolAdmission!.ValidateCapturedAsync(target.Authority, capturedToolContext, cancellation).ConfigureAwait(false);
                if (!valid) { return false; }
            }
            if (history.Selections.Count != 0)
            {
                await workspace.ValidateConversationHistoryAsync(target, history.Selections, Live, cancellation)
                    .ConfigureAwait(false);
            }
            return Live() && (claudeBudget is null || await claudeBudget.Current(cancellation).ConfigureAwait(false));
        }

        async Task<ModelContextEnvelope> Prepare(HostRequest request, Func<bool> current, CancellationToken cancellation)
        {
            var now = time.GetUtcNow();
            if (retryProfile is null && route == ConversationProviderRoute.Copilot && copilotToolAdmission is not null)
            {
                copilotToolProfile = await copilotToolAdmission.ResolveAsync(target.Authority, cancellation).ConfigureAwait(false);
                if (copilotToolProfile is not null && copilotToolProfile.Service != ProviderService.Copilot)
                { throw new InvalidDataException("Copilot conversation tool admission requires a signed-in Copilot profile."); }
            }
            history = Create(request, now);
            if (route == ConversationProviderRoute.Claude && history.Context.ToolMode == ModelToolMode.InteractiveConversation)
            {
                if (turns is not ModelTurnHost host)
                { throw new InvalidOperationException("The Settings-routed Claude tool history host is unavailable."); }
                claudeBudget = await host.PrepareClaudeHistoryInputBudgetAsync(history.Context, () => admittedTurn, cancellation, scheduled).ConfigureAwait(false);
                // Later rounds are reserved by the separate cumulative tool-loop budget, not by the first round.
                if (await claudeBudget.Measure(history.Context, cancellation).ConfigureAwait(false)
                    > ClaudeToolHistoryInputUtf8Bytes)
                { throw new InvalidDataException("The complete new Claude request exceeds its measured first-round tool input bound."); }
            }
            async Task Include(ConversationHistorySelection selection)
            {
                var candidate = history.Copy();
                if (!candidate.Include(selection)) { return; }
                if (route == ConversationProviderRoute.Claude)
                {
                    if (turns is not ModelTurnHost host)
                    { throw new InvalidOperationException("The Settings-routed Claude history host is unavailable."); }
                    claudeBudget ??= await host.PrepareClaudeHistoryInputBudgetAsync(history.Context, () => admittedTurn, cancellation,
                        retryProfile: retryProfile)
                        .ConfigureAwait(false);
                    var limit = candidate.Context.ToolMode == ModelToolMode.InteractiveConversation
                        ? ClaudeToolHistoryInputUtf8Bytes : ModelContextEnvelope.MaximumInputUtf8Bytes;
                    if (await claudeBudget.Measure(candidate.Context, cancellation).ConfigureAwait(false) > limit) { return; }
                }
                history = candidate;
            }
            void RequireCurrent()
            {
                cancellation.ThrowIfCancellationRequested();
                if (!Live() || !current()) { throw new InvalidOperationException("Hosted history private admission changed."); }
            }
            async Task RequestTitle()
            {
                if (target.Metadata?.NameSource != SessionNameSource.FirstPrompt) { return; }
                var ordinary = history.Context;
                history.RequestSessionTitle();
                if (ReferenceEquals(ordinary, history.Context)) { return; }
                if (claudeBudget is not null && await claudeBudget.Measure(history.Context, cancellation).ConfigureAwait(false)
                    > (history.Context.ToolMode == ModelToolMode.InteractiveConversation
                        ? ClaudeToolHistoryInputUtf8Bytes : ModelContextEnvelope.MaximumInputUtf8Bytes))
                { history.OmitSessionTitle(ordinary); }
            }
            if (!includeHistory)
            {
                if (!await Current(cancellation).ConfigureAwait(false))
                { throw new InvalidOperationException("Copilot retry tool admission changed before dispatch."); }
                await RequestTitle().ConfigureAwait(false);
                return history.Context;
            }
            if (pending?.NativeRetry is { } native)
            {
                if (native.HostedTools != (claudeTools || copilotToolProfile is not null))
                { throw new InvalidOperationException("The disclosed hosted tool scope changed after retry review."); }
                foreach (var selection in native.History.Reverse())
                { await Include(selection).ConfigureAwait(false); }
                await RequestTitle().ConfigureAwait(false);
                if (!history.Selections.SequenceEqual(native.History)
                    || !await Current(cancellation).ConfigureAwait(false))
                { throw new InvalidOperationException("The disclosed retry history or current model input budget changed."); }
                return history.Context;
            }
            RequireCurrent();
            var snapshot = await conversations.ReadConversationPageAsync(request.SessionId, null, 1, cancellation)
                .ConfigureAwait(false);
            RequireCurrent();
            if (snapshot.Session != target.Authority || snapshot.Ceiling is < 0 or > ConversationText.MaximumSessionMessages)
            { throw new InvalidOperationException("The hosted history session changed; no other conversation was substituted."); }
            var activePath = SupportsNativeRetry
                ? await ReadActivePathAsync(target, Live, cancellation).ConfigureAwait(false) : null;
            for (var sequence = snapshot.Ceiling; sequence > 0
                && history.Selections.Count < ModelContextEnvelope.MaximumEvidenceItems; sequence--)
            {
                RequireCurrent();
                var cursor = new ConversationCursor(request.SessionId, snapshot.Session.Generation,
                    snapshot.Ceiling, sequence - 1, snapshot.HeadRevision);
                var page = await conversations.ReadConversationPageAsync(request.SessionId, cursor, 1, cancellation)
                    .ConfigureAwait(false);
                RequireCurrent();
                if (page.Session != snapshot.Session || page.Ceiling != snapshot.Ceiling
                    || page.HeadRevision != snapshot.HeadRevision || page.Messages.Length != 1
                    || page.Messages[0].Sequence != sequence)
                { throw new InvalidDataException("Hosted history requires the unchanged complete exact-session snapshot."); }
                var message = page.Messages[0];
                if (message.Request.RequestId == request.RequestId) { continue; }
                if (activePath is not null && !activePath.IsActive(message)) { continue; }
                await Include(new(message, ConversationHistoryRole.Assistant)).ConfigureAwait(false);
                await Include(new(message, ConversationHistoryRole.User)).ConfigureAwait(false);
            }
            if (!await Current(cancellation).ConfigureAwait(false))
            { throw new InvalidOperationException("Hosted history sources changed before admission."); }
            await RequestTitle().ConfigureAwait(false);
            return history.Context;
        }

        return SubmitCoreAsync(target, body, Live, beforeRetain, links, origin,
            (request, now) => Create(request, now).Context,
            ModelTurnChoice.Hosted, token, copilot: route == ConversationProviderRoute.Copilot,
            claude: route == ConversationProviderRoute.Claude, pending: pending, ordinaryActiveDeadline: scheduled is null,
            scheduled: scheduled,
            prepareContext: Prepare, hostedSourceCurrent: Current,
            prepareAdmitted: (turn, _, _) =>
            {
                if (copilotToolProfile is not null && turn.Profile != copilotToolProfile)
                { return Task.FromResult(ModelTurnReason.PolicyChanged); }
                admittedTurn = turn;
                if (copilotToolProfile is not null && turns is ModelTurnHost host)
                { capturedToolContext = host.CaptureConversationToolContext(turn); }
                return Task.FromResult(ModelTurnReason.None);
            });
    }
}
