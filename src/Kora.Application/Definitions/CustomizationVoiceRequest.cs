using Kora.Core.Hosting;

namespace Kora.Application.Definitions;

/// <summary>Volatile original editor input with bounded clarification and authoring-decision capture handovers.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "The displayed review owns the decision lease; this request only borrows its active identity.")]
public sealed class CustomizationVoiceRequest(CustomizationVoiceTarget target, string text, HostRequest request,
    Func<bool> admitted, Func<long> generation)
{
    private long expectedGeneration = generation();
    private int retired;
    private int handingOver;
    private readonly Lock authoringGate = new();
    private AuthoringDecision? authoringDecision;
    private long CurrentGeneration => generation();
    public CustomizationVoiceTarget Target { get; } = target;
    public string Text { get; } = text;
    public HostRequest Request { get; } = request.Origin is RequestOrigin.ActivatedVoice ? request
        : throw new ArgumentException("Editor voice continuation requires the original activated voice channel.", nameof(request));
    public bool IsAdmitted => Volatile.Read(ref retired) == 0 && Target.IsCurrent && admitted();
    public bool IsCurrent => IsAdmitted && Volatile.Read(ref handingOver) == 0
        && Interlocked.Read(ref expectedGeneration) == generation();

    internal bool BeginHandover()
    {
        if (!IsCurrent) { return false; }
        return Interlocked.CompareExchange(ref handingOver, 1, 0) == 0;
    }

    internal void CompleteHandover(long releasedGeneration)
    {
        if (!IsAdmitted || releasedGeneration != generation())
        { Retire(); return; }
        Interlocked.Exchange(ref expectedGeneration, releasedGeneration);
        Volatile.Write(ref handingOver, 0);
    }

    public bool IsAuthoringDecisionCurrent { get { lock (authoringGate) { return authoringDecision?.IsCurrent == true; } } }

    public AuthoringDecision OpenAuthoringDecision(string choice, TimeProvider time)
    {
        lock (authoringGate)
        {
            if (!IsCurrent || authoringDecision is not null
                || choice is not ("Interpret editor intent" or "Send for local authoring" or "Use proposed draft"))
            { throw new InvalidOperationException("The original authoring decision is no longer available."); }
            return authoringDecision = new(this, choice, time, generation());
        }
    }

    /// <summary>One displayed authoring decision; only its admitted next capture can transfer the original input.</summary>
    public sealed class AuthoringDecision : IDisposable
    {
        private readonly CustomizationVoiceRequest owner;
        private readonly string choice;
        private readonly TimeProvider time;
        private readonly DateTimeOffset expires;
        private readonly long originalGeneration;
        private long? captured;
        private bool consumed;

        internal AuthoringDecision(CustomizationVoiceRequest owner, string choice, TimeProvider time, long originalGeneration)
        {
            this.owner = owner;
            this.choice = choice;
            this.time = time;
            this.originalGeneration = originalGeneration;
            expires = time.GetUtcNow().AddMinutes(2);
        }

        private bool Available => !consumed && ReferenceEquals(owner.authoringDecision, this)
            && owner.IsAdmitted && time.GetUtcNow() < expires;

        public bool IsCurrent { get { lock (owner.authoringGate) { return Available && owner.CurrentGeneration == (captured ?? originalGeneration); } } }

        public void Capture(long admittedGeneration)
        {
            lock (owner.authoringGate)
            {
                if (!Available || captured is not null || admittedGeneration != originalGeneration + 1
                    || admittedGeneration != owner.CurrentGeneration)
                { owner.Retire(); return; }
                captured = admittedGeneration;
            }
        }

        public void Accept(string label, RequestOrigin origin)
        {
            lock (owner.authoringGate)
            {
                if (!IsCurrent || !string.Equals(label, choice, StringComparison.Ordinal) && !string.Equals(label, "Cancel", StringComparison.Ordinal)
                    || (origin == RequestOrigin.ActivatedVoice ? captured is null
                        : origin != RequestOrigin.LocalUi || captured is not null))
                { owner.Retire(); throw new InvalidOperationException("The exact authoring reply is no longer current."); }
                consumed = true;
                if (string.Equals(label, "Cancel", StringComparison.Ordinal)) { owner.Retire(); }
                else { Interlocked.Exchange(ref owner.expectedGeneration, captured ?? originalGeneration); }
                owner.authoringDecision = null;
            }
        }

        public void Dispose()
        {
            lock (owner.authoringGate)
            {
                if (!ReferenceEquals(owner.authoringDecision, this)) { return; }
                owner.authoringDecision = null;
                if (captured is not null || owner.CurrentGeneration != originalGeneration) { owner.Retire(); }
            }
        }
    }

    public void Retire() => Interlocked.Exchange(ref retired, 1);
}
