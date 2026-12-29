using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Communication;
using Kora.Core.Configuration;
using Kora.Core.Presentation;
using Kora.Core.Providers;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Capture_timing_fields_apply_each_value_without_a_separate_confirmation()
    {
        var f = new Fixture(enableSpeechInput: true, enableCaptureTiming: true);
        await using var configuration = f.InputConfiguration!;
        await using var admission = f.OutputAdmission;
        using var model = f.ViewModel;
        await model.InitializeAsync();
        model.CommandStartSecondsInput.Should().Be("5");
        model.ReplyStartSecondsInput.Should().Be("15");
        model.TrailingSilenceSecondsInput.Should().Be("1");
        model.MaximumCaptureSecondsInput.Should().Be("60");
        model.IsMaximumCaptureInputInvalid.Should().BeFalse();
        model.CommandStartSecondsInput = "5";
        await model.ApplyCommandStartCommand.ExecuteAsync();
        f.CaptureTimingPreferences.Writes.Should().Be(0, "an unchanged value is not saved again");

        model.CommandStartSecondsInput = "6";
        model.ReplyStartSecondsInput = "20";
        model.TrailingSilenceSecondsInput = "2";
        model.MaximumCaptureSecondsInput = "40";
        model.IsCommandStartInputInvalid.Should().BeFalse();
        model.IsReplyStartInputInvalid.Should().BeFalse();
        model.IsTrailingSilenceInputInvalid.Should().BeFalse();
        model.IsMaximumCaptureInputInvalid.Should().BeFalse();
        var original = (model.ResponseTitle, model.ResponseBody);
        await model.ApplyCommandStartCommand.ExecuteAsync();
        await model.ApplyReplyStartCommand.ExecuteAsync();
        await model.ApplyTrailingSilenceCommand.ExecuteAsync();
        await model.ApplyMaximumCaptureCommand.ExecuteAsync();

        f.CaptureTimingPreferences.Value.Should().Be(new VoiceCaptureTiming(6, 20, 2, 40));
        (model.ResponseTitle, model.ResponseBody).Should().Be(original);
        model.HasVoiceTimingReview.Should().BeFalse();
        model.MaximumCaptureSecondsInput.Should().Be("40");
        model.MaximumCaptureSecondsInput = "soon";
        model.IsMaximumCaptureInputInvalid.Should().BeTrue();
        await model.ApplyMaximumCaptureCommand.ExecuteAsync();
        f.CaptureTimingPreferences.Value.Should().Be(new VoiceCaptureTiming(6, 20, 2, 40));
        model.MaximumCaptureSecondsInput.Should().Be("soon", "an invalid entry stays for correction and is never saved");
        await model.ResetVoiceTimingSettingsCommand.ExecuteAsync();
        f.CaptureTimingPreferences.Value.Should().Be(VoiceCaptureTiming.Default);
        model.MaximumCaptureSecondsInput.Should().Be("60");
        model.IsMaximumCaptureInputInvalid.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task IndividualTimingRowResetPreservesCompanionsAndTheirDrafts()
    {
        var f = new Fixture(enableSpeechInput: true, enableCaptureTiming: true);
        await using var configuration = f.InputConfiguration!;
        await using var admission = f.OutputAdmission;
        using var model = f.ViewModel;
        await model.InitializeAsync();
        model.CommandStartSecondsInput = "6";
        model.ReplyStartSecondsInput = "20";
        model.TrailingSilenceSecondsInput = "2";
        model.MaximumCaptureSecondsInput = "40";
        await model.ApplyCommandStartCommand.ExecuteAsync();
        await model.ApplyReplyStartCommand.ExecuteAsync();
        await model.ApplyTrailingSilenceCommand.ExecuteAsync();
        await model.ApplyMaximumCaptureCommand.ExecuteAsync();
        model.ReplyStartSecondsInput = "25";
        await model.ResetCommandStartCommand.ExecuteAsync();
        f.CaptureTimingPreferences.Value.Should().Be(new VoiceCaptureTiming(5, 20, 2, 40));
        model.ReplyStartSecondsInput.Should().Be("25");
        await model.ResetReplyStartCommand.ExecuteAsync();
        f.CaptureTimingPreferences.Value.Should().Be(new VoiceCaptureTiming(5, 15, 2, 40));
        await model.ResetTrailingSilenceCommand.ExecuteAsync();
        f.CaptureTimingPreferences.Value.Should().Be(new VoiceCaptureTiming(5, 15, 1, 40));
        model.BindSpeechInputNativeLifetime(static () => false);
        var writes = f.CaptureTimingPreferences.Writes;
        await model.ResetMaximumCaptureCommand.ExecuteAsync();
        f.CaptureTimingPreferences.Writes.Should().Be(writes);
        f.CaptureTimingPreferences.Value.Should().Be(new VoiceCaptureTiming(5, 15, 1, 40));
        model.BindSpeechInputNativeLifetime(static () => true);
        await model.ResetMaximumCaptureCommand.ExecuteAsync();
        f.CaptureTimingPreferences.Value.Should().Be(VoiceCaptureTiming.Default);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Settings_without_their_services_show_no_value_and_apply_nothing()
    {
        var f = new Fixture();
        using var model = f.ViewModel;
        model.CommandStartSecondsInput.Should().BeEmpty();
        await model.ResetVoiceTimingSettingsCommand.ExecuteAsync();
        model.HasVoiceTimingReview.Should().BeFalse();
        model.IsQuietHoursOn.Should().BeFalse();
        model.SelectedDetailPresentationChoice.Should().BeNull();
        model.SelectedMarkdownDisplayChoice.Should().BeNull();
        model.IsCommunicationActivityOn.Should().BeFalse();
        await model.ApplyConversationExecutionCommand.ExecuteAsync();
        model.CanConfirmConversationExecution.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Speech_input_dropdowns_apply_through_the_existing_review_and_confirmation()
    {
        var f = new Fixture(enableSpeechInput: true);
        await using var configuration = f.InputConfiguration!;
        await using var admission = f.OutputAdmission;
        await f.ViewModel.InitializeAsync();
        f.ViewModel.SelectedSpeechInputResource = SpeechInputResource.WindowsManaged;
        f.ViewModel.SelectedSpeechInputResidency = SpeechInputResidency.CaptureLifetime;
        var original = (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody);

        await f.ViewModel.ApplySpeechInputCommand.ExecuteAsync();

        f.InputPreferences.Value.Should().Be(SpeechInputSelection.Default);
        (f.ViewModel.ResponseTitle, f.ViewModel.ResponseBody).Should().Be(original);
        f.ViewModel.HasSpeechInputReview.Should().BeFalse();
        f.ViewModel.BindSpeechInputNativeLifetime(static () => false);
        f.ViewModel.SelectedSpeechInputResource = SpeechInputResource.Cpu;
        await f.ViewModel.ApplySpeechInputCommand.ExecuteAsync();
        f.ViewModel.HasSpeechInputReview.Should().BeFalse();
        f.InputPreferences.Value.Should().Be(SpeechInputSelection.Default, "a refused change is never saved");
        f.ViewModel.BindSpeechInputNativeLifetime(static () => true);
        f.ViewModel.SelectedSpeechInputProfile = null;
        var unchosen = () => f.ViewModel.ApplySpeechInputCommand.ExecuteAsync();
        await unchosen.Should().ThrowAsync<InvalidOperationException>().WithMessage("Choose one exact known speech-input profile.");
        f.ViewModel.HasSpeechInputReview.Should().BeFalse();
        f.InputPreferences.Value.Should().Be(SpeechInputSelection.Default, "no profile is chosen to save");
        f.Voice.StartCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task Quiet_hours_checkbox_and_fields_apply_the_schedule_without_a_separate_confirmation()
    {
        await using var quiet = new QuietHoursConfigurationServiceTests.Fixture();
        var f = new Fixture(quietHoursConfiguration: quiet.Service);
        using var model = f.ViewModel;
        model.BindQuietHoursNativeLifetime(static () => true);
        model.QuietHoursZones.Should().NotBeEmpty();
        model.QuietHoursZone.Should().Be(TimeZoneInfo.Local.Id);
        model.IsQuietHoursOn.Should().BeFalse();
        model.CanEditQuietHoursSchedule.Should().BeFalse("the schedule fields are disabled while quiet hours are off");
        model.QuietHoursStatus.Should().Be("Off. Select Quiet hours on to change the days and times.");
        model.QuietHoursZone = "UTC";
        await model.ApplyQuietHoursIfOnCommand.ExecuteAsync();
        quiet.Preferences.Writes.Should().Be(0, "fields changed while quiet hours are off wait until they are turned on");

        await model.ApplyQuietHoursCommand.ExecuteAsync();
        quiet.Preferences.Value.Should().Be(quiet.Schedule);
        model.IsQuietHoursOn.Should().BeTrue();
        model.CanEditQuietHoursSchedule.Should().BeTrue();
        model.QuietHoursStart = "08:00";
        await model.ApplyQuietHoursIfOnCommand.ExecuteAsync();
        quiet.Preferences.Value!.Start.Should().Be(new TimeOnly(8, 0));
        var writes = quiet.Preferences.Writes;
        var title = model.ResponseTitle;
        model.QuietHoursDays = "Funday";
        model.IsQuietHoursDaysValid.Should().BeFalse();
        model.QuietHoursInputMessage.Should().StartWith("Days:");
        await model.ApplyQuietHoursIfOnCommand.ExecuteAsync();
        model.ResponseTitle.Should().Be(title, "an invalid entry stays marked in the field instead of reporting a failure");
        quiet.Preferences.Writes.Should().Be(writes, "an invalid entry is never applied");
        await model.ApplyQuietHoursCommand.ExecuteAsync();
        model.ResponseTitle.Should().Be("Quiet hours not changed.", "turning quiet hours on with an invalid entry reports why");
        quiet.Preferences.Writes.Should().Be(writes);
        model.QuietHoursDays = "Mon,Tue,Wed,Thu,Fri";
        model.QuietHoursEnd = "8:00";
        model.IsQuietHoursEndValid.Should().BeFalse("an end time must use the 24-hour HH:mm format");
        model.QuietHoursInputMessage.Should().StartWith("Times: enter");
        model.QuietHoursEnd = "08:00";
        model.IsQuietHoursEndValid.Should().BeFalse("the end must differ from the start");
        model.QuietHoursInputMessage.Should().Be("Times: the start and end must be different.");
        await model.ApplyQuietHoursIfOnCommand.ExecuteAsync();
        quiet.Preferences.Writes.Should().Be(writes);
        model.QuietHoursEnd = "17:00";
        model.IsQuietHoursInputValid.Should().BeTrue();
        model.QuietHoursInputMessage.Should().BeNull();
        model.BindQuietHoursNativeLifetime(static () => false);
        model.CanEditQuietHoursSchedule.Should().BeFalse("the schedule can't be edited without the owning Settings window");
        await model.ApplyQuietHoursCommand.ExecuteAsync();
        quiet.Preferences.Writes.Should().Be(writes, "a change refused by the host is not confirmed");
        model.BindQuietHoursNativeLifetime(static () => true);

        await model.TurnQuietHoursOffCommand.ExecuteAsync();
        quiet.Preferences.Value.Should().BeNull();
        model.IsQuietHoursOn.Should().BeFalse();
    }

    [Fact]
    public async Task Detail_and_Markdown_dropdowns_apply_the_chosen_mode_through_review_and_confirmation()
    {
        await using var detail = new DetailPresentationConfigurationServiceTests.Fixture();
        await using var markdown = new MarkdownDisplayConfigurationServiceTests.Fixture();
        var f = new Fixture(detailPresentationConfiguration: detail.Service, markdownDisplayConfiguration: markdown.Service);
        using var main = f.ViewModel;
        await main.InitializeAsync();
        main.BindDetailPresentationNativeLifetime(static () => true);
        main.BindMarkdownDisplayNativeLifetime(static () => true);
        main.SelectedDetailPresentationChoice!.Value.Should().Be(DetailPresentationMode.Offer);
        main.SelectedDetailPresentationChoice.ToString().Should().Be("Offer to open them");
        main.SelectedMarkdownDisplayChoice!.Value.Should().Be(MarkdownDisplayMode.Rendered);
        await main.ApplyDetailPresentationCommand.ExecuteAsync();
        await main.ApplyMarkdownDisplayCommand.ExecuteAsync();
        detail.Preferences.Writes.Should().Be(0, "nothing was chosen");
        markdown.Preferences.Writes.Should().Be(0);

        main.SelectedDetailPresentationChoice = main.DetailPresentationChoices[2];
        main.SelectedMarkdownDisplayChoice = main.MarkdownDisplayChoices[1];
        main.SelectedDetailPresentationChoice = null;
        main.SelectedDetailPresentationChoice!.Value.Should().Be(DetailPresentationMode.Offer, "clearing the choice shows the saved mode");
        main.SelectedMarkdownDisplayChoice = null;
        main.SelectedMarkdownDisplayChoice = main.MarkdownDisplayChoices[1];
        main.SelectedDetailPresentationChoice = main.DetailPresentationChoices[1];
        await main.ApplyDetailPresentationCommand.ExecuteAsync();
        await main.ApplyMarkdownDisplayCommand.ExecuteAsync();
        main.SelectedDetailPresentationChoice!.Value.Should().Be(DetailPresentationMode.LinkOnly);
        main.SelectedMarkdownDisplayChoice!.Value.Should().Be(MarkdownDisplayMode.Source);
        main.DetailPresentationStatus.Should().Contain("LinkOnly (saved)");
        main.MarkdownDisplayStatus.Should().Contain("Source (saved)");
        main.DetailPresentationNote.Should().BeNull("the dropdown shows a usable setting's value");
        main.MarkdownDisplayNote.Should().BeNull();

        await main.ResetDetailPresentationSettingCommand.ExecuteAsync();
        await main.ResetMarkdownDisplaySettingCommand.ExecuteAsync();
        main.SelectedDetailPresentationChoice!.Value.Should().Be(DetailPresentationMode.Offer);
        main.SelectedMarkdownDisplayChoice!.Value.Should().Be(MarkdownDisplayMode.Rendered);

        var detailWrites = detail.Preferences.Writes;
        var markdownWrites = markdown.Preferences.Writes;
        main.BindDetailPresentationNativeLifetime(static () => false);
        main.BindMarkdownDisplayNativeLifetime(static () => false);
        main.SelectedDetailPresentationChoice = main.DetailPresentationChoices[2];
        main.SelectedMarkdownDisplayChoice = main.MarkdownDisplayChoices[1];
        await main.ApplyDetailPresentationCommand.ExecuteAsync();
        await main.ApplyMarkdownDisplayCommand.ExecuteAsync();
        await main.ResetDetailPresentationSettingCommand.ExecuteAsync();
        await main.ResetMarkdownDisplaySettingCommand.ExecuteAsync();
        detail.Preferences.Writes.Should().Be(detailWrites, "a change refused by the host is not confirmed");
        markdown.Preferences.Writes.Should().Be(markdownWrites);
        main.SelectedDetailPresentationChoice!.Value.Should().Be(DetailPresentationMode.Offer);
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Unavailable_detail_and_Markdown_preferences_select_no_choice()
    {
        await using var detail = new DetailPresentationConfigurationServiceTests.Fixture();
        await using var markdown = new MarkdownDisplayConfigurationServiceTests.Fixture();
        detail.Preferences.LoadFailure = new InvalidDataException("Synthetic corrupt detail preference");
        markdown.Preferences.LoadFailure = new InvalidDataException();
        var f = new Fixture(detailPresentationConfiguration: detail.Service, markdownDisplayConfiguration: markdown.Service);
        using var main = f.ViewModel;
        await main.InitializeAsync();
        main.SelectedDetailPresentationChoice.Should().BeNull();
        main.SelectedMarkdownDisplayChoice.Should().BeNull();
    }

    [Fact]
    public async Task Conversation_maximum_dropdown_applies_through_review_and_confirmation()
    {
        var f = new Fixture(enableConversationExecution: true);
        await f.ViewModel.RefreshConversationExecutionCommand.ExecuteAsync();
        f.ViewModel.ShowConversationExecutionStatus.Should().BeFalse();
        f.ViewModel.SelectedConversationExecutionLimit = f.ViewModel.ConversationExecutionLimits[0];
        f.ViewModel.ShowConversationExecutionStatus.Should().BeTrue();
        var original = f.ViewModel.ResponseBody;

        await f.ViewModel.ApplyConversationExecutionCommand.ExecuteAsync();

        f.ConversationExecutionPreferences.Writes.Should().Be(1);
        f.ViewModel.ResponseBody.Should().Be(original, "neither automatic review nor save should replace the previous response");
        f.ViewModel.CanConfirmConversationExecution.Should().BeFalse();
        f.ViewModel.ConversationExecutionStatus.Should().NotContain("2 -> 1");
        f.ViewModel.ShowConversationExecutionStatus.Should().BeFalse();
    }

    [Fact]
    public async Task Conversation_maximum_dropdown_keeps_a_call_change_failure_until_a_later_edit_saves()
    {
        var f = new Fixture(enableConversationExecution: true);
        await f.ViewModel.RefreshConversationExecutionCommand.ExecuteAsync();
        f.ViewModel.SelectedConversationExecutionLimit = f.ViewModel.ConversationExecutionLimits[0];
        f.Audit.BeforeWrite = entry =>
        {
            if (entry.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Requested) { f.CallState.SetState(CallState.Unknown); }
        };

        await f.ViewModel.ApplyConversationExecutionCommand.ExecuteAsync();

        f.ConversationExecutionPreferences.Writes.Should().Be(0);
        f.ViewModel.ResponseBody.Should().Be("The cause is unknown. No safe recovery is currently available from this message.");
        f.Audit.BeforeWrite = null;
        f.CallState.SetState(CallState.Clear);
        await f.ViewModel.ApplyConversationExecutionCommand.ExecuteAsync();
        f.ConversationExecutionPreferences.Writes.Should().Be(1);
        f.ViewModel.ResponseBody.Should().BeEmpty("the saved edit is visible in its control and retires its own notice");
        f.Voice.StartCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task Conversation_maximum_dropdown_reports_a_denial_when_call_policy_closes_during_its_save()
    {
        var f = new Fixture(enableConversationExecution: true);
        await f.ViewModel.RefreshConversationExecutionCommand.ExecuteAsync();
        f.ViewModel.SelectedConversationExecutionLimit = f.ViewModel.ConversationExecutionLimits[0];
        f.Audit.BeforeWrite = entry =>
        {
            if (entry.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Requested)
            { ((Kora.Application.Communication.CallCommunicationPolicy)f.ViewModel.AuthorizationPolicyGate).Dispose(); }
        };

        await f.ViewModel.ApplyConversationExecutionCommand.ExecuteAsync();

        f.ConversationExecutionPreferences.Writes.Should().Be(0);
        f.ViewModel.ResponseBody.Should().StartWith("Conversation execution preference denied by current call/channel policy. Nothing was saved.");
        f.Audit.Events.Last().Should().Match<Kora.Core.Auditing.SecurityAuditEvent>(entry =>
            entry.ActionId == "configuration.conversation-execution-maximum"
            && entry.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Denied);
        f.Voice.StartCalls.Should().Be(0);
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task Call_voice_activation_checkbox_turns_on_through_its_review_and_confirmation()
    {
        var f = await CallActivationFixture();

        await f.ViewModel.TurnCallVoiceActivationOnCommand.ExecuteAsync();

        f.CallPreferences.SavedSettings.Should().Be(new CallAwareSettings(true, true));
        f.ViewModel.CallVoiceActivationReviewStatus.Should().StartWith("Saved");
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
        f.Voice.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task Spoken_approvals_checkbox_applies_each_change_through_its_review()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.CallState.SetState(CallState.Active);
        await f.ViewModel.CallClosureTask;
        f.ViewModel.AreSpokenApprovalsAllowedDuringCalls.Should().BeFalse();

        await f.ViewModel.ApplySpokenApprovalsCommand.ExecuteAsync();
        f.CallPreferences.SavedSettings!.AllowSpokenApprovalsDuringCalls.Should().BeTrue();
        f.ViewModel.AreSpokenApprovalsAllowedDuringCalls.Should().BeTrue();
        await f.ViewModel.ApplySpokenApprovalsCommand.ExecuteAsync();
        f.CallPreferences.SavedSettings.AllowSpokenApprovalsDuringCalls.Should().BeFalse();
        f.ViewModel.AreSpokenApprovalsAllowedDuringCalls.Should().BeFalse();
    }

    [Fact]
    public async Task Spoken_approvals_checkbox_in_an_approve_all_session_is_confirmed_by_its_review()
    {
        var f = await Fixture.CreateInitializedAsync();
        var store = BindPermissionCommands(f);
        var id = store.Session.Authority.SessionId.Value.ToString("D");
        await f.RunAsync("session permission review " + id + " approve-all");
        await f.RunAsync("session permission confirm " + id);
        f.ViewModel.SessionControlWorkspace!.BindPermissionControlTarget(() => store.Session);

        await f.ViewModel.ApplySpokenApprovalsCommand.ExecuteAsync();

        f.CallPreferences.SavedSettings!.AllowSpokenApprovalsDuringCalls.Should().BeTrue();
        store.AutomaticAudits.Should().ContainSingle();
    }

    [Fact]
    public async Task Call_detection_checkbox_reflects_the_selected_observation_source()
    {
        await using var activity = new CommunicationActivityFixture();
        var f = new Fixture(communicationActivity: activity.Observations, communicationActivityConfiguration: activity.Configuration);
        await f.ViewModel.InitializeAsync();
        await activity.Observations.JoinAsync();
        f.ViewModel.IsCommunicationActivityOn.Should().BeFalse();

        await f.ViewModel.EnableCommunicationActivityCommand.ExecuteAsync();

        f.ViewModel.IsCommunicationActivityOn.Should().BeTrue();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task Changing_a_storage_limit_previews_its_effect_without_saving()
    {
        var f = new Fixture(enableAuditRetention: true, enableAuditImpact: true, enableDiagnosticRetention: true,
            enableDiagnosticImpact: true, enableSessionRetention: true, enableSessionRetentionPlanner: true);
        await using var audit = f.AuditAdmission;
        await f.ViewModel.InitializeAsync();
        f.ViewModel.BindAuditRetentionNativeLifetime(static () => true);
        f.ViewModel.BindDiagnosticRetentionNativeLifetime(static () => true);
        f.ViewModel.BindSessionRetentionNativeLifetime(static () => true);
        await f.ViewModel.RefreshSessionRetentionCommand.ExecuteAsync();

        f.ViewModel.SelectedAuditRetentionDays = 30;
        f.ViewModel.ProposedAuditImpactDays.Should().Be(30);
        f.ViewModel.AuditImpactPreviewStatus.Should().Contain("1 newly due");
        f.AuditPreferences.Value.Should().BeNull("previewing never saves");
        f.ViewModel.SelectedAuditRetentionDays = 120;
        f.ViewModel.ProposedAuditImpactDays.Should().Be(120);
        f.ViewModel.CanPreviewAuditImpact.Should().BeFalse("only a shorter limit has an effect to preview");
        f.ViewModel.SelectedAuditRetentionDays = 90;
        f.ViewModel.ProposedAuditImpactDays.Should().Be(120, "returning to the saved limit needs no preview");

        f.ViewModel.SelectedDiagnosticRetentionDays = 60;
        f.ViewModel.ProposedDiagnosticImpactDays.Should().Be(60);
        f.ViewModel.CanPreviewDiagnosticImpact.Should().BeFalse();

        f.ViewModel.SelectedSessionArchiveDays = 2;
        f.ViewModel.SelectedSessionDeleteDays = 3;
        f.ViewModel.ProposedSessionArchiveDays.Should().Be(2);
        f.ViewModel.ProposedSessionDeleteDays.Should().Be(3);
        f.ViewModel.SelectedSessionDeleteDays = 2;
        f.ViewModel.CanPreviewSessionRetention.Should().BeFalse("deletion must come after archiving");
        f.ViewModel.SelectedSessionDeleteDays = 30;
        f.ViewModel.SelectedSessionArchiveDays = 1;
        f.ViewModel.ProposedSessionArchiveDays.Should().Be(2, "returning to the saved limits needs no preview");
        f.SessionRetentionPreferences.Value.Should().BeNull("previewing never saves");
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task Model_settings_apply_once_every_choice_is_made()
    {
        var f = new Fixture(enableProviderProfiles: true);
        await using var admission = f.OutputAdmission;
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.RefreshProviderProfileCommand.ExecuteAsync();
        var model = f.ViewModel.ProviderProfileModels.Single();
        f.ViewModel.SelectedProviderProfileModel = model;

        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value?.For(ProviderService.Local).Should().BeNull("the thinking level and conversation size are not chosen yet");

        f.ViewModel.SelectedProviderReasoning = model.Reasoning[0];
        f.ViewModel.SelectedProviderContext = model.Context[0];
        await f.ViewModel.ApplyProviderProfileCommand.ExecuteAsync();
        f.ProfilePreferences.Value!.For(ProviderService.Local)!.Model.Should().Be(model.Id);
    }
}
