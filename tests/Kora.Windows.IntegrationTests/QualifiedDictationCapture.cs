using Kora.Core.Voice;

namespace Kora.Windows.IntegrationTests;

internal sealed class QualifiedDictationCapture(IActivatedVoiceRecognitionService inner) : IActivatedVoiceRecognitionService, IProvisionalVoiceRecognitionService
{
        public IDisposable? ObserveProvisionalTranscripts(long generation, Action<ProvisionalTranscriptSnapshot> observer) =>
            (inner as IProvisionalVoiceRecognitionService)?.ObserveProvisionalTranscripts(generation, observer);
        public event EventHandler<VoiceTranscriptEventArgs>? TranscriptRecognized
        { add => inner.TranscriptRecognized += value; remove => inner.TranscriptRecognized -= value; }
        public event EventHandler<VoiceRecognitionFailureEventArgs>? RecognitionFailed
        { add => inner.RecognitionFailed += value; remove => inner.RecognitionFailed -= value; }
        public event EventHandler<VoiceCaptureStateChangedEventArgs>? CaptureStateChanged
        { add => inner.CaptureStateChanged += value; remove => inner.CaptureStateChanged -= value; }
        public event EventHandler<VoiceRecognitionCompletedEventArgs>? RecognitionCompleted
        { add => inner.RecognitionCompleted += value; remove => inner.RecognitionCompleted -= value; }
        public bool IsLiteralDictationAvailable => true;
        public bool IsAmbientListeningAvailable => inner.IsAmbientListeningAvailable;
        public bool IsCaptureQuiescent => inner.IsCaptureQuiescent;
        public bool IsListening => inner.IsListening;
        public long Generation => inner.Generation;
        public long CaptureGeneration => inner.CaptureGeneration;
        public bool AcceptCaptureGeneration(long generation) => inner.AcceptCaptureGeneration(generation);
        public void InvalidateCapture() => inner.InvalidateCapture();
        public Task BeginPushToTalkAsync(MicrophoneDevice microphone, IEnumerable<string> phrases,
            string? assistantName = null, CancellationToken cancellationToken = default) =>
            inner.BeginPushToTalkAsync(microphone, phrases, assistantName, cancellationToken);
        public Task EndPushToTalkAsync(CancellationToken cancellationToken = default) => inner.EndPushToTalkAsync(cancellationToken);
        public Task StopAsync(CancellationToken cancellationToken = default) => inner.StopAsync(cancellationToken);
        public IReadOnlyList<MicrophoneDevice> GetMicrophones() => throw new InvalidOperationException("No device discovery.");
        public MicrophoneDevice? GetDefaultMicrophone() => throw new InvalidOperationException("No device selection.");
        public Task StartAsync(MicrophoneDevice microphone, IEnumerable<string> phrases, string? assistantName = null,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("No general input.");
        public Task EndCaptureAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException("No general input.");
        public ValueTask DisposeAsync() => throw new InvalidOperationException("The fixture owns native capture.");
}
