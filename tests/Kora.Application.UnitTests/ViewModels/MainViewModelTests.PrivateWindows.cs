using Kora.Core.Platform;
using AwesomeAssertions;

using Kora.Core.Communication;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("owner", "another copy of Kora is in charge")]
    [InlineData("session-locked", "Windows says this PC is locked")]
    [InlineData("observed-locked", "Windows says this PC is locked")]
    [InlineData("call", "You're in a call")]
    [InlineData("other", "Kora can't confirm it's safe to show private content right now.")]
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
        }

        f.ViewModel.ReportPrivateWindowUnavailable("Customizations", ownsInstance: reason is not "owner");

        f.ViewModel.ResponseTitle.Should().Be("Customizations can't open right now.");
        f.ViewModel.ResponseBody.Should().Contain(expected);
        f.ViewModel.ReportUnavailable("Permission grants can't open right now.", "Choose the session again.");
        f.ViewModel.ResponseTitle.Should().Be("Permission grants can't open right now.");
        f.ViewModel.ResponseBody.Should().Be("Choose the session again.");
    }
}
