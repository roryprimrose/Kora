using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("absent")]
    [InlineData("locked")]
    [InlineData("busy")]
    [InlineData("question")]
    [InlineData("prefix")]
    public async Task DeadlineControlsPreserveUnavailablePrivacyReentrancyQuestionAndPrefixBoundaries(string fault)
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: fault is "absent" ? null : settings.Service);
        using var model = f.ViewModel;
        if (fault is "prefix") { f.NamePreferences.Name = "Supported Commands"; }
        await model.InitializeAsync();
        await using var details = new PendingDetailsQuestion(f);
        model.BindOrdinaryDeadlineNativeLifetime(static () => true);
        if (fault is "locked") { f.Session.IsUnlocked = false; }
        if (fault is "busy")
        {
            settings.Control.AfterOperation = () => model.CanChangeOrdinaryDeadlineNative.Should().BeFalse();
        }
        if (fault is "question") { await details.PresentAsync(); }
        if (fault is "prefix")
        {
            await f.RunAsync("Kora, get settings.sessions.execution.active-deadline-minutes");
            model.Transcript.Should().Be("The assistant's name cannot be used for commands right now; no task deadline changed. Type the command without the name, or review the assistant name.");
            await f.RunAsync("get settings.sessions.execution.active-deadline-minutes");
            model.SavedOrdinaryDeadlineMinutes.Should().Be(5);
        }
        else
        {
            await model.RefreshOrdinaryDeadlineCommand.ExecuteAsync();
            if (fault is not "busy") { model.Transcript.Should().Contain("unlocked host"); }
        }
        if (fault is "question") { model.HasDetailsQuestion.Should().BeTrue(); }
    }

    [Theory]
    [InlineData("native")]
    [InlineData("typed")]
    [InlineData("activated")]
    public async Task DeadlineAndConcurrencyKeepIndependentPreferencesAndSeparateConfirmation(string route)
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: settings.Service, enableConversationExecution: true);
        using var model = f.ViewModel;
        model.BindOrdinaryDeadlineNativeLifetime(static () => true);

        if (route is "typed") { await f.RunAsync("review settings.responses.execution.execution-maximum to 1"); }
        else if (route is "activated")
        { await f.RaiseActivatedTranscriptAsync("Kora, review settings.responses.execution.execution-maximum to 1", 1); }
        else
        {
            model.SelectedConversationExecutionLimit = model.ConversationExecutionLimits[0];
            await model.ReviewConversationExecutionCommand.ExecuteAsync();
        }
        model.CanConfirmConversationExecution.Should().BeTrue();
        f.ConversationExecutionPreferences.Writes.Should().Be(0);
        settings.Preferences.Load().Should().BeNull();

        if (route is "typed") { await f.RunAsync("set settings.sessions.execution.active-deadline-minutes to 1"); }
        else if (route is "activated")
        { await f.RaiseActivatedTranscriptAsync("Kora, set settings.sessions.execution.active-deadline-minutes to 1", 1); }
        else
        {
            await model.RefreshOrdinaryDeadlineCommand.ExecuteAsync();
            model.SelectedOrdinaryDeadlineMinutes = 1;
            await model.SaveOrdinaryDeadlineCommand.ExecuteAsync();
        }
        settings.Service.Capture().Minutes.Should().Be(1);
        f.ConversationExecutionPreferences.Writes.Should().Be(0);
        model.CanConfirmConversationExecution.Should().BeTrue("saving a deadline does not confirm another setting");

        if (route is "typed") { await f.RunAsync("confirm settings.responses.execution.execution-maximum"); }
        else if (route is "activated")
        { await f.RaiseActivatedTranscriptAsync("Kora, confirm settings.responses.execution.execution-maximum", 1); }
        else { await model.ConfirmConversationExecutionCommand.ExecuteAsync(); }
        f.ConversationExecutionPreferences.Value.Should().Be(new ConversationExecutionLimit(1));
        f.ConversationExecutionPreferences.Writes.Should().Be(1);
        settings.Service.Capture().Minutes.Should().Be(1);

        await f.RunAsync("reset settings.sessions.execution.active-deadline-minutes");
        settings.Preferences.Load().Should().BeNull();
        f.ConversationExecutionPreferences.Value.Should().Be(new ConversationExecutionLimit(1));
        f.ConversationExecutionPreferences.Writes.Should().Be(1);
        model.CanConfirmConversationExecution.Should().BeFalse();

        f.Voice.StartCalls.Should().Be(route is "activated" ? 3 : 0,
            "only the three explicit activated transcripts may start fake recognition");
        f.Audit.Events.Should().Contain(entry => entry.ActionId == "configuration.conversation-execution-maximum"
            && entry.Outcome == SecurityAuditOutcome.Succeeded);
        settings.Audit.Events.Should().Contain(entry => entry.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task DeadlineAndLogonStartupControlsKeepIndependentPreferences()
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        await using var startup = new LogonStartupConfigurationServiceTests.Fixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: settings.Service, logonStartupConfiguration: startup.Service);
        using var model = f.ViewModel;
        f.VoiceConsent.Consent = false;
        await model.InitializeAsync();
        model.BindOrdinaryDeadlineNativeLifetime(static () => true);
        model.BindLogonStartupNativeLifetime(static () => true);
        await model.RefreshOrdinaryDeadlineCommand.ExecuteAsync();
        model.SelectedOrdinaryDeadlineMinutes = 1;
        await model.SaveOrdinaryDeadlineCommand.ExecuteAsync();
        settings.Service.Capture().Minutes.Should().Be(1);
        startup.Preferences.Writes.Should().Be(0);
        startup.Registration.Writes.Should().Be(0);

        await model.LogonStartupUpdate;
        model.IsLogonStartupEnabled = true;
        await model.LogonStartupUpdate;
        startup.Preferences.Value.Should().BeTrue();
        startup.Registration.Writes.Should().Be(1);
        settings.Service.Capture().Minutes.Should().Be(1);

        await f.RunAsync("reset settings.sessions.execution.active-deadline-minutes");
        settings.Preferences.Load().Should().BeNull();
        startup.Preferences.Value.Should().BeTrue();
        startup.Registration.Writes.Should().Be(1);

        f.Voice.StartedMicrophone.Should().BeNull();
        model.HasVoiceConsent.Should().BeFalse();
    }

    [Fact]
    public async Task NativeDeadlineRefreshSaveReadbackResetCompletesOperationWithoutModelOrQueueSetting()
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: settings.Service);
        using var model = f.ViewModel;
        await model.InitializeAsync();
        model.CanChangeOrdinaryDeadlineNative.Should().BeFalse();
        await model.RefreshOrdinaryDeadlineCommand.ExecuteAsync();
        model.Transcript.Should().Contain("unlocked host");
        model.BindOrdinaryDeadlineNativeLifetime(() => true);
        model.CanChangeOrdinaryDeadlineNative.Should().BeTrue();
        await model.RefreshOrdinaryDeadlineCommand.ExecuteAsync();
        model.SavedOrdinaryDeadlineMinutes.Should().Be(5);
        model.IsOrdinaryDeadlineDraftChanged.Should().BeFalse();
        model.SelectedOrdinaryDeadlineMinutes = 1;
        model.IsOrdinaryDeadlineDraftChanged.Should().BeTrue();
        model.SelectedOrdinaryDeadlineMinutes = 1;
        await model.SaveOrdinaryDeadlineCommand.ExecuteAsync();
        settings.Service.Capture().Should().Be(new OrdinaryTurnDeadline(1));
        model.SavedOrdinaryDeadlineMinutes.Should().Be(1);
        model.IsOrdinaryDeadlineDraftChanged.Should().BeFalse();
        model.OrdinaryDeadlineStatus.Should().Contain("Running turns are unchanged").And.NotContain("(saved)");
        model.Transcript.Should().Contain("(saved)").And.Contain("Running turns are unchanged");
        await model.ResetOrdinaryDeadlineCommand.ExecuteAsync();
        settings.Preferences.Load().Should().BeNull();
        model.SavedOrdinaryDeadlineMinutes.Should().Be(5);

        model.BindOrdinaryDeadlineNativeLifetime(() => false);
        model.SavedOrdinaryDeadlineMinutes.Should().BeNull();
        model.IsOrdinaryDeadlineDraftChanged.Should().BeFalse();
    }

    [Theory]
    [InlineData("get settings.sessions.execution.active-deadline-minutes", 5)]
    [InlineData("set settings.sessions.execution.active-deadline-minutes to 10", 10)]
    [InlineData("reset settings.sessions.execution.active-deadline-minutes", 5)]
    public async Task TypedDeadlineRoutesUseTheSameConfirmedPreference(string input, int minutes)
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: settings.Service);
        using var model = f.ViewModel;
        await f.RunAsync(input);
        model.SavedOrdinaryDeadlineMinutes.Should().Be(minutes);
        settings.Service.Capture().Minutes.Should().Be(minutes);

    }

    [Theory]
    [InlineData("stale")]
    [InlineData("invalid")]
    [InlineData("unrefreshed")]
    [InlineData("denied")]
    [InlineData("read")]
    [InlineData("hidden")]
    public async Task NativeDeadlineFailuresCannotReportOrActivateSuccess(string fault)
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: settings.Service);
        using var model = f.ViewModel;
        await model.InitializeAsync();
        var visible = true;
        model.BindOrdinaryDeadlineNativeLifetime(() => visible);
        if (fault is not "unrefreshed") { await model.RefreshOrdinaryDeadlineCommand.ExecuteAsync(); }
        model.SelectedOrdinaryDeadlineMinutes = fault is "invalid" ? 61 : 1;
        if (fault is "stale") { settings.Preferences.Save(new(10)); }
        if (fault is "denied")
        {
            settings.Audit.Before = _ => model.BindOrdinaryDeadlineNativeLifetime(() => false);
        }
        if (fault is "hidden") { settings.Audit.Before = _ => visible = false; }
        if (fault is "read") { settings.Store.Before = (_, _) => throw new IOException("injected read failure"); }
        await model.SaveOrdinaryDeadlineCommand.ExecuteAsync();
        model.OrdinaryDeadlineStatus.Should().Contain("unavailable");
        model.SavedOrdinaryDeadlineMinutes.Should().BeNull();

    }

    [Fact]
    public async Task InvalidTypedDeadlineShowsClarificationAndActivatedVoiceUsesSameSave()
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: settings.Service);
        using var model = f.ViewModel;
        await model.InitializeAsync();
        await model.ExecuteOrdinaryDeadlineCommandAsync(new(AppearanceCommandOperation.Clarify, Error: "choose minutes"),
            SecurityAuditInitiator.TypedCommand, TestContext.Current.CancellationToken);
        model.ResponseTitle.Should().Be("Clarify future task deadline.");
        await f.RaiseActivatedTranscriptAsync("Kora, set settings.sessions.execution.active-deadline-minutes to 1", 1);
        settings.Service.Capture().Minutes.Should().Be(1);
    }

    [Fact]
    public async Task MissingSetterValueCannotSaveAnImplicitDefault()
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: settings.Service);
        using var model = f.ViewModel;
        await model.InitializeAsync();
        await model.ExecuteOrdinaryDeadlineCommandAsync(new(AppearanceCommandOperation.Set),
            SecurityAuditInitiator.TypedCommand, TestContext.Current.CancellationToken);
        model.SavedOrdinaryDeadlineMinutes.Should().BeNull();
        settings.Preferences.Load().Should().BeNull();
    }

    [Fact]
    public async Task PrivacyChangeAfterDiscoveryReadbackCannotPublishAConfirmedValue()
    {
        await using var settings = new OrdinaryDeadlineConfigurationFixture();
        var f = new Fixture(ordinaryDeadlineConfiguration: settings.Service);
        using var model = f.ViewModel;
        await model.InitializeAsync();
        var reads = 0;
        settings.Store.Before = (operation, name) =>
        {
            if (operation is "read" && name.Contains("minutes", StringComparison.Ordinal) && ++reads == 2)
            { f.Session.IsUnlocked = false; }
        };
        await model.ExecuteOrdinaryDeadlineCommandAsync(new(AppearanceCommandOperation.Get),
            SecurityAuditInitiator.TypedCommand, TestContext.Current.CancellationToken);
        model.SavedOrdinaryDeadlineMinutes.Should().BeNull();
        model.OrdinaryDeadlineStatus.Should().Contain("unavailable");
    }
}
