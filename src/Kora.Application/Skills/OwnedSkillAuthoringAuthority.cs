using System.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.Skills;

/// <summary>Original authority can only be narrowed, never recaptured by a later native confirmation.</summary>
public sealed class OwnedSkillAuthoringAuthority(RequestOrigin origin, Func<bool> eligible)
{
    internal OwnedSkillQuestionContinuation? Questions { get; init; }
    internal Func<string, Func<bool>, OwnedSkillAuthoringAuthority, OwnedSkillAuthoringAuthority, CancellationToken, Task<bool?>>? FixtureReadback { get; init; }

    internal IDisposable? OpenFixtureReply(IQuestionVoiceRecognitionService capture, OwnedSkillAuthoringAuthority fixture)
    {
        var first = Questions?.OpenExact(capture);
        try
        {
            var second = ReferenceEquals(Questions, fixture.Questions) ? null : fixture.Questions?.OpenExact(capture);
            return new FixtureReply(first, second);
        }

        catch
        {
            first?.Dispose();
            throw;
        }
    }

    internal void AcknowledgeFixtureReply(long generation, OwnedSkillAuthoringAuthority fixture)
    {
        Questions?.AcknowledgeExact(generation);
        if (!ReferenceEquals(Questions, fixture.Questions)) { fixture.Questions?.AcknowledgeExact(generation); }
    }

    private sealed class FixtureReply(IDisposable? first, IDisposable? second) : IDisposable
    {
        public void Dispose()
        {
            second?.Dispose();
            first?.Dispose();
        }
    }
    private int retired;
    public ActivityContext? OriginalActivityContext { get; } = Activity.Current?.Context;
    public RequestOrigin Origin { get; } = origin is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice
        ? origin : throw new InvalidOperationException("Skill authoring requires original local user input.");
    public bool IsCurrent()
    {
        if (!eligible()) { Retire(); }
        return Volatile.Read(ref retired) == 0;
    }
    public void Retire() => Interlocked.Exchange(ref retired, 1);
}
