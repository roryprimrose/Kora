using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Network;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Tools.Network;

namespace Kora.Application.Network;

/// <summary>Owns one independently authorized page retrieval within an ordinary conversation turn.</summary>
public sealed class ConversationWebPageTool(WebPageGet action, IHostInteractionStore store, TimeProvider time)
{
    private Func<ConversationWebPageReview, HostRevision, Func<bool>, CancellationToken,
        Task<ConversationQuestionPresentation>>? presenter;

    public void BindPresenter(Func<ConversationWebPageReview, HostRevision, Func<bool>, CancellationToken,
        Task<ConversationQuestionPresentation>> value) =>
        Volatile.Write(ref presenter, value ?? throw new ArgumentNullException(nameof(value)));

    internal bool IsAvailable => Volatile.Read(ref presenter) is not null;

    internal Invocation Bind(ModelTurn turn, Func<bool> current, Func<CancellationToken, Task> validateSource) =>
        new(turn, current, validateSource, action, store, time, Volatile.Read(ref presenter)
            ?? throw new InvalidOperationException("The native page permission presenter is unavailable."));

    internal sealed class Invocation(ModelTurn turn, Func<bool> current, Func<CancellationToken, Task> validateSource, WebPageGet action,
        IHostInteractionStore store, TimeProvider time,
        Func<ConversationWebPageReview, HostRevision, Func<bool>, CancellationToken,
            Task<ConversationQuestionPresentation>> present) : IDisposable, IConversationAttemptBinding
    {
        private LocalWebPageInvocation? page;
        private int invoked;
        private bool joined;
        private bool retired;
        private bool Current => !retired && current() && turn.ContextCurrent(time);

        internal async ValueTask<CapabilityReply> InvokeAsync(string input, CancellationToken token)
        {
            var parsed = CapabilityInputPolicy.Read(LocalWebPageTool.Descriptor, input);
            if (parsed.DenialReason is { } reason) { return new(CapabilityOutcome.Denied, reason); }
            if (joined || !Current || Interlocked.Exchange(ref invoked, 1) != 0)
            { return new(CapabilityOutcome.Denied, "fresh-page-invocation-retired"); }
            var review = new ConversationWebPageReview(turn.Provenance, turn.Profile, parsed.WebPageAddress!);
            page = new(action, store, async (_, generation, _, admitted, cancellation) =>
            {
                var result = await present(review, generation, admitted, cancellation).ConfigureAwait(false);
                return new(result.Presented, result.Completed);
            }, turn.Provenance.Request, turn.SessionGeneration, review.Address, turn.Context.ExpiresAt,
                () => Current, time, validateSource: validateSource, conversationReview: review);
            return await page.InvokeAsync(turn.Provenance, LocalWebPageTool.Descriptor.Id, input, token).ConfigureAwait(false);
        }

        internal async ValueTask<bool> ValidateAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Current) { return false; }
            return (page is null || await page.CurrentAsync(token).ConfigureAwait(false)) && Current;
        }

        public ValueTask JoinAsync()
        {
            joined = true;
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        public void Dispose() => retired = true;
    }
}
