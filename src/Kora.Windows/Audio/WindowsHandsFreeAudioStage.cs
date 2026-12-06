using System.Collections.ObjectModel;

using Kora.Core.Configuration;
using Kora.Core.Voice;

namespace Kora.Windows.Audio;

public sealed class WindowsHandsFreeAudioStage : IHandsFreeAudioStage
{
    /// <summary>Opens only independently qualified, exact capture/render/name profiles.</summary>
    internal interface IPlaybackDiscriminationFactory
    {
        bool SupportsProfile(string assistantName, SpeechInputSelection selection);
        Task<IHandsFreeMicrophone> OpenAsync(HandsFreeAudioBinding binding);
    }

    private readonly ReadOnlyCollection<HandsFreeNativeProfile> profiles;
    private readonly HandsFreeSetupRuntime? setup;
    private readonly IHandsFreeNativeFactory factory;
    private readonly IPlaybackDiscriminationFactory? playback;
    private IReadOnlyList<HandsFreeNativeProfile> Profiles => setup?.Profiles ?? profiles;

    public WindowsHandsFreeAudioStage() : this([]) { }
    public WindowsHandsFreeAudioStage(HandsFreeSetupRuntime setup) : this(setup, new HandsFreeNativeFactory()) { }
    public WindowsHandsFreeAudioStage(HandsFreeSetupRuntime setup, IAudioDevicePreferences preferences)
        : this(setup.Profiles, new HandsFreeNativeFactory(), new WindowsPlaybackDiscrimination(preferences)) => this.setup = setup;
    internal WindowsHandsFreeAudioStage(HandsFreeSetupRuntime setup, IHandsFreeNativeFactory factory)
        : this(setup.Profiles, factory) => this.setup = setup;
    internal WindowsHandsFreeAudioStage(IReadOnlyList<HandsFreeNativeProfile> profiles, IHandsFreeNativeFactory? factory = null,
        IPlaybackDiscriminationFactory? playback = null)
    {
        this.profiles = Array.AsReadOnly(profiles.ToArray());
        this.factory = factory ?? new HandsFreeNativeFactory();
        this.playback = playback;
    }
    // Listening needs the downloaded wake data; offering the profile doesn't, because choosing it downloads the data.
    public bool IsAvailable => setup?.IsPlatformCompatible != false && setup?.IsCaptureHeld != true
        && Profiles.Any(profile => profile.CaptureQualified && profile.IsDownloaded);
    public bool SupportsProfile(string assistantName, SpeechInputSelection selection) =>
        selection == SpeechInputProfileCatalogue.NativeWakeSelection && setup?.IsPlatformCompatible != false
        && setup?.IsCaptureHeld != true
        && Profiles.Count(profile => profile.CaptureQualified && profile.Names.Contains(assistantName)) == 1;

    public async Task<IAsyncDisposable> PrepareProfileAsync(
        string assistantName, SpeechInputSelection selection, CancellationToken cancellationToken)
    {
        if (!SupportsProfile(assistantName, selection))
        {
            throw new InvalidOperationException("The exact configured name/profile is unavailable.");
        }
        var profile = Profiles.Single(candidate => candidate.CaptureQualified && candidate.Names.Contains(assistantName));
        HandsFreeSetupRuntime.CaptureOwnership? ownership = null;
        HandsFreeAssetLease? assets = null;
        try
        {
            if (setup is not null)
            {
                ownership = await setup.TryAcquireOwnershipAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("Speech assets remain owned; no replacement is admitted.");
            }
            assets = await profile.BindAsync(cancellationToken, ownership).ConfigureAwait(false);
            await PocketSphinxKeywordConfiguration.CreateAsync(profile, assistantName, cancellationToken).ConfigureAwait(false);
            if (ownership?.Token.IsCancellationRequested == true)
            { throw new OperationCanceledException("Speech-model removal retired the pending profile preparation."); }
            if (ownership is not null && !ownership.Attach(() => assets.DisposeAsync().AsTask()))
            { throw new OperationCanceledException("Speech-model removal retired the prepared profile."); }
            return assets;
        }
        catch
        {
            try
            {
                if (assets is not null) { await assets.DisposeAsync().ConfigureAwait(false); }
                else if (ownership is not null) { await ownership.DisposeAsync().ConfigureAwait(false); }
            }
            catch { ownership?.Fail(); throw; }
            throw;
        }
    }

    public bool SupportsSpeechInterruption(string assistantName, SpeechInputSelection selection) =>
        SupportsProfile(assistantName, selection) && playback?.SupportsProfile(assistantName, selection) == true;

    public Task<IHandsFreeAudioSession> OpenAsync(HandsFreeAudioBinding binding, CancellationToken cancellationToken) =>
        OpenCoreAsync(binding, duringPlayback: false, cancellationToken);

