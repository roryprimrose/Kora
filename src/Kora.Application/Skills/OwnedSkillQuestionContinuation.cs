using Kora.Core.Voice;

namespace Kora.Application.Skills;

/// <summary>Consumes original activation admission only for the lifetime of an exact host-owned data collection.</summary>
internal sealed class OwnedSkillQuestionContinuation(Func<bool> original, Func<bool> stable, Func<long> generation)
{
    private readonly Lock gate = new();
    private bool collecting;
    private bool completed;
    private long admittedGeneration;
    private IQuestionVoiceRecognitionService? exactCapture;
    private long originalCaptureGeneration;
    private long? exactGeneration;
    private bool exactAcknowledged;
    private bool retired;

    internal bool IsCurrent()
    {
        lock (gate)
        {
            if (exactCapture is { } capture)
            {
                var current = capture.CaptureGeneration;
                if (exactGeneration is null && current != originalCaptureGeneration)
                {
                    if (current != originalCaptureGeneration + 1) { retired = true; }
                    else { exactGeneration = current; }
                }
                if (exactGeneration is { } exact && current != exact) { retired = true; }
            }
            return !retired && stable() && (collecting || (completed ? generation() == admittedGeneration : original()));
        }
    }

    internal IDisposable Open()
    {
        lock (gate)
        {
            if (collecting || !IsCurrent())
            { throw new InvalidOperationException("The exact original activation cannot open another skill input collection."); }
            collecting = true;
            return new Collection(this);
        }
    }

    internal IDisposable OpenExact(IQuestionVoiceRecognitionService capture)
    {
        lock (gate)
        {
            var collection = Open();
            exactCapture = capture;
            originalCaptureGeneration = capture.CaptureGeneration;
            exactGeneration = null;
            exactAcknowledged = false;
            return collection;
        }
    }

    internal void AcknowledgeExact(long successor)
    {
        lock (gate)
        {
            if (exactCapture is null || !IsCurrent() || exactGeneration != successor)
            {
                retired = true;
                throw new InvalidOperationException("The simulated test reply capture is not the exact admitted successor.");
            }
            exactAcknowledged = true;
        }
    }

    private void Complete()
    {
        lock (gate)
        {
            if (exactCapture is not null)
            {
                if (!IsCurrent() || exactGeneration is not null && !exactAcknowledged) { retired = true; }
                exactCapture = null;
                exactGeneration = null;
            }
            admittedGeneration = generation();
            completed = true;
            collecting = false;
        }
    }

    private sealed class Collection(OwnedSkillQuestionContinuation owner) : IDisposable
    {
        private int disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) { owner.Complete(); }
        }
    }
}
