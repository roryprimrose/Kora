using AwesomeAssertions;

using Kora.Application.Configuration.RegisteredSettings;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.UnitTests.Interaction;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("active")]
    [InlineData("completion-only")]
    [InlineData("no-input")]
    [InlineData("away")]
    [InlineData("lost-foreground")]
    [InlineData("pending-question")]
    [InlineData("output-change")]
    [InlineData("visual-only")]
    [InlineData("locked")]
    public async Task FreshScheduledNotificationNeedsPrivateActivityAndCannotOpenCaptureOrReplay(string scenario)
    {
        var f = await Fixture.CreateInitializedAsync();
        using var source = new LocalEventBrokerTests.Fixture();
        await using var broker = source.Create();
        var store = BindSessions(f);
        var target = store.Session;
        source.Session = target.Authority.SessionId;
        f.ViewModel.BindLocalEvents(broker);
        if (f.ViewModel.IsVoiceEnabled) { await f.ViewModel.ToggleListeningCommand.ExecuteAsync(); }
        await f.ViewModel.ToggleListeningCommand.ExecuteAsync();
        f.ViewModel.PublishForegroundConversationTarget(new(target, () => true));
        using (var root = HostActivity.BeginRoot(new(new(Guid.NewGuid()), source.Session, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Policy))
        {
            await f.ViewModel.ChangeCompletionNoticesNativeAsync(source.Session, target.Authority.Generation,
                true, () => true, source.Token, readNotifications: !string.Equals(scenario, "completion-only", StringComparison.Ordinal));
        }
        var foreground = true;
        if (!string.Equals(scenario, "no-input", StringComparison.Ordinal)) { f.ViewModel.ObservePrivateSessionInput(() => foreground); }
        if (string.Equals(scenario, "away", StringComparison.Ordinal)) { source.Time.Now = source.Time.Now.AddSeconds(30); }
        if (string.Equals(scenario, "lost-foreground", StringComparison.Ordinal)) { f.Dispatcher.BeforeInvoke = () => foreground = false; }
        if (string.Equals(scenario, "pending-question", StringComparison.Ordinal)) { f.ViewModel.BindResponseReadDecisionGate(static () => false); }
        if (string.Equals(scenario, "output-change", StringComparison.Ordinal))
        { f.Dispatcher.BeforeInvoke = () => f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (string.Equals(scenario, "visual-only", StringComparison.Ordinal)) { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (string.Equals(scenario, "locked", StringComparison.Ordinal))
        {
            PublishVoiceSession(f, Kora.Core.Platform.WindowsSessionState.Locked);
            await f.ViewModel.PrivacyClosureTask;
        }
        var before = f.TextToSpeech.SpeakCalls;
        var capture = f.Voice.StartCalls;
        f.WindowActions.Clear();
        var request = HostRequest.Create(RequestOrigin.Scheduled);
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            store.RecordNotification(new(request, new(1), source.Time.Now, "Leave for the train."));
            await f.Dispatcher.LastInvocation;
        }
        foreground = true;
        f.ViewModel.ObservePrivateSessionInput(() => foreground);
        f.TextToSpeech.SpeakCalls.Should().Be(before + (string.Equals(scenario, "active", StringComparison.Ordinal) ? 1 : 0));
        if (string.Equals(scenario, "active", StringComparison.Ordinal)) { f.TextToSpeech.SpokenText.Should().Be("AI notification: Leave for the train."); }
        f.Voice.StartCalls.Should().Be(capture);
        f.WindowActions.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    private sealed partial class SessionCommandStore : ISessionNoticeSource
    {
        public event Action<FreshSessionNotice>? NoticeRecorded;
        private FreshSessionNotice? recorded;
        internal void RecordNotification(FreshSessionNotice item)
        {
            recorded = item;
            NoticeRecorded?.Invoke(item);
        }

        public Task StartNoticeSpeechAsync(FreshSessionNotice notice, Func<bool> admitted, Action start, CancellationToken token)
        {
            if (recorded != notice || !admitted()) { throw new OperationCanceledException(token); }
            start();
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task CompletionNoticeMissingCompositionIsHonestlyUnavailableAndCannotSpeak()
    {
        var f = await Fixture.CreateInitializedAsync();
        f.ViewModel.CompletionNoticeStatus.Should().Contain("Off").And.Contain("NotRequested");
        f.ViewModel.CanEnableCompletionNotices.Should().BeFalse();
        f.ViewModel.RetireCompletionNotices();
        await f.ViewModel.DeliverCompletionNoticesAsync(new([], 0, LocalEventReason.Eligible), () => true, TestContext.Current.CancellationToken);
        var unavailable = () => f.ViewModel.ChangeCompletionNoticesNativeAsync(new(Guid.NewGuid()), new(1), true,
            () => true, TestContext.Current.CancellationToken);
        await unavailable.Should().ThrowAsync<InvalidOperationException>();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("session")]
    [InlineData("generation")]
    [InlineData("inactive")]
    [InlineData("stale")]
    [InlineData("output")]
    [InlineData("text-only")]
    [InlineData("other-speech")]
    [InlineData("prompt")]
    [InlineData("request-review")]
    public async Task CompletionNoticeNativeReviewRejectsUnavailableOrMisboundVoiceTargets(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        using var source = new LocalEventBrokerTests.Fixture();
        await using var broker = source.Create();
        var target = change is "request-review" ? BindRequestCommands(f).Session : BindSessions(f).Session;
        source.Session = target.Authority.SessionId;
        f.ViewModel.BindLocalEvents(broker);
        var duplicate = () => f.ViewModel.BindLocalEvents(broker);
        duplicate.Should().Throw<InvalidOperationException>();
        if (f.ViewModel.IsVoiceEnabled) { await f.ViewModel.ToggleListeningCommand.ExecuteAsync(); }
        await f.ViewModel.ToggleListeningCommand.ExecuteAsync();
        f.ViewModel.PublishForegroundConversationTarget(new(change is "inactive"
            ? target with { Authority = target.Authority with { IsActive = false } } : target, () => change is not "stale"));
        if (change is "output")
        {
            f.TextToSpeech.OutputDevices = [];
            f.TextToSpeech.DefaultOutputDeviceId = null;
            await f.ViewModel.DetectMicrophonesAsync();
        }
        if (change is "text-only") { f.ViewModel.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (change is "other-speech")
        {
            f.TextToSpeech.ReturnWhileSpeaking = true;
            await f.TextToSpeech.SpeakAsync("unrelated", f.TextToSpeech.Voices[0], f.TextToSpeech.OutputDevices[0], source.Token);
        }
        if (change is "prompt") { await f.RunAsync("Kora, shut down the computer"); }
        if (change is "request-review") { await f.RunAsync("ask this conversation original unsent request"); }
        if (change is not ("session" or "generation")) { f.ViewModel.CanEnableCompletionNotices.Should().BeFalse(); }
        using var root = HostActivity.BeginRoot(new(new(Guid.NewGuid()), source.Session, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Policy);
        var denied = () => f.ViewModel.ChangeCompletionNoticesNativeAsync(
            change is "session" ? new(Guid.NewGuid()) : source.Session,
            change is "generation" ? new(2) : target.Authority.Generation, true, () => true, source.Token);
        await denied.Should().ThrowAsync<InvalidOperationException>();
        f.TextToSpeech.InvalidateOutput();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("question")]
    [InlineData("exit")]
    public async Task CompletionNoticeBoundOwnerJoinsTheExistingPrivacyQuestionAndShutdownLifecycles(string change)
    {
        var f = await ReplyHostAsync();
        using var source = new LocalEventBrokerTests.Fixture();
        await using var broker = source.Create();
        f.ViewModel.BindLocalEvents(broker);
        if (change is "lock")
        {
            PublishVoiceSession(f, Kora.Core.Platform.WindowsSessionState.Locked);
            await f.ViewModel.PrivacyClosureTask;
        }
        if (change is "question")
        {
            using var host = new InteractionFixture();
            await using var replies = f.ViewModel.BindQuestionVoiceReplies(host.Questions, host.Time,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<HostQuestionVoiceReplyService>.Instance)!;
            await host.QuestionAsync();
        }
        if (change is "exit") { await f.ViewModel.ExitAsync(); }
        f.ViewModel.CompletionNoticeStatus.Should().Contain("Off");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletionNoticeConsentRequiresExplicitRunActivationNotRestoredReadiness(bool explicitActivation)
    {
        var f = await Fixture.CreateInitializedAsync();
        using var source = new LocalEventBrokerTests.Fixture();
        await using var broker = source.Create();
        var target = BindSessions(f).Session;
        source.Session = target.Authority.SessionId;
        f.ViewModel.BindLocalEvents(broker);
        f.ViewModel.CompletionNoticeDisclosure.Should().Contain("Off by default").And.Contain("independent");
        f.ViewModel.CompletionNoticeStatus.Should().Contain("Off");
        f.ViewModel.PublishForegroundConversationTarget(new(target, () => true));
        if (explicitActivation)
        {
            if (f.ViewModel.IsVoiceEnabled) { await f.ViewModel.ToggleListeningCommand.ExecuteAsync(); }
            await f.ViewModel.ToggleListeningCommand.ExecuteAsync();
        }
        using var root = HostActivity.BeginRoot(new(new(Guid.NewGuid()), source.Session, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Policy);
        var enable = () => f.ViewModel.ChangeCompletionNoticesNativeAsync(source.Session, target.Authority.Generation, true, () => true, source.Token);
        if (explicitActivation)
        {
            f.ViewModel.CanEnableCompletionNotices.Should().BeTrue();
            await enable();
            f.ViewModel.CompletionNoticeStatus.Should().Contain("On");
            await f.ViewModel.ToggleListeningCommand.ExecuteAsync();
            f.ViewModel.CompletionNoticeStatus.Should().Contain("Off");
        }
        else
        {
            f.ViewModel.CanEnableCompletionNotices.Should().BeFalse();
            await enable.Should().ThrowAsync<InvalidOperationException>();
        }
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("success")]
    [InlineData("off")]
    [InlineData("no-target")]
    [InlineData("no-native")]
    [InlineData("input-race")]
    [InlineData("owner")]
    [InlineData("call-cycle")]
    [InlineData("settings-undo")]
    [InlineData("settings-undo-off")]
    public async Task ActualMainHostDeliversOnlyConsentedCurrentGapAndNeverOpensAWindow(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        using var source = new LocalEventBrokerTests.Fixture();
        await using var broker = source.Create();
        var target = BindSessions(f).Session;
        source.Session = target.Authority.SessionId;
        var item = source.Event(LocalEventType.Completed);
        source.Events = [item with { Source = LocalEventSource.ConversationTask, QueueReason = null,
            Id = LocalEvent.Identity(LocalEventSource.ConversationTask, source.Session.Value, item.SubjectId),
            SourceRevision = 3, RelatedRevision = 3 }];
        f.ViewModel.BindLocalEvents(broker);
        if (f.ViewModel.IsVoiceEnabled) { await f.ViewModel.ToggleListeningCommand.ExecuteAsync(); }
        await f.ViewModel.ToggleListeningCommand.ExecuteAsync();
        f.ViewModel.PublishForegroundConversationTarget(new(target, () => true));
        using (var root = HostActivity.BeginRoot(new(new(Guid.NewGuid()), source.Session, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Policy))
        {
            await f.ViewModel.ChangeCompletionNoticesNativeAsync(source.Session, target.Authority.Generation,
                true, () => true, source.Token);
        }
        var fresh = source.Event(LocalEventType.Completed);
        source.Events = [fresh with { Source = LocalEventSource.ConversationTask, QueueReason = null,
            Id = LocalEvent.Identity(LocalEventSource.ConversationTask, source.Session.Value, fresh.SubjectId),
            SourceRevision = 3, RelatedRevision = 3 }];
        var snapshot = await source.Observe(broker);
        var before = f.TextToSpeech.SpeakCalls;
        f.WindowActions.Clear();
        if (change is "off" or "settings-undo-off") { f.ViewModel.RetireCompletionNotices(); }
        if (change is "no-target") { f.ViewModel.PublishForegroundConversationTarget(null); }
        if (change is "owner") { f.ViewModel.BindVoiceOwnershipGate(() => false); }
        if (change is "call-cycle")
        {
            f.CallState.SetState(Kora.Core.Communication.CallState.Active);
            await f.ViewModel.CallClosureTask;
            f.CallState.SetState(Kora.Core.Communication.CallState.Clear);
            await f.ViewModel.CallClosureTask;
            f.ViewModel.CompletionNoticeStatus.Should().Contain("Off");
            f.WindowActions.Clear();
        }
        if (change is "input-race") { f.TextToSpeech.BeforeSpeak = () => f.ViewModel.CommandText = "new unsent input"; }
        await f.ViewModel.DeliverCompletionNoticesAsync(snapshot, () => change is not "no-native", source.Token);
        if (change is "success" or "settings-undo")
        {
            f.TextToSpeech.SpeakCalls.Should().Be(before + 1);
            f.TextToSpeech.SpokenText.Should().Be(ConversationCompletionVoiceNotices.Statement);
            f.ViewModel.CompletionNoticeStatus.Should().Contain("Completed");
        }
        else if (change is not "input-race") { f.TextToSpeech.SpeakCalls.Should().Be(before); }
        else { f.ViewModel.CompletionNoticeStatus.Should().NotContain("outcome: Completed"); }
        f.WindowActions.Should().BeEmpty();
        if (change is "settings-undo" or "settings-undo-off")
        {
            f.ViewModel.ThemeMode = Kora.Core.Configuration.ApplicationThemeMode.Dark;
            await f.ViewModel.AppearanceUpdate;
            Task Undo(RegisteredSettingSuggestionOperation operation) =>
                HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => f.ViewModel.ExecuteSettingsUndoAsync(operation,
                    SecurityAuditInitiator.LocalUser, source.Token, static () => true));
            await Undo(RegisteredSettingSuggestionOperation.Review);
            f.ViewModel.CanConfirmSettingsUndo.Should().BeTrue();
            await Undo(RegisteredSettingSuggestionOperation.Confirm);
            f.ViewModel.SettingsUndoDescription.Should().Contain("undone by a new audited write");
            f.TextToSpeech.SpeakCalls.Should().Be(before + (change is "settings-undo" ? 1 : 0));
        }
        await f.ViewModel.DeliverCompletionNoticesAsync(snapshot, () => true, source.Token);
        f.TextToSpeech.SpeakCalls.Should().BeLessThanOrEqualTo(before + 1);
        if (change is "settings-undo-off")
        {
            f.TextToSpeech.SpeakCalls.Should().Be(before);
            f.ViewModel.CompletionNoticeStatus.Should().Contain("Off");
        }
        await f.ViewModel.DisposeAsync();
        f.ViewModel.CompletionNoticeStatus.Should().Contain("Off");
        f.ViewModel.CanReviewSettingsUndo.Should().BeFalse();
        f.ViewModel.CanConfirmSettingsUndo.Should().BeFalse();
    }
}