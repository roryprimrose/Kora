using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

// Settings apply as soon as the user changes them. Settings that other channels change through a review and a
// separate confirmation run both steps here, so every eligibility and policy check still applies.
public sealed partial class MainViewModel
{
    private readonly Dictionary<string, string> voiceTimingInputs = new(StringComparer.Ordinal);
    private DetailPresentationMode? pendingDetailPresentation;
    private MarkdownDisplayMode? pendingMarkdownDisplay;
    private (string Id, long Revision)? settingIssue;

    // A confirmed Settings edit is visible in its control. Only retire a notice still owned by that edit.
    private bool CompleteSettingsEdit(SecurityAuditInitiator initiator, string id)
    {
        if (initiator != SecurityAuditInitiator.LocalUser) { return false; }
        if (settingIssue is { } issue && string.Equals(issue.Id, id, StringComparison.Ordinal)
            && issue.Revision == Interlocked.Read(ref webResponseRevision))
        {
            PresentResponse(AssistantState.Information, string.Empty, string.Empty, requestWindow: false, refreshOutput: false,
                sourceAssigned: () => settingIssue = null);
        }
        return true;
    }

    private Action? TrackSettingIssue(SecurityAuditInitiator initiator, string id) =>
        initiator == SecurityAuditInitiator.LocalUser
            ? () => settingIssue = (id, Interlocked.Read(ref webResponseRevision)) : null;

    private void ShowSettingFailure(SecurityAuditInitiator initiator, string id, string title, string body,
        IReadOnlyList<ResponseAction>? actions = null) =>
        PresentResponse(AssistantState.Failure, title, body, actions: actions, sourceAssigned: TrackSettingIssue(initiator, id));

    private void PresentSettingResult(SecurityAuditInitiator initiator, string id, AppearanceCommandOperation operation,
        bool confirmed, string title, string body, bool revealWindow = false)
    {
        if (confirmed && CompleteSettingsEdit(initiator, id)) { return; }
        PresentResponse(AssistantState.Information, title, body, refreshOutput: false,
            sourceAssigned: operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset
                ? TrackSettingIssue(initiator, id) : null);
        if (revealWindow)
        {
            forceVisualResponse = true;
            NotifyOutputPolicyChanged();
            if (CanRevealPrivatePresentation) { WindowActionRequested?.Invoke(this, WindowAction.Show); }
        }
    }

    public string CommandStartSecondsInput
    {
        get => VoiceTimingInput(VoiceCaptureTiming.CommandStartId);
        set => SetVoiceTimingInput(VoiceCaptureTiming.CommandStartId, value);
    }

    public string ReplyStartSecondsInput
    {
        get => VoiceTimingInput(VoiceCaptureTiming.ReplyStartId);
        set => SetVoiceTimingInput(VoiceCaptureTiming.ReplyStartId, value);
    }

    public string TrailingSilenceSecondsInput
    {
        get => VoiceTimingInput(VoiceCaptureTiming.TrailingSilenceId);
        set => SetVoiceTimingInput(VoiceCaptureTiming.TrailingSilenceId, value);
    }

    public string MaximumCaptureSecondsInput
    {
        get => VoiceTimingInput(VoiceCaptureTiming.MaximumCaptureId);
        set => SetVoiceTimingInput(VoiceCaptureTiming.MaximumCaptureId, value);
    }

    public bool IsCommandStartInputInvalid => IsVoiceTimingInputInvalid(VoiceCaptureTiming.CommandStartId);
    public bool IsReplyStartInputInvalid => IsVoiceTimingInputInvalid(VoiceCaptureTiming.ReplyStartId);
    public bool IsTrailingSilenceInputInvalid => IsVoiceTimingInputInvalid(VoiceCaptureTiming.TrailingSilenceId);
    public bool IsMaximumCaptureInputInvalid => IsVoiceTimingInputInvalid(VoiceCaptureTiming.MaximumCaptureId);

