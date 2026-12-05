using System.Runtime.InteropServices;
using System.Security.Cryptography;

using AwesomeAssertions;

using Kora.Core.Voice;
using Kora.Windows.Audio;

using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Kora.Windows.IntegrationTests.Audio;

public sealed class WindowsPlaybackDiscriminationTests
{
    [Fact]
    public async Task QualifiedStageFeedsOnlyDiscriminatedPostNamePcmAndNeverOpensOrdinaryMicrophone()
    {
        using var assets = new Assets();
        var native = new NativeCapture();
        var playback = new PlaybackFactory(native);
        var factory = new NativeFactory();
        var stage = new WindowsHandsFreeAudioStage([assets.Profile], factory, playback);
        stage.SupportsSpeechInterruption("Kora", SpeechInputProfileCatalogue.NativeWakeSelection).Should().BeTrue();
        await using var session = await stage.OpenSpeechInterruptionAsync(Binding(), TestContext.Current.CancellationToken);
        native.Emit(new short[160], position: 1000);
        factory.CommandOpens.Should().Be(0);
        native.Emit(Enumerable.Repeat((short)7, 160).Concat(Enumerable.Repeat((short)9, 160)).ToArray(), position: 1160);
        var wake = await session.WaitForWakeAsync(TestContext.Current.CancellationToken);
        wake.CommandStartSample.Should().Be(320);
        wake.PlaybackExcluded.Should().BeTrue();
        var capturing = session.CaptureCommandAsync(wake, TestContext.Current.CancellationToken);
        var bytes = new byte[320];
        await factory.Stream!.ReadExactlyAsync(bytes, TestContext.Current.CancellationToken);
        MemoryMarshal.Cast<byte, short>(bytes).ToArray().Should().AllBeEquivalentTo((short)9);
        factory.Command.Transcript("stop speaking");
        factory.Command.Done.SetResult();
        (await capturing)!.Transcript.Should().Be("stop speaking");
        factory.CommandOpens.Should().Be(1);
        await session.DisposeAsync();
        session.IsQuiescent.Should().BeTrue();
        native.ReleaseAttempts.Should().Be(1);
    }

