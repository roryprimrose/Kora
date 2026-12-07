using AwesomeAssertions;

using Kora.Core;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public void Native_host_admission_failure_has_truthful_visible_recovery_without_a_question_window()
    {
        var fixture = new Fixture();
        fixture.ViewModel.ReportHostInteractionFailure("Storage unavailable. No successful query receipt.");
        fixture.ViewModel.ResponseTitle.Should().Be("The requested operation could not finish.");
        fixture.ViewModel.ResponseBody.Should().Contain("No successful query receipt");
        fixture.ViewModel.State.Should().Be(AssistantState.Failure);
        fixture.ViewModel.ReportSessionRetentionFailure("Old sessions couldn't be archived or deleted.");
        fixture.ViewModel.ResponseTitle.Should().Be("Old sessions weren't cleaned up.");
        fixture.ViewModel.ResponseBody.Should().Be("Old conversations could not be cleaned up. Keep the existing retention settings while checking the reported storage issue in Troubleshooting.");
        fixture.ViewModel.IsVisualResponseVisible.Should().BeTrue();
    }
}