    public AsyncCommand ApplyCommandStartCommand { get; private set; } = null!;
    public AsyncCommand ApplyReplyStartCommand { get; private set; } = null!;
    public AsyncCommand ApplyTrailingSilenceCommand { get; private set; } = null!;
    public AsyncCommand ApplyMaximumCaptureCommand { get; private set; } = null!;
    public AsyncCommand ResetVoiceTimingSettingsCommand { get; private set; } = null!;
    public AsyncCommand ResetCommandStartCommand { get; private set; } = null!;
    public AsyncCommand ResetReplyStartCommand { get; private set; } = null!;
    public AsyncCommand ResetTrailingSilenceCommand { get; private set; } = null!;
    public AsyncCommand ResetMaximumCaptureCommand { get; private set; } = null!;
    public AsyncCommand ApplySpeechInputCommand { get; private set; } = null!;
    public AsyncCommand ApplyQuietHoursCommand { get; private set; } = null!;
    public AsyncCommand TurnQuietHoursOffCommand { get; private set; } = null!;

    /// <summary>Applies a valid changed schedule field while quiet hours are on; an invalid entry stays marked and unapplied.</summary>
    public AsyncCommand ApplyQuietHoursIfOnCommand { get; private set; } = null!;
    public AsyncCommand ApplyDetailPresentationCommand { get; private set; } = null!;
    public AsyncCommand ResetDetailPresentationSettingCommand { get; private set; } = null!;
    public AsyncCommand ApplyMarkdownDisplayCommand { get; private set; } = null!;
    public AsyncCommand ResetMarkdownDisplaySettingCommand { get; private set; } = null!;
    public AsyncCommand ApplyConversationExecutionCommand { get; private set; } = null!;
    public AsyncCommand TurnCallVoiceActivationOnCommand { get; private set; } = null!;

    /// <summary>Changes the spoken-approval setting to the opposite of its saved value.</summary>
    public AsyncCommand ApplySpokenApprovalsCommand { get; private set; } = null!;

    /// <summary>Saves the model settings once the model, thinking level and conversation size are all chosen.</summary>
    public AsyncCommand ApplyProviderProfileCommand { get; private set; } = null!;

    public bool IsQuietHoursOn => quietHours?.Get().Saved is { IsOff: false };

    public IReadOnlyList<string> QuietHoursZones { get; } =
        [.. TimeZoneInfo.GetSystemTimeZones().Select(zone => zone.Id)];

    public IReadOnlyList<SettingChoice<DetailPresentationMode>> DetailPresentationChoices { get; } =
    [
        new(DetailPresentationMode.Offer, "Offer to open them"),
        new(DetailPresentationMode.LinkOnly, "Show a link only"),
        new(DetailPresentationMode.OpenAutomatically, "Open them automatically"),
    ];

    public SettingChoice<DetailPresentationMode>? SelectedDetailPresentationChoice
    {
        get => DetailPresentationChoices.FirstOrDefault(choice => choice.Value == (pendingDetailPresentation ?? detailPresentation?.Current));
        set => pendingDetailPresentation = value?.Value;
    }

    public IReadOnlyList<SettingChoice<MarkdownDisplayMode>> MarkdownDisplayChoices { get; } =
    [
        new(MarkdownDisplayMode.Rendered, "Formatted"),
        new(MarkdownDisplayMode.Source, "Markdown source"),
    ];

    public SettingChoice<MarkdownDisplayMode>? SelectedMarkdownDisplayChoice
    {
        get => MarkdownDisplayChoices.FirstOrDefault(choice => choice.Value == (pendingMarkdownDisplay ?? markdownDisplay?.Current));
        set => pendingMarkdownDisplay = value?.Value;
    }

    public bool IsCommunicationActivityOn =>
        communicationActivity?.Selection is { } selection && selection != Kora.Core.Communication.CommunicationActivitySelection.None;

    public bool AreSpokenApprovalsAllowedDuringCalls => communicationPolicy.Current.Settings.AllowSpokenApprovalsDuringCalls;

