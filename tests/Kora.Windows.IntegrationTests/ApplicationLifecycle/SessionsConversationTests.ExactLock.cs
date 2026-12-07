using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Skills;
using Kora.NativeUxFixture;
using Kora.Tools.SessionControl;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Skills;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(SecurityAuditInitiator.TypedCommand, RequestOrigin.LocalUi, true, true)]
    [InlineData(SecurityAuditInitiator.LocalUser, RequestOrigin.LocalUi, true, true)]
    [InlineData(SecurityAuditInitiator.VoiceCommand, RequestOrigin.ActivatedVoice, true, true)]
    [InlineData(SecurityAuditInitiator.ModelSuggestion, RequestOrigin.LocalUi, true, true)]
    [InlineData(SecurityAuditInitiator.ModelSuggestion, RequestOrigin.ActivatedVoice, true, true)]
    [InlineData(SecurityAuditInitiator.ModelSuggestion, RequestOrigin.ActivatedVoice, true, false)]
    [InlineData(SecurityAuditInitiator.TypedCommand, RequestOrigin.LocalUi, false, false)]
    [InlineData(SecurityAuditInitiator.ModelSuggestion, RequestOrigin.ActivatedVoice, false, false)]
    public async Task EveryLockRouteUsesTheExactScriptGrantAndExistingNativeBroker(
        SecurityAuditInitiator initiator, RequestOrigin origin, bool qualified, bool approve)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            storage.Time.UseFrozenTimers = true;
            await storage.Tasks.InitializeAsync(storage.Token);
            await storage.Store.InitializeAsync(storage.Token);
            // An activated voice request needs voice to be on, as it is when someone actually speaks.
            var voice = origin == RequestOrigin.ActivatedVoice;
            using var native = new NativeUxFixtureSession(storage.Paths.LocalRoot, timeProvider: storage.Time, syntheticVoice: voice);
            await native.InitializeAsync();
            if (voice)
            {
                native.Main.BindVoiceOwnershipGate(static () => true);
                await native.Main.SetVoiceConsentAsync(true);
            }
            await using var composition = new Composition(storage);
            using var questions = new NativeQuestionHost(storage.Store, storage.Time, NullLogger<NativeQuestionViewModel>.Instance);
            questions.BindGate(() => native.Main.CanRevealPrivatePresentation);
            questions.BindAdmissionRevision(() => 1);
            questions.BindPrivateRevision(() => composition.Access.ControlRevision);
            questions.BindCallObservation(() => new(1, CallState.Clear, false, CallAwareSettings.Default));
            var renderer = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance);
            await using var customizations = Kora.Windows.IntegrationTests.ArtifactDiscovery.CustomizationWindowTests.OwnedHost.Create(native);
            var sources = customizations.Controller;
            var owner = new Window();
            owner.Show();
            using var lifecycle = new ApplicationLifecycleController(native.Main, composition.Conversation, native.Queue,
                questions, new(storage.Tasks), renderer, () => owner, storage.Time);
            var platform = new BundledNativePlatform();
            var worker = new BundledNativeWorker();
            var audit = new BundledNativeAudit();
            using var controller = new BundledFixedActionController(native.Main, sources, questions, lifecycle,
                storage.Store, new(storage.Tasks), storage.Authorization,
                qualified ? worker : new WindowsBundledScriptWorker(),
                new(new WindowsFixedSessionEffect(platform), audit, NullLogger<FixedSessionActionBroker>.Instance),
                renderer, () => owner, () => true, () => 1, storage.Time, NullLogger<BundledFixedActionController>.Instance);
            var opened = new TaskCompletionSource<QuestionWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var observe = Window.WindowOpenedEvent.AddClassHandler<QuestionWindow>((window, _) => opened.TrySetResult(window));
            try
            {
                using var original = HostActivity.BeginRoot(HostRequest.Create(origin),
                    HostActivityLayer.Desktop, HostOperation.Request);
                var running = native.Main.ExecuteAsync(native.Main.Commands.Single(command => command.Action == BuiltInAction.LockMachine),
                    initiator);
                var legacyModelDispatch = initiator == SecurityAuditInitiator.ModelSuggestion;
                if (legacyModelDispatch)
                {
                    await running;
                    opened.Task.IsCompleted.Should().BeFalse();
                    native.Main.ResponseTitle.Should().Be("Model request unavailable.");
                    native.Main.ResponseBody.Should().StartWith("Nothing was sent.");
                    native.Main.IsSpeaking.Should().BeFalse();
                }
                else if (qualified)
                {
                    if (await Task.WhenAny(opened.Task, running) == running)
                    {
                        await running;
                        opened.Task.IsCompleted.Should().BeTrue(controller.Status);
                    }
                    var question = await opened.Task.WaitAsync(storage.Token);
                    platform.Requests.Should().BeEmpty();
                    worker.Invocations.Should().BeEmpty();
                    if (approve)
                    {
                        var review = question.FindControl<Button>("ReviewQuestion")!;
                        await BundledButtonEnabled(review, storage.Token, controller);
                        var text = question.FindControl<TextBox>("ExactReview")!;
                        var reviewed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        void Reviewed(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
                        {
                            if (args.Property == TextBox.TextProperty && !string.IsNullOrEmpty(text.Text)) { reviewed.TrySetResult(); }
                        }
                        text.PropertyChanged += Reviewed;
                        try
                        {
                            review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            await reviewed.Task.WaitAsync(storage.Token);
                        }
                        finally { text.PropertyChanged -= Reviewed; }
                        await BundledButtonEnabled(review, storage.Token, controller);
                        question.GetLogicalDescendants().OfType<RadioButton>().Single(item => item.Content is "Once").IsChecked = true;
                        await BundledButtonEnabled(question.FindControl<Button>("SubmitAnswer")!, storage.Token, controller);
                        question.FindControl<Button>("SubmitAnswer")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    else { question.Close(); }
                }
                await running;
                platform.Requests.Should().HaveCount(qualified && approve && !legacyModelDispatch ? 1 : 0);
                worker.Invocations.Should().HaveCount(qualified && approve && !legacyModelDispatch ? 1 : 0);
                if (qualified && approve && !legacyModelDispatch)
                {
                    worker.Invocations[0].Origin.Should().Be(origin);
                    audit.Events.Select(item => item.Outcome)
                        .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Unknown);
                    audit.Events[1].ReasonCode.Should().Be("request-accepted-physical-state-unobserved");
                    controller.Status.Should().Be("Windows accepted the request. Do not repeat it, even if nothing appears to have happened yet; completion is not confirmed.");
                }
                else { audit.Events.Should().BeEmpty(); }
                native.Main.IsResponseInteractionPending.Should().BeFalse();
            }
            finally { owner.Close(); }
        });
    }
}
