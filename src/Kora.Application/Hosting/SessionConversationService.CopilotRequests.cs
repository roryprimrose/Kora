using System.Diagnostics;

using Kora.Application.Dependencies;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    internal Task<ConversationSubmissionReceipt> SubmitReviewedCopilotAsync(SessionWorkspaceEntry target, string body,
        Func<bool> admitted, Func<CancellationToken, Task> beforeRetain,
        IEnumerable<ActivityLink> links, RequestOrigin origin, Action dispatched, CancellationToken token) =>
        SubmitCoreAsync(target, body, admitted, beforeRetain, links, origin,
            (request, now) => new(request, Policy, body, [], now, now.Add(HostedTurnAuthorization.MaximumDuration),
                ModelToolMode.None),
            ModelTurnChoice.Hosted, token, onAdmitted: _ => dispatched(), copilot: true, ordinaryActiveDeadline: true);
}