    private void InitializeSettingApply()
    {
        ApplyCommandStartCommand = CreateSettingCommand(() => ApplyVoiceTimingAsync(VoiceCaptureTiming.CommandStartId));
        ApplyReplyStartCommand = CreateSettingCommand(() => ApplyVoiceTimingAsync(VoiceCaptureTiming.ReplyStartId));
        ApplyTrailingSilenceCommand = CreateSettingCommand(() => ApplyVoiceTimingAsync(VoiceCaptureTiming.TrailingSilenceId));
        ApplyMaximumCaptureCommand = CreateSettingCommand(() => ApplyVoiceTimingAsync(VoiceCaptureTiming.MaximumCaptureId));
        ResetVoiceTimingSettingsCommand = CreateSettingCommand(ResetVoiceTimingSettingsAsync);
        ResetCommandStartCommand = CreateSettingCommand(() => ResetVoiceTimingAsync(VoiceCaptureTiming.CommandStartId));
        ResetReplyStartCommand = CreateSettingCommand(() => ResetVoiceTimingAsync(VoiceCaptureTiming.ReplyStartId));
        ResetTrailingSilenceCommand = CreateSettingCommand(() => ResetVoiceTimingAsync(VoiceCaptureTiming.TrailingSilenceId));
        ResetMaximumCaptureCommand = CreateSettingCommand(() => ResetVoiceTimingAsync(VoiceCaptureTiming.MaximumCaptureId));
        ApplySpeechInputCommand = CreateSettingCommand(ApplySpeechInputAsync);
        ApplySpeechInputProviderCommand = CreateSettingCommand(ApplySpeechInputProviderAsync);
        InitializeWakeWord();
        InitializeSettingResets();
        InitializeResponseChoices();
        ApplyWindowsSpeechRateCommand = CreateSettingCommand(() => SelectedWindowsSpeechRate == SavedWindowsSpeechRate
            ? Task.CompletedTask : SaveWindowsSpeechRateCommand.ExecuteAsync());
        ApplyQuietHoursCommand = CreateSettingCommand(ApplyQuietHoursAsync);
        TurnQuietHoursOffCommand = CreateSettingCommand(TurnQuietHoursOffAsync);
        ApplyQuietHoursIfOnCommand = CreateSettingCommand(() => IsQuietHoursOn && IsQuietHoursInputValid ? ApplyQuietHoursAsync() : Task.CompletedTask);
        ApplyDetailPresentationCommand = CreateSettingCommand(ApplyDetailPresentationAsync);
        ResetDetailPresentationSettingCommand = CreateSettingCommand(ResetDetailPresentationSettingAsync);
        ApplyMarkdownDisplayCommand = CreateSettingCommand(ApplyMarkdownDisplayAsync);
        ResetMarkdownDisplaySettingCommand = CreateSettingCommand(ResetMarkdownDisplaySettingAsync);
        ApplyConversationExecutionCommand = CreateSettingCommand(ApplyConversationExecutionAsync);
        TurnCallVoiceActivationOnCommand = CreateSettingCommand(TurnCallVoiceActivationOnAsync);
        ApplySpokenApprovalsCommand = CreateSettingCommand(ApplySpokenApprovalsAsync);
        ApplyProviderProfileCommand = CreateSettingCommand(() =>
            CanSaveProviderProfile ? SaveProviderProfileCommand.ExecuteAsync() : Task.CompletedTask);
        PropertyChanged += OnSettingDraftChanged;
    }

    private AsyncCommand CreateSettingCommand(Func<Task> execute) =>
        new(() => Hosting.HostRequestRunner.RunAsync(HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi, execute),
            exception => Hosting.HostRequestRunner.Run(HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi,
                () => HandleCommandException(exception)));

    private string VoiceTimingInput(string id) => voiceTimingInputs.TryGetValue(id, out var input)
        ? input
        : captureTiming?.Get().Timing is { } timing ? VoiceCaptureTiming.Format(SavedSeconds(timing, id)) : string.Empty;

    private void SetVoiceTimingInput(string id, string value)
    {
        if (string.Equals(VoiceTimingInput(id), value, StringComparison.Ordinal)) { return; }
        voiceTimingInputs[id] = value;
        NotifyVoiceTimingInputs();
    }

    private bool IsVoiceTimingInputInvalid(string id)
    {
        if (!voiceTimingInputs.TryGetValue(id, out var input)) { return false; }
        try { _ = VoiceCaptureTiming.Default.With(id, input); return false; }
        catch (ArgumentException) { return true; }
    }

    private async Task ApplyVoiceTimingAsync(string id)
    {
        if (!voiceTimingInputs.TryGetValue(id, out var seconds)) { return; }
        await ExecuteVoiceCaptureTimingAsync(new(AppearanceCommandOperation.Set, id, seconds), SecurityAuditInitiator.LocalUser, inlineEdit: true);
        if (timingReview is not null)
        {
            await ExecuteVoiceCaptureTimingAsync(new(AppearanceCommandOperation.Set, ReviewDecision: true), SecurityAuditInitiator.LocalUser);
            voiceTimingInputs.Remove(id);
            NotifyVoiceTimingInputs();
        }
    }

