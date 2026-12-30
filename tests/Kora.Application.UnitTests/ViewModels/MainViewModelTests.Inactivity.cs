using AwesomeAssertions;

using Kora.Application.ViewModels;
using Kora.Core;
using Kora.Core.Commands;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task DetailsQuestionWaitingInAnInformationStateStillPreventsAutoHiding()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await using var details = new PendingDetailsQuestion(fixture);
        await details.PresentAsync();
        SetPresentationProperty(fixture.ViewModel, nameof(MainViewModel.State), AssistantState.Information);
        fixture.ViewModel.IsResponseInteractionPending.Should().BeTrue();
        fixture.ViewModel.CanAutoHidePresence.Should().BeFalse();
        fixture.ViewModel.CommandSubmitLabel.Should().Be("Answer");
        fixture.ViewModel.CommandInputPlaceholder.Should().Contain("Yes or Not now");
        fixture.ViewModel.RetireDetailsOffer();
        fixture.ViewModel.CommandSubmitLabel.Should().Be("Run");
        fixture.ViewModel.CommandInputPlaceholder.Should().Be("Type a command or / for artifacts");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Idle_presence_can_auto_hide_whether_or_not_microphone_capture_is_active(bool listening)
    {
        var fixture = new Fixture();
        SetPresentationProperty(fixture.ViewModel, nameof(MainViewModel.State), AssistantState.Information);
        SetPresentationProperty(fixture.ViewModel, nameof(MainViewModel.IsListening), listening);

        fixture.ViewModel.CanAutoHidePresence.Should().BeTrue();
    }

    [Fact]
    public async Task Presence_visibility_uses_only_confirmed_values_and_preserves_the_saved_timeout()
    {
        var fixture = new Fixture();
        fixture.AppearancePreferences.PresenceAlwaysShow = true;
        fixture.AppearancePreferences.PresenceTimeoutSeconds = 23;
        var main = fixture.ViewModel;
        await main.InitializeAsync();
        SetPresentationProperty(main, nameof(MainViewModel.State), AssistantState.Information);
        main.SelectedPresenceVisibility.AlwaysShow.Should().BeTrue();
        main.CanAutoHidePresence.Should().BeFalse();
        main.IsResponseAlwaysVisible.Should().BeFalse();

        fixture.AppearancePreferences.SaveException = new IOException("fixture save failure");
        main.SelectedPresenceVisibility = main.ResponseVisibilityOptions.Single(choice => !choice.AlwaysShow);
        await main.AppearanceUpdate;
        main.SelectedPresenceVisibility.AlwaysShow.Should().BeTrue();
        main.CanAutoHidePresence.Should().BeFalse();

        fixture.AppearancePreferences.SaveException = null;
        await main.ResetPresenceAlwaysVisibleCommand.ExecuteAsync();
        main.SelectedPresenceVisibility.AlwaysShow.Should().BeFalse();
        fixture.AppearancePreferences.PresenceAlwaysShow.Should().BeFalse();
        main.PresenceTimeoutSeconds.Should().Be(23);
        fixture.AppearancePreferences.SavedPresenceTimeoutSeconds.Should().BeNull();
        fixture.AppearancePreferences.SavedResponseWindowSettings.Should().BeNull();
    }

    [Fact]
    public async Task Keeping_response_visible_does_not_pin_the_presence()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        SetPresentationProperty(fixture.ViewModel, nameof(MainViewModel.State), AssistantState.Information);
        fixture.ViewModel.IsResponseAlwaysVisible = true;
        await fixture.ViewModel.PreferenceUpdate;

        fixture.ViewModel.IsResponseAlwaysVisible.Should().BeTrue();
        fixture.ViewModel.CanAutoHidePresence.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(MainViewModel.IsBusy))]
    [InlineData(nameof(MainViewModel.IsSpeaking))]
    [InlineData(nameof(MainViewModel.IsLocalTaskCancellable))]
    [InlineData(nameof(MainViewModel.IsLocalModelSetupActive))]
    [InlineData(nameof(MainViewModel.IsPowerShellSetupActive))]
    public void Presence_does_not_auto_hide_during_work_or_speech(string property)
    {
        var fixture = new Fixture();
        SetPresentationProperty(fixture.ViewModel, nameof(MainViewModel.State), AssistantState.Information);
        SetPresentationProperty(fixture.ViewModel, property, true);

        fixture.ViewModel.CanAutoHidePresence.Should().BeFalse();
    }

    [Fact]
    public void Response_recovery_actions_prevent_presence_auto_hiding()
    {
        var fixture = new Fixture();
        SetPresentationProperty(fixture.ViewModel, nameof(MainViewModel.State), AssistantState.Information);
        SetPresentationProperty<IReadOnlyList<ResponseAction>>(
            fixture.ViewModel,
            nameof(MainViewModel.ResponseActions),
            [new ResponseAction(ResponseActionKind.OpenVoiceSettings, "Review voice settings")]);

        fixture.ViewModel.HasResponseActions.Should().BeTrue();
        fixture.ViewModel.CanAutoHidePresence.Should().BeFalse();
    }

    [Fact]
    public void Presence_hiding_remains_presentation_only_and_does_not_stop_audio()
    {
        var fixture = new Fixture();
        var actions = new List<WindowAction>();
        fixture.ViewModel.WindowActionRequested += (_, action) => actions.Add(action);
        fixture.Events.Clear();

        fixture.ViewModel.HidePresentation();

        actions.Should().Equal(WindowAction.Hide);
        fixture.Events.Should().Equal("window.Hide");
    }

    private static void SetPresentationProperty<T>(MainViewModel viewModel, string name, T value) =>
        typeof(MainViewModel).GetProperty(name)!.SetValue(viewModel, value);
}