    public Task<IHandsFreeAudioSession> OpenSpeechInterruptionAsync(HandsFreeAudioBinding binding, CancellationToken cancellationToken) =>
        OpenCoreAsync(binding, duringPlayback: true, cancellationToken);

    private async Task<IHandsFreeAudioSession> OpenCoreAsync(
        HandsFreeAudioBinding binding, bool duringPlayback, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();
        binding.Profile.Selection.Validate();
        if (duringPlayback && !SupportsSpeechInterruption(binding.AssistantName, binding.Profile.Selection))
        { throw new InvalidOperationException("The exact playback-discriminating name/profile is unavailable."); }
        var profile = Profiles.SingleOrDefault(candidate => candidate.CaptureQualified && candidate.Names.Contains(binding.AssistantName));
        if (profile is null || setup?.IsPlatformCompatible == false || setup?.IsCaptureHeld == true
            || (binding.Profile.Selection.ProfileId is SpeechInputProfileCatalogue.NativeWakeProfileId
                ? !SupportsProfile(binding.AssistantName, binding.Profile.Selection)
                : !string.Equals(binding.AssistantName, AssistantNameRules.DefaultName, StringComparison.Ordinal)
                    || SpeechInputProfileCatalogue.UnavailableReason(binding.Profile.Selection) is not null))
        {
            throw new InvalidOperationException("The exact local native/model/name/playback profile is unavailable. Use push-to-talk or native controls.");
        }
        HandsFreeSetupRuntime.CaptureOwnership? ownership = null;
        bool Admitted() => profile.CaptureQualified && (!duringPlayback
                || playback?.SupportsProfile(binding.AssistantName, binding.Profile.Selection) == true)
            && !cancellationToken.IsCancellationRequested
            && ownership?.Token.IsCancellationRequested != true && binding.CanCapture();
        if (!Admitted()) { throw new OperationCanceledException("Fresh hands-free admission is unavailable."); }
        var timing = binding.Timing;
        timing.Validate();
        binding = binding with { Timing = timing };
        HandsFreeAssetLease? assets = null;
        IHandsFreeKeywordDetector? detector = null;
        IHandsFreeCommandEndpoint? endpoint = null;
        IHandsFreeMicrophone? microphone = null;
        WindowsHandsFreeAudioSession? session = null;
        try
        {
            if (setup is not null)
            {
                ownership = await setup.TryAcquireOwnershipAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("Speech assets are owned by setup or another capture. Wait for release, then explicitly retry.");
            }
            assets = await profile.BindAsync(cancellationToken).ConfigureAwait(false);
            var keyword = await PocketSphinxKeywordConfiguration.CreateAsync(profile, binding.AssistantName, cancellationToken).ConfigureAwait(false);
            if (!Admitted()) { throw new OperationCanceledException("Hands-free admission changed during exact keyword preparation."); }
            detector = await Task.Run(() => factory.CreateKeyword(profile, keyword),
                CancellationToken.None).ConfigureAwait(false);
            endpoint = await Task.Run(() => factory.CreateEndpoint(profile, timing),
                CancellationToken.None).ConfigureAwait(false);
            if (!Admitted()) { throw new OperationCanceledException("Hands-free admission changed while loading native resources."); }
            var admittedBinding = binding with { CanCapture = Admitted };
            microphone = duringPlayback ? await playback!.OpenAsync(admittedBinding).ConfigureAwait(false)
                : await factory.OpenMicrophoneAsync(admittedBinding, Admitted).ConfigureAwait(false);
            var discrimination = duringPlayback ? microphone as IPlaybackDiscrimination : null;
            if (duringPlayback && discrimination is null)
            { throw new InvalidOperationException("Playback capture did not provide generation-bound discrimination."); }
            session = new(admittedBinding, microphone, detector, endpoint, assets,
                stream => factory.OpenCommandAsync(admittedBinding, stream, Admitted), ownership, discrimination);
            if (ownership is not null && !ownership.Attach(() => session.DisposeAsync().AsTask()))
            { throw new OperationCanceledException("Speech-model removal retired the pending capture open."); }
            if (!Admitted()) { throw new OperationCanceledException("Hands-free admission changed before native start."); }
            session.Start();
            if (!Admitted()) { throw new OperationCanceledException("Hands-free admission changed during native start."); }
            return session;
        }
        catch
        {
            if (session is not null) { await session.DisposeAsync().ConfigureAwait(false); }
            else
            {
                try
                {
                    try { if (microphone is not null) { await microphone.DisposeAsync().ConfigureAwait(false); } }
                    finally
                    {
                        try { detector?.Dispose(); }
                        finally
                        {
                            try { endpoint?.Dispose(); }
                            finally { if (assets is not null) { await assets.DisposeAsync().ConfigureAwait(false); } }
                        }
                    }
                }
                catch { ownership?.Fail(); throw; }
                if (ownership is not null) { await ownership.DisposeAsync().ConfigureAwait(false); }
            }
            throw;
        }
    }
}