    private async Task ResetVoiceTimingSettingsAsync()
    {
        foreach (var id in VoiceCaptureTimingCommand.OptionIds)
        {
            await ExecuteVoiceCaptureTimingAsync(new(AppearanceCommandOperation.Reset, id), SecurityAuditInitiator.LocalUser, inlineEdit: true);
            if (timingReview is null) { return; }
            await ExecuteVoiceCaptureTimingAsync(new(AppearanceCommandOperation.Set, ReviewDecision: true), SecurityAuditInitiator.LocalUser);
        }
        voiceTimingInputs.Clear();
        NotifyVoiceTimingInputs();
    }

    private async Task ResetVoiceTimingAsync(string id)
    {
        await ExecuteVoiceCaptureTimingAsync(new(AppearanceCommandOperation.Reset, id), SecurityAuditInitiator.LocalUser, inlineEdit: true);
        if (timingReview is null) { return; }
        await ExecuteVoiceCaptureTimingAsync(new(AppearanceCommandOperation.Set, ReviewDecision: true), SecurityAuditInitiator.LocalUser);
        voiceTimingInputs.Remove(id);
        NotifyVoiceTimingInputs();
    }

    private void NotifyVoiceTimingInputs()
    {
        OnPropertyChanged(nameof(CommandStartSecondsInput));
        OnPropertyChanged(nameof(ReplyStartSecondsInput));
        OnPropertyChanged(nameof(TrailingSilenceSecondsInput));
        OnPropertyChanged(nameof(MaximumCaptureSecondsInput));
        OnPropertyChanged(nameof(IsCommandStartInputInvalid));
        OnPropertyChanged(nameof(IsReplyStartInputInvalid));
        OnPropertyChanged(nameof(IsTrailingSilenceInputInvalid));
        OnPropertyChanged(nameof(IsMaximumCaptureInputInvalid));
    }

    private static decimal SavedSeconds(VoiceCaptureTiming timing, string id) => id switch
    {
        VoiceCaptureTiming.CommandStartId => timing.CommandStartSeconds,
        VoiceCaptureTiming.ReplyStartId => timing.ReplyStartSeconds,
        VoiceCaptureTiming.TrailingSilenceId => timing.TrailingSilenceSeconds,
        _ => timing.MaximumCaptureSeconds,
    };

    private async Task ApplySpeechInputAsync()
    {
        await SaveSpeechInputAsync(inlineEdit: true);
        if (HasSpeechInputReview) { await ConfirmSpeechInputCommand.ExecuteAsync(); }
    }

    private async Task ApplyQuietHoursAsync()
    {
        QuietHoursSchedule schedule;
        try { schedule = QuietHoursSchedule.Weekly(QuietHoursDays, QuietHoursStart, QuietHoursEnd, QuietHoursZone); }
        catch (ArgumentException)
        {
            ShowFailure("Quiet hours not changed.", "The cause is unknown. No safe recovery is currently available from this message.");
            return;
        }
        await ExecuteQuietHoursCommandAsync(new(AppearanceCommandOperation.Set, schedule), SecurityAuditInitiator.LocalUser);
        await ConfirmQuietHoursReviewAsync();
    }

    private async Task TurnQuietHoursOffAsync()
    {
        await ExecuteQuietHoursCommandAsync(new(AppearanceCommandOperation.Reset), SecurityAuditInitiator.LocalUser);
        await ConfirmQuietHoursReviewAsync();
    }

    private async Task ConfirmQuietHoursReviewAsync()
    {
        if (quietHoursReview is null) { return; }
        await ExecuteQuietHoursCommandAsync(new(AppearanceCommandOperation.Set, ReviewDecision: true), SecurityAuditInitiator.LocalUser);
    }

    private async Task ApplyDetailPresentationAsync()
    {
        if (pendingDetailPresentation is not { } mode) { return; }
        pendingDetailPresentation = null;
        await NativeDetailPresentation(new(DetailPresentationOperation.Review, mode));
        await ConfirmDetailPresentationReviewAsync();
        OnPropertyChanged(nameof(SelectedDetailPresentationChoice));
    }

    private async Task ResetDetailPresentationSettingAsync()
    {
        await NativeDetailPresentation(new(DetailPresentationOperation.Reset));
        await ConfirmDetailPresentationReviewAsync();
    }

