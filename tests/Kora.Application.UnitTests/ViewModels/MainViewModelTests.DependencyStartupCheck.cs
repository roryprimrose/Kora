using AwesomeAssertions;

using Kora.Application.ViewModels;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Startup_readiness_and_handoff_require_the_owned_dependency_check_to_finish()
    {
        var f = new Fixture();
        f.Probe.Status = new DependencyStatus(
            "local.inference", "Local model inference (Ollama)",
            DependencyReadiness.Ready, "Inference verified.");
        f.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await f.ViewModel.InitializeAsync();

        f.ViewModel.IsDependencyCheckActive.Should().BeTrue();
        f.ViewModel.LocalModelDependency.Should().BeNull();
        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeFalse();
        f.ViewModel.CanRevealPrivatePresentation.Should().BeTrue();

        f.Probe.Gate.SetResult();
        await f.ViewModel.DependencyStartupCheck.WaitAsync(TestContext.Current.CancellationToken);

        f.ViewModel.IsDependencyCheckActive.Should().BeFalse();
        f.ViewModel.LocalModelDependency.Should().Be(f.Probe.Status);
        await f.RunAsync("which models are enabled");
        f.ViewModel.ResponseBody.Should().Contain("Local models are enabled and Ollama is ready.");
        (await f.ViewModel.TryPrepareHandoffAsync()).Should().BeTrue();
        f.ViewModel.CanRevealPrivatePresentation.Should().BeFalse();
        f.ViewModel.Dispose();
    }

    [Theory]
    [InlineData(StartupCheckClosure.Open, false)]
    [InlineData(StartupCheckClosure.Open, true)]
    [InlineData(StartupCheckClosure.Disposed, false)]
    [InlineData(StartupCheckClosure.Disposed, true)]
    [InlineData(StartupCheckClosure.Exited, false)]
    [InlineData(StartupCheckClosure.Exited, true)]
    public async Task Startup_dependency_check_applies_its_result_only_while_the_window_is_open(StartupCheckClosure closure, bool fail)
    {
        var token = TestContext.Current.CancellationToken;
        var f = new Fixture();
        f.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var continuation = await InitializeWithHeldContinuationAsync(f);

        f.ViewModel.IsDependencyCheckActive.Should().BeTrue();
        f.ViewModel.RefreshCommand.CanExecute(null).Should().BeFalse();
        await f.ViewModel.DetectMicrophonesAsync();
        f.ViewModel.ResponseTitle.Should().Be("Kora is checking PowerShell and the on-device model.");

        if (closure == StartupCheckClosure.Exited)
        {
            await f.RunAsync("exit the application");
            f.WindowActions.Should().Contain(WindowAction.Close);
        }
        if (fail) { f.Probe.Gate.SetException(new IOException("Synthetic probe failure.")); }
        else { f.Probe.Gate.SetResult(); }
        // The probe has finished before the window closes; only the result's continuation is still held.
        await continuation.WaitForPostAsync(token);
        if (closure == StartupCheckClosure.Disposed) { f.ViewModel.Dispose(); }
        while (!f.ViewModel.DependencyStartupCheck.IsCompleted) { await continuation.RunNextAsync(token); }
        await f.ViewModel.DependencyStartupCheck;
        continuation.Release();

        var applied = closure == StartupCheckClosure.Open;
        f.ViewModel.Dependencies.Any(status => string.Equals(status.Id, "storage", StringComparison.Ordinal)).Should().Be(applied && !fail);
        f.Bootstrapper.Tasks.Tasks.Any(task => string.Equals(task.Id, "environment.check", StringComparison.Ordinal) && task.State == SetupTaskState.Failed)
            .Should().Be(applied && fail);
        f.ViewModel.IsDependencyCheckActive.Should().Be(closure == StartupCheckClosure.Disposed);
    }

    [Fact]
    public async Task Startup_dependency_check_starts_once_and_never_after_disposal()
    {
        var token = TestContext.Current.CancellationToken;
        var f = new Fixture();
        f.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await f.ViewModel.InitializeAsync();
        var first = f.ViewModel.DependencyStartupCheck;
        await f.ViewModel.InitializeAsync();
        f.ViewModel.DependencyStartupCheck.Should().BeSameAs(first, "a running check is never duplicated");
        f.Probe.Gate.SetResult();
        await first.WaitAsync(token);
        f.ViewModel.IsDependencyCheckActive.Should().BeFalse();

        var disposed = new Fixture();
        disposed.ViewModel.Dispose();
        await disposed.ViewModel.InitializeAsync();
        disposed.ViewModel.IsDependencyCheckActive.Should().BeFalse();
        disposed.ViewModel.DependencyStartupCheck.IsCompleted.Should().BeTrue();
    }

    [Fact]
    public async Task Disposing_during_the_startup_dependency_check_cancels_it_without_applying_a_result()
    {
        var token = TestContext.Current.CancellationToken;
        var f = new Fixture();
        f.Probe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await f.ViewModel.InitializeAsync();

        f.ViewModel.Dispose();
        await f.ViewModel.DependencyStartupCheck.WaitAsync(token);

        f.Probe.Gate.Task.IsCompleted.Should().BeFalse();
        f.ViewModel.Dependencies.Any(status => string.Equals(status.Id, "storage", StringComparison.Ordinal))
            .Should().BeFalse();
        f.Bootstrapper.Tasks.Tasks.Any(task => string.Equals(task.Id, "environment.check", StringComparison.Ordinal)
            && task.State == SetupTaskState.Failed).Should().BeFalse();
    }

    private static async Task<HeldProbeContinuation> InitializeWithHeldContinuationAsync(Fixture f)
    {
        var continuation = new HeldProbeContinuation();
        var token = TestContext.Current.CancellationToken;
        var original = SynchronizationContext.Current;
        Task initialize;
        try
        {
            SynchronizationContext.SetSynchronizationContext(continuation);
            initialize = f.ViewModel.InitializeAsync();
        }
        finally { SynchronizationContext.SetSynchronizationContext(original); }
        while (!initialize.IsCompleted)
        {
            var next = continuation.WaitForPostAsync(token);
            if (await Task.WhenAny(initialize, next) == next) { await continuation.RunNextAsync(token); }
        }
        await initialize;
        return continuation;
    }

    public enum StartupCheckClosure
    {
        Open,
        Disposed,
        Exited,
    }
}
