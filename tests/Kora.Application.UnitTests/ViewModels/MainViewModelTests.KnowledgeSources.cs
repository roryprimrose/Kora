using AwesomeAssertions;
using Kora.Application.ViewModels;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task KnowledgeSourceRefreshAdmissionEndsWithPrivacyTopologyOrCallChanges()
    {
        var f = await Fixture.CreateInitializedAsync();
        var admission = f.ViewModel.CaptureKnowledgeSourceRefreshAdmission();
        admission.Should().NotBeNull();
        admission!().Should().BeTrue();
        f.PrivacyObservation.Current = f.PrivacyObservation.Current with { TopologyRevision = 100 };
        admission().Should().BeFalse("a device change retires the captured admission");

        admission = f.ViewModel.CaptureKnowledgeSourceRefreshAdmission()!;
        f.CallState.SetState(Kora.Core.Communication.CallState.Active);
        await f.Dispatcher.LastInvocation;
        admission().Should().BeFalse();
        f.ViewModel.CaptureKnowledgeSourceRefreshAdmission().Should().BeNull("a protected call refuses automatic refresh");
        f.CallState.SetState(Kora.Core.Communication.CallState.Clear);
        await f.Dispatcher.LastInvocation;
        admission().Should().BeFalse("a newer call policy revision is not renewed authority");

        var owner = true;
        f.ViewModel.BindCallOwnershipGate(() => owner);
        admission = f.ViewModel.CaptureKnowledgeSourceRefreshAdmission()!;
        admission().Should().BeTrue();
        owner = false;
        admission().Should().BeFalse();
        f.ViewModel.CaptureKnowledgeSourceRefreshAdmission().Should().BeNull();
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExitJoinsNamedSourceResourcesBeforeAnyShutdownDecision(bool fail)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var joined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = false;
        fixture.ViewModel.BindKnowledgeSourcesShutdown(async () =>
        {
            started = true;
#pragma warning disable VSTHRD003 // Deterministic completion barrier, not dispatcher-affine foreign work.
            await joined.Task;
#pragma warning restore VSTHRD003
            if (fail) { throw new IOException("Synthetic cleanup uncertainty."); }
        });
        var exit = fixture.ViewModel.ExitAsync();
        started.Should().BeTrue();
        exit.IsCompleted.Should().BeFalse();
        fixture.WindowActions.Should().NotContain(WindowAction.Close);
        joined.SetResult();
        await exit;
        fixture.WindowActions.Contains(WindowAction.Close).Should().Be(!fail);
        fixture.ViewModel.BindKnowledgeSourcesShutdown(null);
        await fixture.ViewModel.DisposeAsync();
    }
}
