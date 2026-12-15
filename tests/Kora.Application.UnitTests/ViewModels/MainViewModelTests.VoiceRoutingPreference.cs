using AwesomeAssertions;

using Kora.Application.UnitTests.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Conversation.SessionRouting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task RoutingRowsUseConfirmedCompanionsAndPreserveUnrelatedDrafts()
    {
        var f = await ReplyHostAsync();
        await using var setting = new VoiceRoutingConfigurationServiceTests.Fixture();
        var model = f.ViewModel;
        model.BindVoiceRoutingConfiguration(setting.Service);
        model.BindVoiceRoutingNativeLifetime(static () => true);
        model.SelectedVoiceContinuationMinutes = 10;
        model.SelectedVoiceFreshStartMinutes = 120;
        model.SelectedOneOffDestination = MainViewModel.OneOffDestinationChoices[1];
        await model.SaveVoiceRoutingCommand.ExecuteAsync();
        model.SelectedOneOffDestination = MainViewModel.OneOffDestinationChoices[2];
        model.SelectedVoiceContinuationMinutes = 40;
        model.SelectedVoiceFreshStartMinutes = 90;
        await model.SaveVoiceRoutingTimesCommand.ExecuteAsync();
        model.CaptureVoiceRoutingPreferences().Should().Be(new VoiceRoutingPreferences(40, 90, OneOffDestination.QuickQuestions));
        model.SelectedOneOffDestination.Value.Should().Be(OneOffDestination.LastChat);
        model.SelectedVoiceContinuationMinutes = 99;
        model.SelectedVoiceFreshStartMinutes = 100;
        await model.SaveOneOffDestinationCommand.ExecuteAsync();
        model.CaptureVoiceRoutingPreferences().Should().Be(new VoiceRoutingPreferences(40, 90, OneOffDestination.LastChat));
        model.SelectedVoiceContinuationMinutes.Should().Be(99);
        await model.ResetVoiceRoutingTimesCommand.ExecuteAsync();
        model.CaptureVoiceRoutingPreferences().Should().Be(new VoiceRoutingPreferences(30, 60, OneOffDestination.LastChat));
        model.SelectedVoiceContinuationMinutes = 1;
        model.SelectedVoiceFreshStartMinutes = 2;
        await model.ResetOneOffDestinationCommand.ExecuteAsync();
        model.CaptureVoiceRoutingPreferences().Should().Be(VoiceRoutingPreferences.Default);
        model.SelectedVoiceFreshStartMinutes.Should().Be(2);
        setting.Store.Writes.Should().Be(5);
        model.SelectedVoiceContinuationMinutes = 90;
        model.SelectedVoiceFreshStartMinutes = 60;
        await model.SaveVoiceRoutingTimesCommand.ExecuteAsync();
        setting.Store.Writes.Should().Be(5);
        model.ResponseTitle.Should().Be("Voice routing setting not saved.");
        model.BindVoiceRoutingNativeLifetime(static () => false);
        await model.ResetOneOffDestinationCommand.ExecuteAsync();
        setting.Store.Writes.Should().Be(5);
        f.Voice.StartCalls.Should().Be(0);
        await model.DisposeAsync();
    }

    [Fact]
    public async Task VoiceRoutingSettingsSaveResetAndCaptureOnlyConfirmedValues()
    {
        var f = await ReplyHostAsync();
        await using var setting = new VoiceRoutingConfigurationServiceTests.Fixture();
        var model = f.ViewModel;
        model.CaptureVoiceRoutingPreferences().Should().BeNull();
        model.VoiceRoutingStatus.Should().StartWith("Voice routing settings unavailable.");
        model.SavedVoiceContinuationMinutes.Should().BeNull();
        model.SavedVoiceFreshStartMinutes.Should().BeNull();
        model.IsVoiceRoutingDraftChanged.Should().BeFalse();
        model.CanChangeVoiceRouting.Should().BeFalse();
        model.BindVoiceRoutingConfiguration(setting.Service);
        model.VoiceRoutingStatus.Should().Be(
            "Continue the last session for 30 minutes; suggest a new session after 60 minutes; one-off questions go to a new session (default).");
        model.CaptureVoiceRoutingPreferences().Should().Be(VoiceRoutingPreferences.Default);
        model.CanChangeVoiceRouting.Should().BeFalse();
        await model.SaveVoiceRoutingCommand.ExecuteAsync();
        model.ResponseTitle.Should().Be("Voice routing setting unavailable.");
        setting.Store.Writes.Should().Be(0);

        model.BindVoiceRoutingNativeLifetime(static () => true);
        model.CanChangeVoiceRouting.Should().BeTrue();
        model.SelectedVoiceContinuationMinutes = 10;
        model.IsVoiceRoutingDraftChanged.Should().BeTrue();
        model.SelectedVoiceContinuationMinutes = 30;
        model.SelectedVoiceFreshStartMinutes = 120;
        model.IsVoiceRoutingDraftChanged.Should().BeTrue();
        model.SelectedVoiceFreshStartMinutes = 60;
        model.SelectedOneOffDestination = MainViewModel.OneOffDestinationChoices[1];
        model.IsVoiceRoutingDraftChanged.Should().BeTrue();
        model.SelectedOneOffDestination = MainViewModel.OneOffDestinationChoices[0];
        model.IsVoiceRoutingDraftChanged.Should().BeFalse();

        model.SelectedVoiceContinuationMinutes = 10;
        model.SelectedVoiceFreshStartMinutes = 120;
        model.SelectedOneOffDestination = MainViewModel.OneOffDestinationChoices[1];
        model.SelectedOneOffDestination.ToString().Should().Be("My \"Quick questions\" session");
        await model.SaveVoiceRoutingCommand.ExecuteAsync();
        model.CaptureVoiceRoutingPreferences().Should().Be(new VoiceRoutingPreferences(10, 120, OneOffDestination.QuickQuestions));
        model.VoiceRoutingStatus.Should().Be(
            "Continue the last session for 10 minutes; suggest a new session after 120 minutes; one-off questions go to your \"Quick questions\" session (saved).");
        model.SavedVoiceContinuationMinutes.Should().Be(10);
        model.SavedVoiceFreshStartMinutes.Should().Be(120);
        model.IsVoiceRoutingDraftChanged.Should().BeFalse();

        await model.ResetVoiceRoutingCommand.ExecuteAsync();
        model.CaptureVoiceRoutingPreferences().Should().Be(VoiceRoutingPreferences.Default);
        model.SelectedVoiceContinuationMinutes.Should().Be(30);
        model.SelectedVoiceFreshStartMinutes.Should().Be(60);
        model.SelectedOneOffDestination.Value.Should().Be(OneOffDestination.NewChat);
        setting.Store.Writes.Should().Be(2);
        f.Voice.StartCalls.Should().Be(0);
        await model.DisposeAsync();
    }

    [Fact]
    public async Task ContinuationLongerThanTheNewChatTimeIsRejectedWithoutWriting()
    {
        var f = await ReplyHostAsync();
        await using var setting = new VoiceRoutingConfigurationServiceTests.Fixture();
        f.ViewModel.BindVoiceRoutingConfiguration(setting.Service);
        f.ViewModel.BindVoiceRoutingNativeLifetime(static () => true);
        f.ViewModel.SelectedVoiceContinuationMinutes = 90;
        await f.ViewModel.SaveVoiceRoutingCommand.ExecuteAsync();
        f.ViewModel.ResponseTitle.Should().Be("Voice routing setting not saved.");
        setting.Store.Writes.Should().Be(0);
        f.ViewModel.CaptureVoiceRoutingPreferences().Should().Be(VoiceRoutingPreferences.Default);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("load")]
    [InlineData("save")]
    [InlineData("native-lost")]
    [InlineData("native-replaced")]
    public async Task VoiceRoutingSettingFailuresAreReportedAndNeverApplied(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var setting = new VoiceRoutingConfigurationServiceTests.Fixture();
        if (boundary is "load") { setting.Store.LoadFailure = new UnauthorizedAccessException("Synthetic"); }
        f.ViewModel.BindVoiceRoutingConfiguration(setting.Service);
        var native = true;
        f.ViewModel.BindVoiceRoutingNativeLifetime(() => native);
        if (boundary is "load")
        {
            f.ViewModel.CanChangeVoiceRouting.Should().BeFalse();
            f.ViewModel.SavedVoiceContinuationMinutes.Should().BeNull();
            f.ViewModel.SavedVoiceFreshStartMinutes.Should().BeNull();
            f.ViewModel.IsVoiceRoutingDraftChanged.Should().BeFalse();
            f.ViewModel.VoiceRoutingStatus.Should().StartWith("Voice routing settings unavailable.");
        }
        if (boundary is "save") { setting.Store.SaveFailure = new IOException("Synthetic"); }
        setting.Backing.Audit.BeforeWrite = item =>
        {
            if (item.Outcome != SecurityAuditOutcome.Requested) { return; }
            f.ViewModel.CanChangeVoiceRouting.Should().BeFalse();
            if (boundary is "native-lost") { native = false; }
            if (boundary is "native-replaced") { f.ViewModel.BindVoiceRoutingNativeLifetime(static () => true); }
        };
        f.ViewModel.SelectedVoiceContinuationMinutes = 10;
        if (boundary is "save")
        {
            var failure = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            f.ViewModel.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(f.ViewModel.ResponseTitle), StringComparison.Ordinal)
                    && string.Equals(f.ViewModel.ResponseTitle, "Voice routing setting not confirmed.", StringComparison.Ordinal))
                { failure.TrySetResult(); }
            };
            f.ViewModel.SaveVoiceRoutingCommand.Execute(null);
            await failure.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        }
        else { await f.ViewModel.SaveVoiceRoutingCommand.ExecuteAsync(); }
        f.ViewModel.CaptureVoiceRoutingPreferences()?.ContinuationMinutes.Should().Be(30);
        f.ViewModel.ResponseTitle.Should().Be(boundary is "load" ? "Voice routing setting unavailable."
            : boundary is "save" ? "Voice routing setting not confirmed." : "Voice routing setting denied.");
        await f.ViewModel.DisposeAsync();
    }
}
