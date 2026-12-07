using Avalonia;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Skills;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Skills;
using Kora.Definitions.Skills;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Skills;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Skills.RuntimeSetup;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SkillRuntimeSetupAction = Kora.Application.Skills.SkillReviewCommand.RuntimeOperation;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class BundledRuntimeSetupCardTests
{
    private static readonly string[] RecoveryActions = ["Verify", "Forget registration only"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceCanConfirmTheSameNativePlanOnlyAfterCompleteReadback(bool failedPlayback)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            using var storage = new OwnedStorageFixture();
            using var native = new NativeUxFixtureSession(storage.LocalRoot);
            await native.InitializeAsync();
            var fixture = new BundledRuntimeSetupFixture();
            await using var setup = fixture.Service;
            var (host, window) = Show(native.Main, setup, () => true);
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var approve = Button(window, "Approve exact registration operation");
            approve.PropertyChanged += (_, args) =>
            {
                if (args.Property == Visual.IsVisibleProperty && approve.IsVisible) { ready.TrySetResult(); }
            };
            var nativeReview = window.RunAsync(BundledRuntimeSetupOperation.Prepare);
            await AwaitReviewAsync(ready.Task, nativeReview, window);
            Task Speak(string text, Func<bool> current, CancellationToken token)
            {
                current().Should().BeTrue();
                approve.IsEnabled.Should().BeFalse();
                approve.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                fixture.Saved.Writes.Should().Be(0);
                text.Should().Contain("Prepare").And.Contain(BundledRuntimeSetupFixture.Installation.InventoryDigest);
                if (failedPlayback) { throw new InvalidOperationException("Synthetic interrupted exact readback."); }
                return Task.CompletedTask;
            }
            try
            {
                var confirming = window.ExecuteAsync(SkillRuntimeSetupAction.Confirm, RequestOrigin.ActivatedVoice, () => true, Speak);
                if (failedPlayback)
                {
                    await FluentActions.Awaiting(() => confirming).Should().ThrowAsync<InvalidOperationException>();
                    fixture.Saved.Writes.Should().Be(0);
                }
                else
                {
                    await confirming;
                    fixture.Saved.Value!.Confirmed.Should().BeTrue();
                    fixture.AuditLog.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
                }
                await nativeReview;
            }
            finally { host.Close(); }
        });
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("approve")]
    [InlineData("cancel")]
    [InlineData("decline")]
    [InlineData("stale")]
    [InlineData("readback")]
    public async Task ReadinessRuntimeSetupVoiceReviewRequiresCompleteReadbackAndSeparateCurrentDecision(string decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            using var storage = new OwnedStorageFixture();
            using var native = new NativeUxFixtureSession(storage.LocalRoot);
            await native.InitializeAsync();
            var fixture = new BundledRuntimeSetupFixture();
            await using var setup = fixture.Service;
            var current = true;
            var (host, window) = Show(native.Main, setup, () => current);
            var readbacks = new List<string>();
            Task Speak(string text, Func<bool> eligible, CancellationToken token)
            {
                eligible().Should().BeTrue();
                fixture.Saved.Writes.Should().Be(0);
                readbacks.Add(text);
                if (decision is "readback") { throw new InvalidOperationException("Synthetic forbidden playback."); }
                return Task.CompletedTask;
            }
            try
            {
                var result = await window.ExecuteAsync(SkillRuntimeSetupAction.Prepare, RequestOrigin.ActivatedVoice, () => true, Speak);
                fixture.Saved.Writes.Should().Be(0);
                readbacks.Single().Should().Contain("Prepare").And.Contain("registration only")
                    .And.Contain(BundledRuntimeSetupFixture.Installation.InventoryDigest);
                if (decision is "readback")
                {
                    result.Should().Contain("The PowerShell registration operation could not be confirmed.");
                    await FluentActions.Awaiting(() => window.ExecuteAsync(SkillRuntimeSetupAction.Confirm,
                        RequestOrigin.ActivatedVoice, () => true, Speak)).Should().ThrowAsync<InvalidOperationException>();
                }
                else if (decision is "approve" or "decline")
                {
                    var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var status = window.GetVisualDescendants().OfType<TextBlock>().Single(block =>
                        block.Text?.StartsWith("Check the details", StringComparison.Ordinal) == true);
                    status.PropertyChanged += (_, args) =>
                    {
                        if (args.Property == TextBlock.TextProperty && status.Text?.StartsWith("Prepared.", StringComparison.Ordinal) == true)
                        { completed.TrySetResult(); }
                    };
                    Button(window, decision is "approve" ? "Approve exact registration operation" : "Decline")
                        .RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                    if (decision is "approve")
                    {
                        await completed.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
                        fixture.Saved.Value!.Confirmed.Should().BeTrue();
                        fixture.AuditLog.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
                    }
                    await window.ExecuteAsync(SkillRuntimeSetupAction.Cancel, RequestOrigin.ActivatedVoice, () => true, Speak);
                }
                else
                {
                    if (decision is "stale") { fixture.Current = false; current = false; }
                    if (decision is "stale")
                    {
                        await FluentActions.Awaiting(() => window.ExecuteAsync(SkillRuntimeSetupAction.Confirm,
                            RequestOrigin.ActivatedVoice, () => true, Speak)).Should().ThrowAsync<UnauthorizedAccessException>();
                        host.Close();
                    }
                    else
                    {
                        await window.ExecuteAsync(decision is "cancel" ? SkillRuntimeSetupAction.Cancel : SkillRuntimeSetupAction.Confirm,
                            RequestOrigin.ActivatedVoice, () => true, Speak);
                    }
                }
                if (decision is "confirm")
                {
                    fixture.Saved.Value!.Confirmed.Should().BeTrue();
                    fixture.AuditLog.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
                    await FluentActions.Awaiting(() => window.ExecuteAsync(SkillRuntimeSetupAction.Confirm,
                        RequestOrigin.ActivatedVoice, () => true, Speak)).Should().ThrowAsync<InvalidOperationException>();
                }
                else if (decision is not "approve") { fixture.Saved.Writes.Should().Be(0); }
            }
            finally { host.Close(); }
            window.IsCurrent.Should().BeFalse();
        });
    }

    [Fact]
    public async Task VoiceCancellationJoinsIgnoringInspectionBeforeReleasingTheRuntimeSetupOwner()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            using var storage = new OwnedStorageFixture();
            using var native = new NativeUxFixtureSession(storage.LocalRoot);
            await native.InitializeAsync();
            var fixture = new BundledRuntimeSetupFixture();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Native.Hold = () => release.Task;
            await using var setup = fixture.Service;
            var (host, window) = Show(native.Main, setup, () => true);
            static Task Speak(string text, Func<bool> current, CancellationToken token) =>
                throw new InvalidOperationException("A cancelled inspection must not speak.");
            var work = window.ExecuteAsync(SkillRuntimeSetupAction.Inspect, RequestOrigin.ActivatedVoice, () => true, Speak);
            await fixture.Native.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
            var cancelling = window.ExecuteAsync(SkillRuntimeSetupAction.Cancel, RequestOrigin.ActivatedVoice, () => true, Speak);
            cancelling.IsCompleted.Should().BeFalse();
            await FluentActions.Awaiting(() => setup.InspectAsync(CancellationToken.None)).Should().ThrowAsync<InvalidOperationException>();
            release.SetResult();
            await work;
            (await cancelling).Should().Contain("PowerShell setup was cancelled and its file access has finished.")
                .And.Contain("No runtime was run.");
            fixture.Saved.Writes.Should().Be(0);
            host.Close();
        });
    }
    [Fact]
    public async Task Readiness_card_native_review_prepare_restart_verify_and_forget_use_production_owner_and_audit()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            using var storage = new OwnedStorageFixture();
            using var native = new NativeUxFixtureSession(storage.LocalRoot);
            await native.InitializeAsync();
            native.Main.CanRevealPrivatePresentation.Should().BeTrue();
            native.Main.IsSkillReviewCallEligible.Should().BeTrue();
            var runtimeRoot = Path.Combine(storage.LocalRoot, "Runtime");
            Directory.CreateDirectory(runtimeRoot);
            WindowsBundledRuntimeInventoryTests.Populate(runtimeRoot);
            var inspector = new WindowsBundledRuntimeInstallationInspector(runtimeRoot, new WindowsBundledRuntimeInventoryTests.Metadata());
            var preferences = new LocalBundledRuntimeRegistrationPreferences(storage);
            await using var setup = new WindowsBundledRuntimeSetup(preferences, inspector, native.Audit,
                NullLogger<WindowsBundledRuntimeSetup>.Instance, TimeProvider.System);
            var services = new ServiceCollection();
            BundledRuntimeSetupComposition.Configure(services);
            services.AddSingleton(setup);
            await using var provider = services.BuildServiceProvider();
            var worker = provider.GetRequiredService<IBundledScriptWorker>();
            worker.Should().BeSameAs(setup.CreateWorker());
            var (host, window) = Show(native.Main, setup, () => true);
            try
            {
                await Execute(window, "Inspect installed runtime");
                preferences.Load().Should().BeNull();
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var approve = Button(window, "Approve exact registration operation");
                approve.PropertyChanged += (_, args) =>
                {
                    if (args.Property == Visual.IsVisibleProperty && approve.IsVisible) { ready.TrySetResult(); }
                };
                var preparing = Execute(window, "Prepare");
                await AwaitReviewAsync(ready.Task, preparing, window);
                window.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Contain("Synthetic bundled notices")
                    .And.Contain("Modules\\shared.dll").And.Contain("Download: 0 bytes");
                preferences.Load().Should().BeNull();
                approve.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                await preparing;
                setup.Description.Should().StartWith("Prepared.");
                preferences.LoadPending().Should().BeNull();
                worker.QualifiedImplementationDigest.Should().NotBeNullOrWhiteSpace();
                await using var restarted = new WindowsBundledRuntimeSetup(
                    new LocalBundledRuntimeRegistrationPreferences(storage), inspector, native.Audit,
                    NullLogger<WindowsBundledRuntimeSetup>.Instance, TimeProvider.System);
                (await restarted.InspectAsync(CancellationToken.None)).Preparation.Should().Be(BundledRuntimePreparation.Prepared);
                foreach (var action in RecoveryActions)
                {
                    ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    var applying = Execute(window, action);
                    await AwaitReviewAsync(ready.Task, applying, window);
                    approve.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                    await applying;
                }
                preferences.Load().Should().BeNull();
                preferences.LoadPending().Should().BeNull();
                worker.QualifiedImplementationDigest.Should().BeNull();
                Directory.GetFiles(runtimeRoot, "*", SearchOption.AllDirectories).Should().HaveCount(12);
                worker.IsQuiescent.Should().BeTrue();
            }
            finally { host.Close(); }
        });
    }

    [Fact]
    public async Task Closing_Settings_clears_the_card_and_retains_the_owner_until_ignoring_inspection_joins()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            using var storage = new OwnedStorageFixture();
            using var native = new NativeUxFixtureSession(storage.LocalRoot);
            await native.InitializeAsync();
            native.Main.CanRevealPrivatePresentation.Should().BeTrue();
            native.Main.IsSkillReviewCallEligible.Should().BeTrue();
            var fixture = new BundledRuntimeSetupFixture();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Native.Hold = () => release.Task;
            await using var setup = fixture.Service;
            var (host, window) = Show(native.Main, setup, () => true);
            var work = Execute(window, "Inspect installed runtime");
            await fixture.Native.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            host.Close();
            window.IsCurrent.Should().BeFalse();
            work.IsCompleted.Should().BeFalse();
            window.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().BeEmpty();
            await FluentActions.Awaiting(() => setup.InspectAsync(CancellationToken.None)).Should().ThrowAsync<InvalidOperationException>();
            release.TrySetResult();
            await work;
            fixture.Saved.Writes.Should().Be(0);
        });
    }

    private static (Window Host, BundledRuntimeSetupCard Card) Show(Kora.Application.ViewModels.MainViewModel main,
        WindowsBundledRuntimeSetup setup, Func<bool> current)
    {
        var card = new BundledRuntimeSetupCard(main, setup, current);
        var host = new Window { Content = card };
        host.Closed += (_, _) => card.Dispose();
        host.Show();
        return (host, card);
    }

    private static Button Button(Control window, string label) =>
        window.GetVisualDescendants().OfType<Button>().Single(button => string.Equals(button.Content as string, label, StringComparison.Ordinal));

    private static Task Execute(BundledRuntimeSetupCard card, string label) => card.RunAsync(label switch
    {
        "Prepare" => BundledRuntimeSetupOperation.Prepare,
        "Verify" => BundledRuntimeSetupOperation.Verify,
        "Forget registration only" => BundledRuntimeSetupOperation.Forget,
        _ => null,
    });

    private static async Task AwaitReviewAsync(Task ready, Task operation, Control window)
    {
        await Task.WhenAny(ready, operation).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        if (operation.IsCompleted) { await operation; }
        ready.IsCompleted.Should().BeTrue("the actual native review must be presented; status: {0}",
            string.Join('\n', window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text)));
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
}