    [Fact]
    public async Task UnqualifiedProfileDoesNotReadPreferencesOrOpenNativeCapture()
    {
        var factory = new WindowsPlaybackDiscrimination(new InaccessiblePreferences());
        factory.SupportsProfile("Kora", SpeechInputProfileCatalogue.NativeWakeSelection).Should().BeFalse();
        await FluentActions.Awaiting(() => factory.OpenAsync(Binding())).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => new WindowsHandsFreeAudioStage().OpenSpeechInterruptionAsync(
            Binding(), TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task OnlyProcessedPcmIsForwardedWithoutDroppingInsertingOrReorderingSamples()
    {
        var native = new NativeCapture();
        await using var capture = new WindowsPlaybackDiscrimination.Capture(Binding(), native);
        var samples = new List<short>();
        capture.Samples += audio => samples.AddRange(audio.ToArray());
        capture.Start();
        capture.Generation.Should().Be(-21);
        capture.IsAvailable.Should().BeTrue();
        // The deterministic platform seam supplies playback-excluded PCM, not microphone/render subtraction in managed code.
        native.Emit([0, 0, 0, 0], position: 240);
        native.Emit([23, 24, 25], position: 244, timestamp: 2);
        native.Emit([99, 99], position: 247, timestamp: 3, flags: AudioClientBufferFlags.Silent);
        samples.Should().Equal(0, 0, 0, 0, 23, 24, 25, 0, 0);
    }

    [Theory]
    [InlineData("missing-at-start")]
    [InlineData("lost-event")]
    [InlineData("lost-observation")]
    [InlineData("admission")]
    [InlineData("gap")]
    [InlineData("backwards-clock")]
    [InlineData("discontinuity")]
    [InlineData("timestamp-error")]
    public async Task MissingOrLostDiscriminationRetiresGenerationWithoutPassingLaterPcm(string loss)
    {
        var native = new NativeCapture { Available = loss is not "missing-at-start" };
        var admitted = true;
        await using var capture = new WindowsPlaybackDiscrimination.Capture(Binding() with { CanCapture = () => admitted }, native);
        var delivered = 0;
        var lost = 0;
        var failures = 0;
        capture.Samples += _ => delivered++;
        capture.Lost += (_, _) => lost++;
        capture.Failed += (_, _) => failures++;
        if (loss is "missing-at-start") { capture.Invoking(value => value.Start()).Should().Throw<InvalidOperationException>(); }
        else
        {
            capture.Start();
            native.Emit([1, 2], position: 0, timestamp: 10);
            if (loss is "lost-event") { native.Lose(); }
            if (loss is "lost-observation") { native.Available = false; }
            if (loss is "admission") { admitted = false; }
            var flags = loss switch
            {
                "discontinuity" => AudioClientBufferFlags.DataDiscontinuity,
                "timestamp-error" => AudioClientBufferFlags.TimestampError,
                _ => AudioClientBufferFlags.None,
            };
            native.Emit([3, 4], position: loss is "gap" ? 9 : 2,
                timestamp: loss is "backwards-clock" ? 9 : 11, flags);
        }
        native.Available = true;
        admitted = true;
        native.Emit([8, 9], position: 4, timestamp: 12);
        capture.IsAvailable.Should().BeFalse("a later capability observation must not renew this generation");
        delivered.Should().Be(loss is "missing-at-start" ? 0 : 1);
        lost.Should().Be(1);
        failures.Should().Be(1);
    }

    [Fact]
    public async Task DisposalRejectsAlreadyQueuedPcmAndWaitsForPhysicalNativeRelease()
    {
        var native = new NativeCapture { HoldRelease = true };
        var capture = new WindowsPlaybackDiscrimination.Capture(Binding(), native);
        var delivered = 0;
        capture.Samples += _ => delivered++;
        capture.Start();
        var late = native.QueueSamples();
        var release = capture.DisposeAsync().AsTask();
        await native.Closing.Task.WaitAsync(TestContext.Current.CancellationToken);
        late();
        release.IsCompleted.Should().BeFalse();
        capture.IsAvailable.Should().BeFalse();
        delivered.Should().Be(0);
        native.Released.SetResult();
        await release;
        await capture.DisposeAsync();
        native.ReleaseAttempts.Should().Be(1);
    }

    private static HandsFreeAudioBinding Binding() => new(-21, new("fixture", "Fixture"), "Kora",
        new(1, SpeechInputProfileCatalogue.NativeWakeSelection)) { CanCapture = static () => true };

    private sealed class InaccessiblePreferences : IAudioDevicePreferences
    {
        public string? LoadMicrophoneId() => throw new InvalidOperationException("Unqualified capture must not access preferences.");
        public string? LoadOutputDeviceId() => throw new InvalidOperationException("Unqualified capture must not access preferences.");
        public void SaveMicrophoneId(string microphoneId) => throw new InvalidOperationException("No preference writes are admitted.");
        public void SaveOutputDeviceId(string outputDeviceId) => throw new InvalidOperationException("No preference writes are admitted.");
        public void ClearMicrophoneId() => throw new InvalidOperationException("No preference writes are admitted.");
        public void ClearOutputDeviceId() => throw new InvalidOperationException("No preference writes are admitted.");
    }

    private sealed class PlaybackFactory(NativeCapture native) : WindowsHandsFreeAudioStage.IPlaybackDiscriminationFactory
    {
        public bool SupportsProfile(string assistantName, SpeechInputSelection selection) =>
            string.Equals(assistantName, "Kora", StringComparison.Ordinal) && selection == SpeechInputProfileCatalogue.NativeWakeSelection;
        public Task<IHandsFreeMicrophone> OpenAsync(HandsFreeAudioBinding binding) =>
            Task.FromResult<IHandsFreeMicrophone>(new WindowsPlaybackDiscrimination.Capture(binding, native));
    }

    private sealed class NativeFactory : IHandsFreeNativeFactory
    {
        public CommandCapture Command { get; } = new();
        public BlockingAudioStream? Stream { get; private set; }
        public int CommandOpens { get; private set; }
        public IHandsFreeKeywordDetector CreateKeyword(HandsFreeNativeProfile profile, PocketSphinxKeywordConfiguration configuration) => new Detector();
        public IHandsFreeCommandEndpoint CreateEndpoint(HandsFreeNativeProfile profile) => new Endpoint();
        public Task<IHandsFreeMicrophone> OpenMicrophoneAsync(HandsFreeAudioBinding binding, Func<bool> admitted) =>
            throw new InvalidOperationException("Playback capture must not fall back to the ordinary microphone.");
        public Task<IActivatedCapture> OpenCommandAsync(HandsFreeAudioBinding binding, BlockingAudioStream stream, Func<bool> admitted)
        {
            CommandOpens++;
            Stream = stream;
            return Task.FromResult<IActivatedCapture>(Command);
        }
    }

    private sealed class Detector : IHandsFreeKeywordDetector
    {
        public KeywordAudioSegment? Accept(ReadOnlySpan<short> audio) => audio.Contains((short)7) ? new(1, 1) : null;
        public void Dispose() { }
    }

    private sealed class Endpoint : IHandsFreeCommandEndpoint
    {
        public bool Accept(ReadOnlySpan<short> audio) => false;
        public void Dispose() { }
    }

    private sealed class CommandCapture : IActivatedCapture
    {
        public event ActivatedAudioAvailable? DataAvailable { add { } remove { } }
        public event EventHandler<VoiceTranscriptEventArgs>? TranscriptRecognized;
        public event EventHandler<VoiceRecognitionFailureEventArgs>? RecognitionFailed { add { } remove { } }
        public event EventHandler? SpeechDetected { add { } remove { } }
        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Completion => Done.Task;
        public long? RecorderReleasedTimestamp => null;
        public void Start() { }
        public void Transcript(string text) => TranscriptRecognized?.Invoke(this, new(text, 1));
        public Task ReleaseRecorder() => Task.CompletedTask;
        public void FinishRecognition(bool cancel) { if (cancel) { Done.TrySetResult(); } }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Assets : IDisposable
    {
        private readonly string root = Path.GetFullPath(Path.Combine(".scratch", "playback-discrimination-tests", Guid.NewGuid().ToString("N")));
        public HandsFreeNativeProfile Profile { get; }
        public Assets()
        {
            var model = Path.Combine(root, "model");
            Directory.CreateDirectory(model);
            var native = Path.Combine(root, "fixture.dll");
            var dictionary = Path.Combine(root, "dictionary.dict");
            var vad = Path.Combine(root, "vad.onnx");
            var modelFile = Path.Combine(model, "mdef");
            File.WriteAllBytes(native, [1]);
            File.WriteAllText(dictionary, "KORA K AO R AH");
            File.WriteAllBytes(vad, [2]);
            File.WriteAllBytes(modelFile, [3]);
            var files = new[] { native, dictionary, vad, modelFile }.Select(path =>
                new HandsFreeNativeAsset(path, new FileInfo(path).Length, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))));
            Profile = new(native, model, dictionary, vad, files, ["Kora"], "Deterministic fixture only");
        }
        public void Dispose() => Directory.Delete(root, recursive: true);
    }

    private sealed class NativeCapture : WindowsPlaybackDiscrimination.INativeCapture
    {
        public event CaptureDataAvailableHandler? DataAvailable;
        public event EventHandler? Lost;
        public bool Available { get; set; } = true;
        public bool IsAvailable => Available;
        public bool HoldRelease { get; init; }
        public int ReleaseAttempts { get; private set; }
        public TaskCompletionSource Closing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Start() { }
        public void Lose() { Available = false; Lost?.Invoke(this, EventArgs.Empty); }
        public void Emit(short[] samples, long position, long timestamp = 1, AudioClientBufferFlags flags = AudioClientBufferFlags.None) =>
            DataAvailable?.Invoke(MemoryMarshal.AsBytes(samples.AsSpan()), flags, position, timestamp);
        public Action QueueSamples()
        {
            var handler = DataAvailable;
            return () => handler?.Invoke(new byte[4], AudioClientBufferFlags.None, 0, 1);
        }
        public async ValueTask DisposeAsync()
        {
            ReleaseAttempts++;
            Closing.TrySetResult();
            if (HoldRelease) { await Released.Task.WaitAsync(TestContext.Current.CancellationToken); }
        }
    }
}
