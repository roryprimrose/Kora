using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ConversationalReplyConfigurationService? conversationalReplies;
    private Func<bool> conversationalReplyNativeLifetime = static () => false;
    private bool conversationalReplySettingActive;
    public bool AreConversationalRepliesEnabled => conversationalReplies?.Get()?.Enabled == true;
    public bool IsConversationalReplySettingAvailable => conversationalReplies?.Get() is not null;
    public string ConversationalReplyStatus => conversationalReplies?.Get() is { } state
        ? state.Enabled ? "On." : "Off."
        : "This setting couldn’t be read. You can still answer with the buttons.";
    public bool CanChangeConversationalReplies => IsConversationalReplySettingAvailable && !conversationalReplySettingActive
        && conversationalReplyNativeLifetime() && IsCallMutationHostEligible && !IsResponseInteractionPending;
    public AsyncCommand EnableConversationalRepliesCommand { get; private set; } = null!;
    public AsyncCommand DisableConversationalRepliesCommand { get; private set; } = null!;

    public void BindConversationalReplyNativeLifetime(Func<bool> lifetime)
    {
        conversationalReplyNativeLifetime = lifetime;
        OnPropertyChanged(nameof(CanChangeConversationalReplies));
    }

    private void InitializeConversationalReplies(ConversationalReplyConfigurationService? service, Func<Func<Task>, AsyncCommand> createCommand)
    {
        conversationalReplies = service;
        if (service is not null)
        {
            try { service.Observe(); }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            { ApplicationLog.Error(logger, exception, "Reading conversational reply preference"); }
            service.Changed += OnConversationalReplyPreferenceChanged;
        }
        EnableConversationalRepliesCommand = createCommand(() => SetConversationalRepliesAsync(true));
        DisableConversationalRepliesCommand = createCommand(() => SetConversationalRepliesAsync(false));
    }

    private void OnConversationalReplyPreferenceChanged(object? sender, EventArgs args)
    {
        questionVoiceReplies?.Revalidate();
        sessionRoutingVoiceReply?.Revalidate();
        uiDispatcher.Post(() =>
        {
            OnPropertyChanged(nameof(AreConversationalRepliesEnabled));
            OnPropertyChanged(nameof(IsConversationalReplySettingAvailable));
            OnPropertyChanged(nameof(ConversationalReplyStatus));
            OnPropertyChanged(nameof(CanChangeConversationalReplies));
            NotifySpokenSendReplyChanged();
        });
    }

    private async Task SetConversationalRepliesAsync(bool enabled)
    {
        var service = conversationalReplies;
        var native = conversationalReplyNativeLifetime;
        if (service?.Get() is not { } state || !CanChangeConversationalReplies)
        {
            ShowFailure("Automatic voice reply settings aren't available.", "Use the current unlocked owning Settings window with no pending question or approval.",
                actions: [new(ResponseActionKind.OpenSettings, "Open automatic voice replies", "settings.speech-audio.input.conversational-replies")]);
            return;
        }
        var origin = OriginalOrigin(SecurityAuditInitiator.LocalUser);
        var admitted = CaptureAudioControlEligibility(origin);
        bool Eligible() => !disposed && admitted() && ReferenceEquals(native, conversationalReplyNativeLifetime) && native();
        conversationalReplySettingActive = true;
        OnPropertyChanged(nameof(CanChangeConversationalReplies));
        try
        {
            if (!await service.SetAsync(enabled, state.Revision, CallPolicyRevision, origin,
                SecurityAuditInitiator.LocalUser, communicationPolicy, Eligible, CancellationToken.None))
            { ShowFailure("Automatic voice reply setting denied.", "The current call or input method doesn't allow this change. Check the setting before making a new request."); }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Changing conversational reply preference");
            ShowFailure("Automatic voice reply setting not confirmed.", "Automatic replies remain unavailable. Check the saved setting and its audit result before changing it again.",
                actions: [new(ResponseActionKind.OpenSettings, "Open automatic voice replies", "settings.speech-audio.input.conversational-replies")]);
        }
        finally
        {
            conversationalReplySettingActive = false;
            OnConversationalReplyPreferenceChanged(this, EventArgs.Empty);
        }
    }
}
