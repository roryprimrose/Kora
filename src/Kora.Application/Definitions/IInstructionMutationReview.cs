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
        ArtifactFileDocument? proposed, Func<bool> current, CancellationToken token) =>
        Answer.Capture(await Confirm(name, expected, proposed, token), current);

    public sealed class Answer
    {
        private readonly Func<bool> current;
        private readonly Func<HostActivity> readContinuation;
        private Answer(bool accepted, RequestOrigin origin, Func<bool> current, Func<HostActivity> readContinuation)
        { Accepted = accepted; Origin = origin; this.current = current; this.readContinuation = readContinuation; }

        public bool Accepted { get; }
        public RequestOrigin Origin { get; }
        public bool IsCurrent() => current();

        public static Answer Capture(bool accepted, Func<bool> current)
        {
            var origin = HostActivity.RequireCurrent().Request.Origin;
            if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
            { throw new InvalidOperationException("An instruction decision requires admitted local input."); }
            if (!current()) { throw new InvalidOperationException("The instruction decision is no longer current."); }
            return new(accepted, origin, current,
                HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Request));
        }

        /// <summary>Starts the not-yet-admitted read under its answer's captured host context, never a replacement write request.</summary>
        public HostActivity ContinueRead()
        {
            if (!Accepted || !IsCurrent())
            { throw new InvalidOperationException("The source read decision is no longer current."); }
            return readContinuation();
        }

        public RequestOrigin CommitOrigin(RequestOrigin original) =>
            original == RequestOrigin.ActivatedVoice ? original : Origin;
    }
}