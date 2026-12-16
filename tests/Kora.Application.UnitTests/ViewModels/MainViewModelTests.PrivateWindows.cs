using Kora.Core.Platform;
using AwesomeAssertions;

using Kora.Core.Communication;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("owner", "Kora hasn't confirmed ownership of this app instance. Use the instance that owns the session; private windows stay closed until ownership is confirmed.")]
    [InlineData("session-locked", "Windows reports that this PC is locked, so Kora keeps private windows closed until it is unlocked. Return to an unlocked Windows session before opening private content.")]
    [InlineData("observed-locked", "Windows reports that this PC is locked, so Kora keeps private windows closed until it is unlocked. Return to an unlocked Windows session before opening private content.")]
    [InlineData("call", "You're in a call")]
    [InlineData("unknown-call", "can't confirm whether a call is active")]
    [InlineData("suspected-call", "can't confirm whether a call is active")]
    [InlineData("other", "Kora can't confirm that private content can be shown safely. Keep private windows closed until Windows privacy and ownership are confirmed.")]
    public async Task A_private_window_that_cannot_open_says_why_in_plain_words(string reason, string expected)
    {
        var f = await Fixture.CreateInitializedAsync();
        switch (reason)
        {
            case "session-locked": f.Session.IsUnlocked = false; break;
            case "observed-locked":
                f.PrivacyObservation.Current = f.PrivacyObservation.Current with { SessionState = WindowsSessionState.Locked };
                break;
            case "call": f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; break;
            case "unknown-call": f.CallState.SetState(CallState.Unknown); await f.Dispatcher.LastInvocation; break;
            case "suspected-call": f.CallState.SetState(CallState.Suspected); await f.Dispatcher.LastInvocation; break;
        }

        f.ViewModel.ReportPrivateWindowUnavailable("Customizations", ownsInstance: reason is not "owner");

        f.ViewModel.ResponseTitle.Should().Be("Customizations can't open right now.");
        f.ViewModel.ResponseBody.Should().Contain(expected);
        f.Voice.StartCalls.Should().Be(0);
        f.CallPreferences.SaveCalls.Should().Be(0);
        f.ViewModel.ReportUnavailable("Permissions can't open right now.", "Choose the session again.");
        f.ViewModel.ResponseTitle.Should().Be("Permissions can't open right now.");
        f.ViewModel.ResponseBody.Should().Be("Choose the session again.");
    }
}
