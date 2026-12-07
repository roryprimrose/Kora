using Kora.Core.Dependencies;

namespace Kora.Application.Dependencies;

/// <summary>No optional input backend is selected by D-002 or registered in production.</summary>
public sealed class UnavailableSpeechComponentRuntime : ISpeechComponentRuntime
{
    public void HoldUnavailable(SpeechComponentDefinition component) =>
        throw new InvalidOperationException("The unavailable runtime cannot establish exclusive joined asset ownership.");
    public SpeechComponentRuntimeObservation Observe(SpeechComponentDefinition component) =>
        new(SpeechComponentCompatibility.Unavailable, SpeechComponentFunctionalEvidence.Unavailable,
            "This release has no registered backend for optional speech input. Use a supported installed speech-input profile; no component preparation or capture is available.");

    public ValueTask<SpeechComponentMutationAdmission> TryAcquireExclusiveAsync(SpeechComponentDefinition component,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(new SpeechComponentMutationAdmission(SpeechComponentMutationState.Unavailable));
    }

    public Task<SpeechComponentRuntimeObservation> VerifyAsync(SpeechComponentDefinition component, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Observe(component));
    }
}