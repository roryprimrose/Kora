using System.Runtime.InteropServices;

using Kora.Core.Voice;

using NAudio.CoreAudioApi;
using NAudio.Wave;

using Windows.Media;
using Windows.Media.Capture;
using Windows.Media.Effects;

namespace Kora.Windows.Audio;

internal sealed class WindowsPlaybackDiscrimination(IAudioDevicePreferences preferences)
    : WindowsHandsFreeAudioStage.IPlaybackDiscriminationFactory
{
    /// <summary>The platform seam supplies processed PCM and reports changes to its original discrimination.</summary>
    internal interface INativeCapture : IAsyncDisposable
    {
        event CaptureDataAvailableHandler? DataAvailable;
        event EventHandler? Lost;
        bool IsAvailable { get; }
        void Start();
    }

    // Neither ordinary wake qualification nor Development Preview opts into playback capture.
    private static readonly (string Name, SpeechInputSelection Selection, string Capture, string Render)[] QualifiedProfiles = [];

    public bool SupportsProfile(string assistantName, SpeechInputSelection selection) =>
        QualifiedProfiles.Any(profile => string.Equals(profile.Name, assistantName, StringComparison.Ordinal)
            && profile.Selection == selection);

    public async Task<IHandsFreeMicrophone> OpenAsync(HandsFreeAudioBinding binding)
    {
        if (!SupportsProfile(binding.AssistantName, binding.Profile.Selection))
        { throw new InvalidOperationException("No independently qualified playback-discrimination profile is installed."); }
        var savedOutput = preferences.LoadOutputDeviceId();
        using var devices = new MMDeviceEnumerator();
        var render = savedOutput is null ? devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            : devices.GetDevice(savedOutput);
        WasapiRecorder? recorder = null;
        MMDevice? capture = null;
        try
        {
            bool Admitted() => binding.CanCapture()
                && string.Equals(preferences.LoadOutputDeviceId(), savedOutput, StringComparison.Ordinal);
            (recorder, capture) = await WindowsActivatedCaptureFactory.OpenMicrophoneAsync(
                binding.Microphone, Admitted, render).ConfigureAwait(false);
            if (capture is null || !Admitted()
                || !QualifiedProfiles.Any(profile => string.Equals(profile.Name, binding.AssistantName, StringComparison.Ordinal)
                    && profile.Selection == binding.Profile.Selection
                    && string.Equals(profile.Capture, capture.ID, StringComparison.Ordinal)
                    && string.Equals(profile.Render, render.ID, StringComparison.Ordinal)))
            { throw new InvalidOperationException("The exact capture/render pair has no playback-exclusion qualification."); }
            return new Capture(binding, new NativeCapture(recorder, capture, render, Admitted));
        }
        catch
        {
            // A failed join retains the endpoints; they cannot be released under native capture.
            if (recorder is not null) { await recorder.DisposeAsync().ConfigureAwait(false); }
            capture?.Dispose();
            render.Dispose();
            throw;
        }
    }

    internal sealed class Capture : IHandsFreeMicrophone, IPlaybackDiscrimination
    {
        private readonly HandsFreeAudioBinding binding;
        private readonly INativeCapture native;
        private readonly Lock processing = new();
        private readonly Lock lifetime = new();
        private Task? release;
        private long? nextPosition;
        private long? lastTimestamp;
        private int retired;
        private bool started;

        internal Capture(HandsFreeAudioBinding binding, INativeCapture native)
        {
            this.binding = binding;
            this.native = native;
            native.DataAvailable += OnData;
            native.Lost += OnLost;
        }

        public long Generation => binding.Generation;
        public bool IsAvailable => Volatile.Read(ref retired) == 0 && started && binding.CanCapture() && native.IsAvailable;
        public event HandsFreeSamplesAvailable? Samples;
        public event EventHandler? Failed;
        public event EventHandler? Lost;

        public void Start()
        {
            lock (processing)
            {
                if (started || Volatile.Read(ref retired) != 0 || !binding.CanCapture())
                { throw new InvalidOperationException("The original playback capture cannot be started or reused."); }
                try
                {
                    native.Start();
                    started = true;
                    if (IsAvailable) { return; }
                    throw new InvalidOperationException("Current-generation playback discrimination was not confirmed.");
                }
                catch
                {
                    OnLost(this, EventArgs.Empty);
                    throw;
                }
            }
        }

        private void OnLost(object? sender, EventArgs args)
        {
            if (Interlocked.Exchange(ref retired, 1) != 0) { return; }
            Lost?.Invoke(this, EventArgs.Empty);
            Failed?.Invoke(this, EventArgs.Empty);
        }

        private void OnData(ReadOnlySpan<byte> audio, AudioClientBufferFlags flags, long position, long timestamp)
        {
            if (Volatile.Read(ref retired) != 0) { return; }
            try
            {
                lock (processing)
                {
                    if (!IsAvailable || audio.Length == 0 || audio.Length % 2 != 0 || audio.Length > 64000
                        || position < 0 || timestamp < 0 || flags.HasFlag(AudioClientBufferFlags.TimestampError)
                        || nextPosition is not null && (position != nextPosition || flags.HasFlag(AudioClientBufferFlags.DataDiscontinuity))
                        || lastTimestamp is { } previous && timestamp < previous)
                    { OnLost(this, EventArgs.Empty); return; }
                    nextPosition = checked(position + audio.Length / 2);
                    lastTimestamp = timestamp;
                    if (flags.HasFlag(AudioClientBufferFlags.Silent))
                    {
                        var silence = new short[audio.Length / 2];
                        try { if (IsAvailable) { Samples?.Invoke(silence); } }
                        finally { Array.Clear(silence); }
                    }
                    else if (IsAvailable) { Samples?.Invoke(MemoryMarshal.Cast<byte, short>(audio)); }
                    if (!IsAvailable) { OnLost(this, EventArgs.Empty); }
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException) { OnLost(this, EventArgs.Empty); }
        }

        public ValueTask DisposeAsync()
        {
            lock (lifetime) { return new(release ??= ReleaseAsync()); }
        }

        private async Task ReleaseAsync()
        {
            Interlocked.Exchange(ref retired, 1);
            native.DataAvailable -= OnData;
            native.Lost -= OnLost;
            await native.DisposeAsync().ConfigureAwait(false);
            await Task.Run(() => { lock (processing) { } }, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private sealed class NativeCapture : INativeCapture
    {
        private readonly WasapiRecorder recorder;
        private readonly MMDevice capture;
        private readonly MMDevice render;
        private readonly Func<bool> admitted;
        private readonly MMDeviceEnumerator devices;
        private readonly MMDeviceNotificationClient notifications;
        private readonly AudioCaptureEffectsManager effects;
        private int retired;

        internal NativeCapture(WasapiRecorder recorder, MMDevice capture, MMDevice render, Func<bool> admitted)
        {
            this.recorder = recorder;
            this.capture = capture;
            this.render = render;
            this.admitted = admitted;
            // Failure to obtain effect observations is an unavailable open, never reference-only success.
            effects = AudioEffectsManager.CreateAudioCaptureEffectsManager(capture.ID, MediaCategory.Communications, AudioProcessing.Default);
            devices = new();
            try
            {
                notifications = devices.CreateNotificationClient();
                notifications.DeviceRemoved += OnDeviceChanged;
                notifications.DeviceStateChanged += OnDeviceChanged;
                notifications.DefaultDeviceChanged += OnDeviceChanged;
                notifications.PropertyValueChanged += OnDeviceChanged;
                effects.AudioCaptureEffectsChanged += OnEffectsChanged;
                recorder.RecordingStopped += OnStopped;
            }
            catch { devices.Dispose(); throw; }
        }

        public bool IsAvailable => Volatile.Read(ref retired) == 0 && admitted()
            && capture.State == DeviceState.Active && render.State == DeviceState.Active
            && recorder.AcousticEchoCancellationControl is not null
            && effects.GetAudioCaptureEffects().Any(effect => effect.AudioEffectType == AudioEffectType.AcousticEchoCancellation);

        public event CaptureDataAvailableHandler? DataAvailable
        {
            add => recorder.DataAvailable += value;
            remove => recorder.DataAvailable -= value;
        }
        public event EventHandler? Lost;
        public void Start() => recorder.StartRecording();

        private void OnEffectsChanged(AudioCaptureEffectsManager sender, object args) => Retire();
        private void OnDeviceChanged(object? sender, DeviceNotificationEventArgs args) => Retire();
        private void OnStopped(object? sender, StoppedEventArgs args) => Retire();
        private void Retire()
        {
            if (Interlocked.Exchange(ref retired, 1) == 0) { Lost?.Invoke(this, EventArgs.Empty); }
        }

        public async ValueTask DisposeAsync()
        {
            Interlocked.Exchange(ref retired, 1);
            effects.AudioCaptureEffectsChanged -= OnEffectsChanged;
            notifications.DeviceRemoved -= OnDeviceChanged;
            notifications.DeviceStateChanged -= OnDeviceChanged;
            notifications.DefaultDeviceChanged -= OnDeviceChanged;
            notifications.PropertyValueChanged -= OnDeviceChanged;
            recorder.RecordingStopped -= OnStopped;
            await Task.Run(recorder.StopRecording, CancellationToken.None).ConfigureAwait(false);
            await recorder.DisposeAsync().ConfigureAwait(false);
            notifications.Dispose();
            devices.Dispose();
            capture.Dispose();
            render.Dispose();
        }
    }
}
