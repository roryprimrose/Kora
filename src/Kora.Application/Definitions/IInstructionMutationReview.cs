using Kora.Core.Artifacts;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.Definitions;

/// <summary>Native exact-byte review of a change to an owned definition.</summary>
public interface IInstructionMutationReview
{
    /// <summary>Confirms the exact original and proposed bytes.</summary>
    Task<bool> Confirm(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? proposed, CancellationToken token);

    async Task<Answer> ConfirmAnswer(string name, OwnedInstructionSnapshot? expected,
        ArtifactFileDocument? proposed, Func<bool> current, CancellationToken token)
    {
        var review = new Review();
        return review.Capture(await Confirm(name, expected, proposed, token), current);
    }

    /// <summary>Immutable host binding captured before a decision is displayed.</summary>
    public sealed class Review
    {
        public Review()
        {
            var request = HostActivity.RequireCurrent().Request;
            if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || request.InvocationId is not null)
            { throw new InvalidOperationException("An instruction review requires original user input."); }
            Origin = request.Origin;
        }

        public Guid Id { get; } = Guid.NewGuid();
        public RequestOrigin Origin { get; }

        public Answer Capture(bool accepted, Func<bool> current) => Answer.Capture(accepted, current, this);
    }

    public sealed class Answer
    {
        private readonly Func<bool> current;
        private readonly Func<HostActivity> readContinuation;
        private Answer(DecisionAnswer decision, Func<bool> current, Func<HostActivity> readContinuation)
        { Decision = decision; this.current = current; this.readContinuation = readContinuation; }

        public DecisionAnswer Decision { get; }
        public bool Accepted => Decision.Accepted;
        public RequestOrigin Origin => Decision.AnswerChannel;
        public bool IsCurrent() => current();

        public static Answer Capture(bool accepted, Func<bool> current) => Capture(accepted, current, new Review());

        public static Answer Capture(bool accepted, Func<bool> current, Review review)
        {
            var decision = DecisionAnswer.CaptureHost(review.Id, 0, review.Origin, accepted);
            if (!current()) { throw new InvalidOperationException("The instruction decision is no longer current."); }
            return new(decision, current,
                HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Request));
        }

        /// <summary>Starts the not-yet-admitted read under its answer's captured host context, never a replacement write request.</summary>
        public HostActivity ContinueRead()
        {
            if (!Accepted || !IsCurrent())
            { throw new InvalidOperationException("The source read decision is no longer current."); }
            return readContinuation();
        }

        /// <summary>Links a commit to the answer without replacing its admitted request.</summary>
        public HostActivity BeginCommit()
        {
            if (!Accepted || !IsCurrent())
            { throw new InvalidOperationException("The instruction decision is no longer current."); }
            var host = HostActivity.RequireCurrent();
            var commit = HostActivity.BeginRoot(host.Request, HostActivityLayer.Application, HostOperation.Storage,
                Decision.Causes.Add(new(host.Activity!.Context)));
            commit.Activity!.SetTag("kora.decision.review_origin", Decision.ReviewOrigin.ToString());
            commit.Activity.SetTag("kora.decision.answer_channel", Decision.AnswerChannel.ToString());
            return commit;
        }

        public RequestOrigin CommitOrigin(RequestOrigin original) => Origin;
    }
}