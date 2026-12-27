using AwesomeAssertions;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task SpokenAlwaysSettingRequiresSeparateNativeReviewAndDoesNotEnableOtherApprovals()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindSpokenAlwaysApprovalsNativeLifetime(static () => true);
        f.ViewModel.SpokenAlwaysApprovalsStatus.Should().Contain("Off");
        await FluentActions.Awaiting(() => f.ViewModel.ConfirmSpokenAlwaysApprovalsCommand.ExecuteAsync())
            .Should().ThrowAsync<InvalidOperationException>();
        f.ViewModel.HasSpokenAlwaysApprovalReview.Should().BeFalse();
        await f.ViewModel.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync();
        f.ViewModel.HasSpokenAlwaysApprovalReview.Should().BeTrue();
        f.ViewModel.SpokenAlwaysApprovalsStatus.Should().Contain("that exact action without asking again");
        f.CallPreferences.SavedSettings.Should().BeNull();
        await f.ViewModel.CancelSpokenAlwaysApprovalsCommand.ExecuteAsync();
        f.ViewModel.HasSpokenAlwaysApprovalReview.Should().BeFalse();
        f.ViewModel.SpokenAlwaysApprovalsStatus.Should().Contain("Off");
        f.CallState.SetState(CallState.Active);
        await f.ViewModel.CallClosureTask;
        await f.ViewModel.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync();
        await f.ViewModel.ConfirmSpokenAlwaysApprovalsCommand.ExecuteAsync();
        f.ViewModel.HasSpokenAlwaysApprovalReview.Should().BeFalse();
        f.CallPreferences.SavedSettings!.AllowSpokenAlwaysApprovalsDuringCalls.Should().BeTrue();
        f.CallPreferences.SavedSettings.AllowSpokenApprovalsDuringCalls.Should().BeFalse();
        f.ViewModel.SpokenAlwaysApprovalsStatus.Should().Contain("On");
        await f.ViewModel.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync();
        f.ViewModel.SpokenAlwaysApprovalsStatus.Should().Contain("disable");
        await f.ViewModel.ConfirmSpokenAlwaysApprovalsCommand.ExecuteAsync();
        f.CallPreferences.SavedSettings.AllowSpokenAlwaysApprovalsDuringCalls.Should().BeFalse();
        await f.ViewModel.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync();
        await f.ViewModel.CancelSpokenAlwaysApprovalsCommand.ExecuteAsync();
        await FluentActions.Awaiting(() => f.ViewModel.ConfirmSpokenAlwaysApprovalsCommand.ExecuteAsync())
            .Should().ThrowAsync<InvalidOperationException>();
        f.CallPreferences.SavedSettings.AllowSpokenAlwaysApprovalsDuringCalls.Should().BeFalse();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData("call")]
    [InlineData("privacy")]
    [InlineData("ownership")]
    public async Task SpokenAlwaysReviewCannotSurviveCallPrivacyOrOwnershipChanges(string boundary)
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindSpokenAlwaysApprovalsNativeLifetime(static () => true);
        long owner = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        await f.ViewModel.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync();
        switch (boundary)
        {
            case "call": f.CallState.SetState(CallState.Active); await f.ViewModel.CallClosureTask; break;
            case "privacy": f.Session.IsUnlocked = false; break;
            case "ownership": owner++; break;
        }
        await FluentActions.Awaiting(() => f.ViewModel.ConfirmSpokenAlwaysApprovalsCommand.ExecuteAsync())
            .Should().ThrowAsync<InvalidOperationException>();
        f.CallPreferences.SavedSettings.Should().BeNull();
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task SpokenAlwaysReviewCannotBeInitiatedByVoiceOrModel()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.BindSpokenAlwaysApprovalsNativeLifetime(static () => true);
        using var origin = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        await FluentActions.Awaiting(() => f.ViewModel.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync())
            .Should().ThrowAsync<InvalidOperationException>();
        f.CallPreferences.SavedSettings.Should().BeNull();
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task SpokenAlwaysRequiresLiveSettingsAndRejectsLateSaveAfterAudit()
    {
        var f = await Fixture.CreateInitializedAsync();
        await FluentActions.Awaiting(() => f.ViewModel.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync())
            .Should().ThrowAsync<InvalidOperationException>();
        var visible = true;
        f.ViewModel.BindSpokenAlwaysApprovalsNativeLifetime(() => visible);
        await f.ViewModel.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync();
        f.Audit.BeforeWrite = audit =>
        {
            if (audit.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Requested) { visible = false; }
        };
        await f.ViewModel.ConfirmSpokenAlwaysApprovalsCommand.ExecuteAsync();
        f.CallPreferences.SavedSettings.Should().BeNull();
        f.ViewModel.SpokenAlwaysApprovalsStatus.Should().Contain("Off");
        f.ViewModel.Dispose();
    }
}
