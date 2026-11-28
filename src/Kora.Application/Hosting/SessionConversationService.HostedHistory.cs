using System.Diagnostics;
using Kora.Application.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    private Task<ConversationSubmissionReceipt> SubmitHostedHistoryAsync(SessionWorkspaceEntry target, string body,
        Func<bool> admitted, Func<CancellationToken, Task>? beforeRetain, IEnumerable<ActivityLink>? links,
        RequestOrigin origin, ConversationProviderRoute route, PendingConversation? pending, CancellationToken token)
    {
        HostedConversationHistoryContext? history = null;
        ClaudeHistoryInputBudget? claudeBudget = null;
        var control = access.ControlRevision;
        bool Live() => access.CanInspect && access.CanControl && access.ControlRevision == control && admitted();

        HostedConversationHistoryContext Create(HostRequest request, DateTimeOffset now)
        {
            var initial = new HostedConversationHistoryContext(request, body, now,
                now.Add(HostedTurnAuthorization.MaximumDuration),
                route == ConversationProviderRoute.Claude ? ModelToolMode.InteractiveConversation : ModelToolMode.None);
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
            history = Create(request, now);
            if (route == ConversationProviderRoute.Claude && history.Context.ToolMode == ModelToolMode.InteractiveConversation)
            {
                if (turns is not ModelTurnHost host)
                { throw new InvalidOperationException("The Settings-routed Claude tool history host is unavailable."); }
                claudeBudget = await host.PrepareClaudeHistoryInputBudgetAsync(history.Context, cancellation).ConfigureAwait(false);
                // Reserve repeated initial context/schema framing for clarification, observation and final requests.
                if ((long)await claudeBudget.Measure(history.Context, cancellation).ConfigureAwait(false) * 3
                    > ModelContextEnvelope.MaximumInputUtf8Bytes)
                { throw new InvalidDataException("The complete new Claude request cannot preserve its bounded tool continuation framing."); }
            }
            async Task Include(ConversationHistorySelection selection)
            {
                var candidate = history.Copy();
                if (!candidate.Include(selection)) { return; }
                if (route == ConversationProviderRoute.Claude)
                {
                    if (turns is not ModelTurnHost host)
                    { throw new InvalidOperationException("The Settings-routed Claude history host is unavailable."); }
                    claudeBudget ??= await host.PrepareClaudeHistoryInputBudgetAsync(history.Context, cancellation)
                        .ConfigureAwait(false);
                    var frames = candidate.Context.ToolMode == ModelToolMode.InteractiveConversation ? 3 : 1;
                    if ((long)await claudeBudget.Measure(candidate.Context, cancellation).ConfigureAwait(false) * frames
                        > ModelContextEnvelope.MaximumInputUtf8Bytes) { return; }
                }
                history = candidate;
            }
            void RequireCurrent()
            {
                cancellation.ThrowIfCancellationRequested();
                if (!Live() || !current()) { throw new InvalidOperationException("Hosted history private admission changed."); }
            }
            RequireCurrent();
            var snapshot = await conversations.ReadConversationPageAsync(request.SessionId, null, 1, cancellation)
                .ConfigureAwait(false);
            RequireCurrent();
            if (snapshot.Session != target.Authority || snapshot.Ceiling is < 0 or > ConversationText.MaximumSessionMessages)
            { throw new InvalidOperationException("The hosted history session changed; no other conversation was substituted."); }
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
                await Include(new(message, ConversationHistoryRole.Assistant)).ConfigureAwait(false);
                await Include(new(message, ConversationHistoryRole.User)).ConfigureAwait(false);
            }
            if (!await Current(cancellation).ConfigureAwait(false))
            { throw new InvalidOperationException("Hosted history sources changed before admission."); }
            return history.Context;
        }

        return SubmitCoreAsync(target, body, Live, beforeRetain, links, origin,
            (request, now) => Create(request, now).Context,
            ModelTurnChoice.Hosted, token, copilot: route == ConversationProviderRoute.Copilot,
            claude: route == ConversationProviderRoute.Claude, pending: pending, ordinaryActiveDeadline: true,
            prepareContext: Prepare, hostedSourceCurrent: Current);
    }
}
