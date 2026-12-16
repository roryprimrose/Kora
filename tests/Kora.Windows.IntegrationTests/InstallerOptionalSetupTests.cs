using System.Diagnostics;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Setup;
using Kora.Testing;
using Kora.Windows.Audio;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection("Host tracing")]
public sealed class InstallerOptionalSetupTests
{
    [Fact]
    public void OptionsAreUncheckedByDefault()
    {
        new OptionalComponents().Any.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, true)]
    [InlineData(true, true, true, true)]
    public async Task OnlyTheExplicitSelectionIsPassedAfterNativeApply(bool powerShell, bool inference, bool kokoro, bool copilot)
    {
        var optional = new RecordingSetup();
        var session = new InstallerSession(new RecordingEngine(), optional);
        var selection = new OptionalComponents(powerShell, inference, kokoro, copilot);
        session.Detected(0, false);
        session.Start(SetupAction.Install, true, selection);
        optional.Calls.Should().Be(0);
        session.Planned(0);
        optional.Calls.Should().Be(0);
        session.Applied(0, false);
        session.Phase.Should().Be(SetupPhase.PreparingOptional);
        session.CanClose.Should().BeFalse();
        session.CanCancelOptional.Should().BeTrue();
        session.CanLaunchOnClose.Should().BeFalse();
        await session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
        optional.Selection.Should().Be(selection);
        session.Phase.Should().Be(SetupPhase.Succeeded);
        session.ExitCode.Should().Be(0);
        session.CanLaunchOnClose.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CopilotUsesTheExistingSetupServiceOnlyAfterApplyAndPreservesVerificationFailure(bool fails)
    {
        var copilot = new RecordingCopilot { Fails = fails };
        var optional = new OptionalComponentSetup(NullLogger<KokoroTextToSpeechProvider>.Instance, copilot, () => false);
        await optional.PrepareAsync(new OptionalComponents(), new Progress<string>(), TestContext.Current.CancellationToken);
        copilot.Calls.Should().Be(0);
        var session = new InstallerSession(new RecordingEngine(), optional);
        session.Detected(0, false);
        session.Start(SetupAction.Install, true, new OptionalComponents(Copilot: true));
        session.Planned(0);
        copilot.Calls.Should().Be(0);
        session.Applied(0, false);
        await session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
        copilot.Calls.Should().Be(1);
        session.Phase.Should().Be(fails ? SetupPhase.Failed : SetupPhase.Succeeded);
        session.CanLaunchOnClose.Should().Be(!fails);
        if (fails) { session.Status.Should().Contain("Kora remains installed").And.Contain("CLI verification failed"); }
    }

    [Fact]
    public async Task ElevatedOptionalSetupCannotInstallCopilot()
    {
        var copilot = new RecordingCopilot();
        var optional = new OptionalComponentSetup(NullLogger<KokoroTextToSpeechProvider>.Instance, copilot, () => true);
        var prepare = () => optional.PrepareAsync(new OptionalComponents(Copilot: true),
            new Progress<string>(), TestContext.Current.CancellationToken);
        await prepare.Should().ThrowAsync<InvalidOperationException>().WithMessage("*non-elevated setup*");
        copilot.Calls.Should().Be(0);
    }

    [Fact]
    public void KoraOnlyAndUninstallDoNotPrepareOptionalComponents()
    {
        var optional = new RecordingSetup();
        var session = new InstallerSession(new RecordingEngine(), optional);
        session.Detected(0, true, installedScope: InstallScope.CurrentUser);
        session.Start(SetupAction.Uninstall, true);
        session.Planned(0);
        session.Applied(0, false);
        optional.Calls.Should().Be(0);
        session.Phase.Should().Be(SetupPhase.Succeeded);
    }

    [Fact]
    public void SelectionOnUninstallIsRejectedBeforePlanning()
    {
        var engine = new RecordingEngine();
        var session = new InstallerSession(engine, new RecordingSetup());
        session.Detected(0, true, installedScope: InstallScope.CurrentUser);
        var start = () => session.Start(SetupAction.Uninstall, true, new OptionalComponents(Kokoro: true));
        start.Should().Throw<InvalidOperationException>();
        engine.Plans.Should().Be(0);
    }

    [Fact]
    public void SelectionWithoutSetupServiceIsRejectedBeforePlanning()
    {
        var engine = new RecordingEngine();
        var session = new InstallerSession(engine);
        session.Detected(0, false);
        var start = () => session.Start(SetupAction.Install, true, new OptionalComponents(PowerShell: true));
        start.Should().Throw<InvalidOperationException>();
        engine.Plans.Should().Be(0);
    }

    [Fact]
    public async Task OptionalFailureIsExplicitAndDoesNotClaimRollbackOfInstalledKora()
    {
        var engine = new RecordingEngine();
        var optional = new RecordingSetup { Failure = new IOException("Download verification failed.") };
        var session = CreatePending(engine, optional);
        await session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
        session.Phase.Should().Be(SetupPhase.Failed);
        session.Status.Should().Contain("Kora remains installed").And.Contain("Download verification failed");
        session.ExitCode.Should().BeNegative();
        engine.Failures.Should().ContainSingle();
        session.CanClose.Should().BeTrue();
        session.CanLaunchOnClose.Should().BeFalse();
    }

    [Fact]
    public async Task AssetIdentityFailureIsExplicitAfterCoreInstallation()
    {
        var engine = new RecordingEngine();
        var session = CreatePending(engine, new RecordingSetup
        {
            Failure = new InvalidDataException("Asset digest does not match."),
        });
        await session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
        session.Phase.Should().Be(SetupPhase.Failed);
        session.Status.Should().Contain("Kora remains installed").And.Contain("digest");
        session.CanLaunchOnClose.Should().BeFalse();
        engine.Failures.Should().ContainSingle();
    }

    [Fact]
    public async Task OptionalCancellationRetainsInstalledKoraAndReportsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var session = CreatePending(new RecordingEngine(), new RecordingSetup());
        await session.PrepareOptionalAsync(cancellation.Token);
        session.Phase.Should().Be(SetupPhase.Cancelled);
        session.ExitCode.Should().Be(InstallerSession.UserCancelled);
        session.Status.Should().Contain("Kora remains installed").And.Contain("cancelled");
        session.CanLaunchOnClose.Should().BeFalse();
        session.CanClose.Should().BeTrue();
    }

    [Fact]
    public async Task NativeRestartRequirementSurvivesOptionalCompletion()
    {
        var session = CreatePending(new RecordingEngine(), new RecordingSetup(), restart: true);
        await session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
        session.ExitCode.Should().Be(InstallerSession.RebootRequired);
        session.Status.Should().Contain("will not restart");
        session.CanLaunchOnClose.Should().BeFalse();
    }

    [Fact]
    public void NativeApplyFailureNeverStartsOptionalPreparation()
    {
        var optional = new RecordingSetup();
        var session = new InstallerSession(new RecordingEngine(), optional);
        session.Detected(0, false);
        session.Start(SetupAction.Install, true, new OptionalComponents(Kokoro: true));
        session.Planned(0);
        session.Applied(-1, false);
        session.Phase.Should().Be(SetupPhase.Failed);
        optional.Calls.Should().Be(0);
    }

    [Fact]
    public async Task DuplicateOptionalPreparationIsRejected()
    {
        var optional = new RecordingSetup();
        var session = CreatePending(new RecordingEngine(), optional);
        await session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
        var duplicate = () => session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
        await duplicate.Should().ThrowAsync<InvalidOperationException>();
        optional.Calls.Should().Be(1);
    }

    [Fact]
    public async Task DependencyTimeoutIsReportedAsFailureNotUserCancellation()
    {
        var engine = new RecordingEngine();
        var session = new InstallerSession(engine, new TimingOutSetup());
        session.Detected(0, false);
        session.Start(SetupAction.Install, true, new OptionalComponents(Kokoro: true));
        session.Planned(0);
        session.Applied(0, false);
        await session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
        session.Phase.Should().Be(SetupPhase.Failed);
        session.Status.Should().Contain("timed out").And.Contain("Kora remains installed");
        engine.Failures.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SpeechUsesTheFrozenInstallApprovalAfterLongNativeApplyButNeverAfterNativeFailure(bool nativeFailure)
    {
        using var listener = Listen();
        var fixture = new SpeechComponentSetupFixture();
        var choice = await SpeechChoiceAsync(fixture);
        choice.Selected = true;
        var optional = new OptionalComponentSetup(NullLogger<KokoroTextToSpeechProvider>.Instance,
            new RecordingCopilot(), () => false);
        await using var session = new InstallerSession(new RecordingEngine(), optional);
        session.Detected(0, false);
        fixture.Time.Now = fixture.Time.Now.AddMinutes(6);
        choice.Approve();
        session.Start(SetupAction.Install, true, new OptionalComponents { Speech = [choice] });
        var changeApprovedSelection = () => choice.Selected = false;
        changeApprovedSelection.Should().Throw<InvalidOperationException>();
        fixture.Store.Prepares.Should().Be(0);
        session.Planned(0);
        fixture.Time.Now = fixture.Time.Now.AddMinutes(6);
        session.Applied(nativeFailure ? -1 : 0, false);
        if (!nativeFailure)
        {
            session.Phase.Should().Be(SetupPhase.PreparingOptional);
            await session.PrepareOptionalAsync(TestContext.Current.CancellationToken);
            fixture.Store.Prepares.Should().Be(1);
            fixture.RuntimeAdapter.Checks.Should().Be(1);
            fixture.RuntimeAdapter.Releases.Should().Be(1);
            session.Phase.Should().Be(SetupPhase.Succeeded);
            fixture.AuditLog.Requests.Select(request => request.RequestId).Distinct().Should().ContainSingle();
        }
        else
        {
            fixture.Store.Prepares.Should().Be(0);
            fixture.AuditLog.Events.Should().BeEmpty();
            session.Phase.Should().Be(SetupPhase.Failed);
            session.CanLaunchOnClose.Should().BeFalse();
        }
    }

    [Theory]
    [InlineData("storage")]
    [InlineData("native")]
    [InlineData("consumer")]
    [InlineData("runtime")]
    [InlineData("unknown")]
    [InlineData("revoked")]
    public async Task InstallerApprovalCannotAdoptChangedOrRevokedSpeechStateAndCannotBeReplayed(string change)
    {
        using var listener = Listen();
        var fixture = new SpeechComponentSetupFixture();
        var choice = await SpeechChoiceAsync(fixture);
        choice.Selected = true;
        choice.Approve();
        switch (change)
        {
            case "storage": fixture.Store.State = new(true, true, SpeechComponentOwnership.Managed, "replacement"); break;
            case "native": fixture.RuntimeAdapter.NativeIdentity = "replacement-native"; break;
            case "consumer": fixture.RuntimeAdapter.ConsumerRevision++; break;
            case "runtime": fixture.RuntimeAdapter.ExistingFunctional = SpeechComponentFunctionalEvidence.Verified; break;
            case "unknown": fixture.Store.InspectionFailure = new IOException("Fixture state became unknown."); break;
            case "revoked": fixture.Eligible = false; break;
        }
        var prepare = () => choice.PrepareAsync(fixture.Progress, TestContext.Current.CancellationToken);
        await prepare.Should().ThrowAsync<InvalidOperationException>();
        fixture.Eligible = true;
        fixture.Store.InspectionFailure = null;
        await prepare.Should().ThrowAsync<InvalidOperationException>().WithMessage("*unused*");
        fixture.Store.Prepares.Should().Be(0);
        fixture.RuntimeAdapter.Checks.Should().Be(0);
        fixture.AuditLog.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task DefaultSelectionIsNotApprovalAndPreCancelledApprovalCannotBeReused()
    {
        using var listener = Listen();
        var fixture = new SpeechComponentSetupFixture();
        var choice = await SpeechChoiceAsync(fixture);
        choice.Selected = true;
        var prepare = () => choice.PrepareAsync(fixture.Progress, TestContext.Current.CancellationToken);
        await prepare.Should().ThrowAsync<InvalidOperationException>();
        fixture.Store.Prepares.Should().Be(0);
        choice.Approve();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await FluentActions.Awaiting(() => choice.PrepareAsync(fixture.Progress, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        await prepare.Should().ThrowAsync<InvalidOperationException>();
        fixture.Store.Prepares.Should().Be(0);
        fixture.AuditLog.Events.Should().BeEmpty();
    }

    private static async Task<SpeechComponentInstallChoice> SpeechChoiceAsync(SpeechComponentSetupFixture fixture)
    {
        using var request = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        return (await SpeechComponentInstallChoice.InspectAsync(fixture.Service, () => fixture.Eligible,
            TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;
    }

    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static InstallerSession CreatePending(RecordingEngine engine, RecordingSetup optional, bool restart = false)
    {
        var session = new InstallerSession(engine, optional);
        session.Detected(0, false);
        session.Start(SetupAction.Install, true, new OptionalComponents(Kokoro: true));
        session.Planned(0);
        session.Applied(0, restart);
        return session;
    }

    private sealed class RecordingSetup : IOptionalComponentSetup
    {
        public int Calls { get; private set; }

        public OptionalComponents? Selection { get; private set; }

        public Exception? Failure { get; init; }

        public Task PrepareAsync(OptionalComponents components, IProgress<string> progress,
            CancellationToken cancellationToken)
        {
            Calls++;
            Selection = components;
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is not null)
            {
                throw Failure;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class RecordingCopilot : ICopilotCliSetup
    {
        public int Calls { get; private set; }
        public bool Fails { get; init; }
        public string TaskId => "copilot.cli";
        public string TaskName => "GitHub Copilot CLI";
        public ValueTask<DependencyStatus> ProbeAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException("Optional preparation must use the shared install-and-verify operation.");
        public Task InstallAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            if (Fails) { throw new InvalidOperationException("CLI verification failed."); }
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingEngine : IInstallerEngine
    {
        public int Plans { get; private set; }

        public List<int> Failures { get; } = [];

        public void Plan(SetupAction action, InstallScope scope, bool startAtLogin) => Plans++;

        public void Apply() { }

        public void LogFailure(int status) => Failures.Add(status);
    }

    private sealed class TimingOutSetup : IOptionalComponentSetup
    {
        public Task PrepareAsync(OptionalComponents components, IProgress<string> progress,
            CancellationToken cancellationToken) => throw new OperationCanceledException("Dependency timed out.");
    }
}