    private async Task ConfirmDetailPresentationReviewAsync()
    {
        if (detailPresentationReview is null) { return; }
        await NativeDetailPresentation(new(DetailPresentationOperation.Confirm));
    }

    private async Task ApplyMarkdownDisplayAsync()
    {
        if (pendingMarkdownDisplay is not { } mode) { return; }
        pendingMarkdownDisplay = null;
        await ExecuteMarkdownDisplay(new(MarkdownDisplayCommand.OperationType.Review, mode), SecurityAuditInitiator.LocalUser, null);
        await ConfirmMarkdownDisplayReviewAsync();
        OnPropertyChanged(nameof(SelectedMarkdownDisplayChoice));
    }

    private async Task ResetMarkdownDisplaySettingAsync()
    {
        await ExecuteMarkdownDisplay(new(MarkdownDisplayCommand.OperationType.Reset), SecurityAuditInitiator.LocalUser, null);
        await ConfirmMarkdownDisplayReviewAsync();
    }

    private async Task ConfirmMarkdownDisplayReviewAsync()
    {
        if (markdownDisplayReview is null) { return; }
        await ExecuteMarkdownDisplay(new(MarkdownDisplayCommand.OperationType.Confirm), SecurityAuditInitiator.LocalUser, null);
    }

    private async Task ApplyConversationExecutionAsync()
    {
        await ExecuteConversationExecutionCommandAsync(
            new(ConversationExecutionOperation.Review, SelectedConversationExecutionLimit), SecurityAuditInitiator.LocalUser, inlineEdit: true);
        if (conversationExecution?.Review is not null)
        {
            await ExecuteConversationExecutionCommandAsync(new(ConversationExecutionOperation.Confirm), SecurityAuditInitiator.LocalUser, inlineEdit: true);
        }
    }

    private async Task TurnCallVoiceActivationOnAsync()
    {
        await ReviewCallVoiceActivationCommand.ExecuteAsync();
        await ConfirmCallVoiceActivationCommand.ExecuteAsync();
    }

    // An ApproveAll session confirms the change during the review, leaving nothing to confirm.
    private async Task ApplySpokenApprovalsAsync()
    {
        await ReviewSpokenApprovalsCommand.ExecuteAsync();
        if (spokenApprovalReview is not null) { await ConfirmSpokenApprovalsCommand.ExecuteAsync(); }
        OnPropertyChanged(nameof(AreSpokenApprovalsAllowedDuringCalls));
    }

    // A changed storage limit shows its effect under the field straight away, using the existing read-only previews.
    private void OnSettingDraftChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (SliderInputName(args.PropertyName) is { } input)
        {
            OnPropertyChanged(input);
            return;
        }
        switch (args.PropertyName)
        {
            case nameof(SelectedSessionArchiveDays) or nameof(SelectedSessionDeleteDays):
                if (SelectedSessionArchiveDays == SavedSessionArchiveDays && SelectedSessionDeleteDays == SavedSessionDeleteDays) { return; }
                ProposedSessionArchiveDays = SelectedSessionArchiveDays;
                ProposedSessionDeleteDays = SelectedSessionDeleteDays;
                if (CanPreviewSessionRetention) { PreviewSessionRetentionCommand.Execute(null); }
                break;
            case nameof(SelectedDiagnosticRetentionDays):
                if (SelectedDiagnosticRetentionDays == SavedDiagnosticRetentionDays) { return; }
                ProposedDiagnosticImpactDays = SelectedDiagnosticRetentionDays;
                if (CanPreviewDiagnosticImpact) { PreviewDiagnosticImpactCommand.Execute(null); }
                break;
            case nameof(SelectedAuditRetentionDays):
                if (SelectedAuditRetentionDays == SavedAuditRetentionDays) { return; }
                ProposedAuditImpactDays = SelectedAuditRetentionDays;
                if (CanPreviewAuditImpact) { PreviewAuditImpactCommand.Execute(null); }
                break;
        }
    }

    private static string? SliderInputName(string? property) => property switch
    {
        nameof(ReaderTextScalePercent) => nameof(ReaderTextScalePercentInput),
        nameof(ResponseTimeoutSeconds) => nameof(ResponseTimeoutSecondsInput),
        nameof(PresenceTimeoutSeconds) => nameof(PresenceTimeoutSecondsInput),
        _ => null,
    };
}
