using AwesomeAssertions;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Storage;
using Kora.Core.Interaction;
using Kora.Core.Authorization;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private const string PendingNavigation = "open pending question aaaaaaaa-1111-2222-3333-444444444444 bbbbbbbb-1111-2222-3333-444444444444";

    [Theory]
    [InlineData("reentry")]
    [InlineData("list-speech-failure")]
    [InlineData("list-retirement")]
    public async Task SelectedPendingQuestionJoinsReadbackAndRetiresConcurrentOrFailedLists(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var inner = BindSessions(f);
        var current = true;
        SelectWorkConversation(f, inner, () => current);
        var store = new SelectedQuestionWorkStore(inner);
        store.SetQuestions(2);
        model.BindSessionCommands(new(store, new(f.HostStore), inner, NullLogger<SessionWorkspaceService>.Instance));
        var native = new PendingNavigationFake();
        model.BindPendingQuestionNavigation(native);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (boundary is "reentry")
        {
            store.BeforeReadAsync = () => { entered.TrySetResult(); return release.Task; };
        }
        else
        {
            store.BeforeRead = () =>
            {
                if (boundary is "list-speech-failure") { f.TextToSpeech.SpeakException = new IOException("Synthetic readback failure"); }
                else
                {
                    model.PropertyChanged += (_, args) =>
                    {
                        if (args.PropertyName is nameof(model.IsSpeaking) && !model.IsSpeaking) { current = false; }
                    };
                }
            };
        }
        var first = f.RaiseActivatedTranscriptAsync("Kora, open pending question selected", 1);
        if (boundary is "reentry")
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            try { await f.RunAsync("open pending question selected"); }
            finally { release.TrySetResult(); }
        }
        await first;
        native.FocusCalls.Should().Be(0);
        model.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");
        await f.RaiseActivatedTranscriptAsync("Kora, open pending question 1", 2);
        native.FocusCalls.Should().Be(0);
        f.Audit.Events.Where(item => item.ActionId is "pending.question.list")
            .Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public async Task SelectedPendingQuestionOpensOnlyTheReadBackSnapshotWithoutSpeakingContents(bool voice, int count)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var inner = BindSessions(f);
        inner.Session = SelectedDispositionRow();
        SelectWorkConversation(f, inner);
        var store = new SelectedQuestionWorkStore(inner);
        store.SetQuestions(count);
        model.BindSessionCommands(new(store, new(f.HostStore), inner, NullLogger<SessionWorkspaceService>.Instance));
        var native = new PendingNavigationFake();
        model.BindPendingQuestionNavigation(native);
        async Task Run(string suffix)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, open pending question " + suffix, 1); }
            else { await f.RunAsync("open pending question " + suffix); }
        }
        await Run("selected");
        if (count > 1)
        {
            native.FocusCalls.Should().Be(0);
            model.PendingQuestionNavigationStatus.Should().Contain("Question 1. Question 2.");
            await Run("2");
        }
        native.FocusCalls.Should().Be(1, model.PendingQuestionNavigationStatus);
        native.Session.Should().Be(inner.Session.Authority.SessionId.Value);
        native.Task.Should().Be(store.Work.PendingQuestions[count - 1].Key.Request.TaskId.Value);
        model.PendingQuestionNavigationStatus.Should().StartWith("Exact pending question focused.");
        if (voice)
        {
            f.TextToSpeech.SpokenText.Should().StartWith("Selected conversation: Project conversation.")
                .And.Contain("Question contents are not spoken.").And.NotContain("waiting");
        }
        f.Audit.Events.Where(item => item.ActionId is "pending.question.focus").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Where(item => item.ActionId is "pending.question.focus")
            .Should().OnlyContain(item => item.Initiator ==
                (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unbound-store")]
    [InlineData("no-questions")]
    [InlineData("omitted")]
    [InlineData("wrong-session")]
    [InlineData("expired")]
    [InlineData("wrong-generation")]
    [InlineData("answered")]
    [InlineData("no-presenter")]
    [InlineData("no-focus")]
    [InlineData("no-ack")]
    [InlineData("native-error")]
    [InlineData("speech")]
    [InlineData("selection-during-speech")]
    [InlineData("selection-before-dispatch")]
    [InlineData("selection-during-read")]
    [InlineData("changed-at-final-read")]
    [InlineData("wrong-task-question")]
    [InlineData("no-task")]
    [InlineData("no-task-question")]
    [InlineData("answered-task-question")]
    public async Task SelectedPendingQuestionRefusesIncompleteOrChangedAuthorityWithoutAnswering(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var inner = BindSessions(f);
        inner.Session = SelectedDispositionRow();
        var current = true;
        model.BindEvidenceVoiceSelection(() => boundary is "missing" ? null : new(inner.Session, () => current));
        var store = new SelectedQuestionWorkStore(inner) { TaskBoundary = boundary };
        store.SetQuestions(boundary is "no-questions" ? 0 : 1);
        if (boundary is "omitted") { store.Work = store.Work with { OmittedQuestions = 1 }; }
        if (boundary is "expired" or "answered" or "wrong-generation")
        {
            store.Work = store.Work with { PendingQuestions = [store.Work.PendingQuestions[0] with
            {
                ExpiresAt = boundary is "expired" ? DateTimeOffset.UnixEpoch : DateTimeOffset.UtcNow.AddMinutes(5),
                Status = boundary is "answered" ? QuestionStatus.Answered : QuestionStatus.Pending,
                Generation = new(boundary is "wrong-generation" ? 99 : inner.Session.Authority.Generation.Value),
            }] };
        }
        if (boundary is "wrong-session") { store.Work = store.Work with { Session = inner.Session with { Metadata = null } }; }
        if (boundary is not "unbound-store")
        { model.BindSessionCommands(new(store, new(f.HostStore), inner, NullLogger<SessionWorkspaceService>.Instance)); }
        var native = new PendingNavigationFake
        {
            Available = boundary is not "no-focus",
            Acknowledge = boundary is not "no-ack",
            Failure = boundary is "native-error" ? new IOException("Synthetic focus failure") : null,
        };
        if (boundary is not "no-presenter") { model.BindPendingQuestionNavigation(native); }
        if (boundary is "speech") { model.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "selection-during-speech") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (boundary is "selection-before-dispatch") { f.Dispatcher.BeforeInvoke = () => current = false; }
        store.BeforeRead = () =>
        {
            if (boundary is "selection-during-read") { current = false; }
            if (boundary is "changed-at-final-read" && store.Reads == 3)
            { store.Work = store.Work with { PendingQuestions = [] }; }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, open pending question selected", 1);
        model.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");
        native.FocusCalls.Should().Be(boundary is "no-ack" or "native-error" ? 1 : 0);
        f.Audit.Events.Where(item => item.ActionId is "pending.question.focus")
            .Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("list")]
    [InlineData("origin")]
    [InlineData("presenter")]
    [InlineData("number")]
    [InlineData("no-list")]
    public async Task NumberedPendingQuestionNeverAdoptsAReplacementListOrSelection(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var inner = BindSessions(f);
        var current = true;
        SelectWorkConversation(f, inner, () => current);
        var store = new SelectedQuestionWorkStore(inner);
        store.SetQuestions(2);
        model.BindSessionCommands(new(store, new(f.HostStore), inner, NullLogger<SessionWorkspaceService>.Instance));
        var native = new PendingNavigationFake();
        model.BindPendingQuestionNavigation(native);
        if (boundary is not "no-list")
        { await f.RaiseActivatedTranscriptAsync("Kora, open pending question selected", 1); }
        if (boundary is "selection") { current = false; }
        if (boundary is "list") { store.SetQuestions(2); }
        if (boundary is "presenter") { model.BindPendingQuestionNavigation(native); }
        var number = boundary is "number" ? "3" : "1";
        if (boundary is "origin") { await f.RunAsync("open pending question " + number); }
        else { await f.RaiseActivatedTranscriptAsync("Kora, open pending question " + number, 2); }
        native.FocusCalls.Should().Be(0);
        model.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");
    }

    private sealed class SelectedQuestionWorkStore(SessionCommandStore inner) : ISessionWorkspaceStore, ISessionWorkStore
    {
        internal SessionWorkSnapshot Work { get; set; } = new(inner.Session, inner.ControlRevision, DateTimeOffset.UtcNow,
            new(inner.Session.Authority.SessionId, inner.Session.Authority.Generation, 1, []), 0, 10, 1, [], 0, [], 0, [], 0);
        internal Action? BeforeRead { get; set; }
        internal int Reads { get; private set; }
        internal string? TaskBoundary { get; init; }
        internal Func<Task>? BeforeReadAsync { get; set; }
        internal void SetQuestions(int count)
        {
            Work = Work with { PendingQuestions = [.. Enumerable.Range(0, count).Select(_ => new SessionWorkQuestion(
                new(new(new(Guid.NewGuid()), inner.Session.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
                    new(Guid.NewGuid()), new(1)), inner.Session.Authority.Generation, QuestionStatus.Pending,
                LocalVersionWait.CreateSpec().Kind, null, DateTimeOffset.UtcNow.AddMinutes(5)))] };
        }
        public async ValueTask<SessionWorkSnapshot> ReadWorkAsync(HostId<SessionIdentity> session, long revision,
            SessionQueueLimits limits, CancellationToken token)
        {
            Reads++;
            BeforeRead?.Invoke();
            if (BeforeReadAsync is not null) { await BeforeReadAsync(); }
            return Work;
        }
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken token)
        {
            var row = Work.PendingQuestions.Single(item => item.Key.Request.TaskId == task);
            if (TaskBoundary is "no-task") { return ValueTask.FromResult<HostTaskObservation?>(null); }
            return ValueTask.FromResult<HostTaskObservation?>(new(new(row.Key.Request, new(1), HostTaskState.IntentRecorded),
                row.Generation, LocalVersionWait.Source, true, TaskBoundary is "no-task-question" ? null : new(new(row.Key.Request,
                    TaskBoundary is "wrong-task-question" ? new(Guid.NewGuid()) : row.Key.QuestionId, row.Key.Revision),
                    LocalVersionWait.CreateSpec(), row.Generation, row.ExpiresAt,
                    TaskBoundary is "answered-task-question" ? QuestionStatus.Answered : QuestionStatus.Pending)));
        }
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken token) => inner.ReadMetadataAsync(session, token);
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session, HostRevision generation, long revision, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision generation, long revision, SessionName name, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision generation, bool active, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData("pending question help")]
    [InlineData("open pending question")]
    [InlineData("open pending question invalid invalid")]
    public async Task PendingQuestionHelpAndMalformedCommandsDoNotReadThePresenterOrAnswer(string text)
    {
        var f = new Fixture();
        await using var details = new PendingDetailsQuestion(f);
        f.Probe.Status = new("local.inference", "Local", Kora.Core.Dependencies.DependencyReadiness.Ready, "Ready");
        await f.ViewModel.InitializeAsync();
        await details.PresentAsync();
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        var native = new PendingNavigationFake();
        f.ViewModel.BindPendingQuestionNavigation(native);
        await f.RunAsync(text);
        var queued = typeof(Kora.Application.ViewModels.MainViewModel).GetMethod("ExecutePendingQuestionCommand",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        await (Task)queued.Invoke(f.ViewModel,
            [PendingQuestionCommand.Parse(text, f.ViewModel.AssistantName), text,
                Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand, null, null])!;
        native.Captures.Should().Be(0);
        f.ViewModel.PendingQuestionNavigationStatus.Should().Be(PendingQuestionCommand.Help);
        f.ViewModel.HasDetailsQuestion.Should().BeTrue();
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.Transcript.Should().Contain("No other request was submitted.");
    }

    [Fact]
    public async Task PendingQuestionNavigationFocusesOnlyCapturedTargetAndPreservesResponsesAndComposer()
    {
        var f = await Fixture.CreateInitializedAsync();
        var native = new PendingNavigationFake();
        f.ViewModel.BindPendingQuestionNavigation(native);
        var title = f.ViewModel.ResponseTitle;
        var body = f.ViewModel.ResponseBody;
        var transcript = f.ViewModel.Transcript;
        await f.RunAsync(PendingNavigation);
        native.FocusCalls.Should().Be(1);
        native.Admission!().Should().BeFalse();
        native.Session.Should().Be(Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444"));
        native.Task.Should().Be(Guid.Parse("bbbbbbbb-1111-2222-3333-444444444444"));
        f.ViewModel.PendingQuestionNavigationStatus.Should().StartWith("Exact pending question focused.");
        f.ViewModel.CommandText.Should().Be(PendingNavigation);
        f.ViewModel.ResponseTitle.Should().Be(title);
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.Transcript.Should().Be(transcript);

        f.HostStore.Records.Should().BeEmpty();
        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("no-target")]
    [InlineData("no-ack")]
    [InlineData("native-error")]
    [InlineData("capture-error")]
    [InlineData("dispatcher-error")]
    [InlineData("private")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("edit")]
    [InlineData("rebind")]
    [InlineData("dispose")]
    public async Task PendingQuestionNavigationFailsClosedWithoutReplacingGenericResponse(string loss)
    {
        var f = await Fixture.CreateInitializedAsync();
        long owner = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        var native = new PendingNavigationFake
        {
            Available = !string.Equals(loss, "no-target", StringComparison.Ordinal),
            Acknowledge = !string.Equals(loss, "no-ack", StringComparison.Ordinal),
            Failure = string.Equals(loss, "native-error", StringComparison.Ordinal) ? new IOException("unavailable") : null,
            CaptureFailure = string.Equals(loss, "capture-error", StringComparison.Ordinal) ? new IOException("unavailable") : null,
        };
        if (!string.Equals(loss, "unbound", StringComparison.Ordinal)) { f.ViewModel.BindPendingQuestionNavigation(native); }
        if (string.Equals(loss, "dispatcher-error", StringComparison.Ordinal)) { f.Dispatcher.InvokeException = new InvalidOperationException("unavailable"); }
        var body = f.ViewModel.ResponseBody;
        var transcript = f.ViewModel.Transcript;
        f.Dispatcher.BeforeInvoke = () =>
        {
            switch (loss)
            {
                case "private": f.Session.IsUnlocked = false; break;
                case "owner": owner++; break;
                case "call": f.CallState.SetState(CallState.Active); break;
                case "edit": f.ViewModel.CommandText = "independent edit"; break;
                case "rebind": f.ViewModel.BindPendingQuestionNavigation(null); break;
                case "dispose": f.ViewModel.Dispose(); break;
            }
        };
        await f.RunAsync(PendingNavigation);
        f.ViewModel.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");
        f.ViewModel.ResponseBody.Should().Be(body);
        f.ViewModel.Transcript.Should().Be(transcript);

    }

    [Theory]
    [InlineData("Nova")]
    [InlineData("What Time")]
    public async Task PendingQuestionNavigationUsesCurrentActivatedVoiceWithoutTouchingDirtyComposer(string assistantName)
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync("set assistant name to " + assistantName);
        var native = new PendingNavigationFake();
        f.ViewModel.BindPendingQuestionNavigation(native);
        f.ViewModel.CommandText = "unfinished independent answer";
        await f.RaiseActivatedTranscriptAsync(assistantName + ", " + PendingNavigation, 1);
        native.FocusCalls.Should().Be(1);
        f.ViewModel.CommandText.Should().Be("unfinished independent answer");
        await f.RaiseActivatedTranscriptAsync(PendingNavigation, 1);
        native.FocusCalls.Should().Be(1);
        f.ViewModel.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");

    }

    [Fact]
    public async Task PendingQuestionNavigationReportsRevocationDuringNativeAcknowledgement()
    {
        var f = await Fixture.CreateInitializedAsync();
        var native = new PendingNavigationFake { DuringFocus = () => f.ViewModel.CommandText = "changed" };
        f.ViewModel.BindPendingQuestionNavigation(native);
        await f.RunAsync(PendingNavigation);
        f.ViewModel.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("composer")]
    [InlineData("binding")]
    public async Task PendingQuestionNavigationRejectsReentrantCaptureWithoutRecapturingAuthority(string change)
    {
        var f = await Fixture.CreateInitializedAsync();
        long owner = 1;
        f.ViewModel.BindCallOwnershipGate(static () => true, () => owner);
        PendingNavigationFake? native = null;
        native = new()
        {
            DuringCapture = () =>
            {
                switch (change)
                {
                    case "owner": owner++; break;
                    case "composer": f.ViewModel.CommandText = "independent edit"; break;
                    case "binding":
                        f.ViewModel.BindPendingQuestionNavigation(null);
                        f.ViewModel.BindPendingQuestionNavigation(native);
                        break;
                }
            },
        };
        f.ViewModel.BindPendingQuestionNavigation(native);
        await f.RunAsync(PendingNavigation);
        native.FocusCalls.Should().Be(0);
        f.ViewModel.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");
    }

    [Fact]
    public async Task PendingQuestionNavigationCapturesComposerBeforeTheOriginalVoiceQueue()
    {
        var f = await Fixture.CreateInitializedAsync();
        var native = new PendingNavigationFake();
        f.ViewModel.BindPendingQuestionNavigation(native);
        f.ViewModel.CommandText = "original dirty composer";
        f.Dispatcher.BeforeInvoke = () => f.ViewModel.CommandText = "new dirty composer";
        await f.RaiseActivatedTranscriptAsync("Kora, " + PendingNavigation, 1);
        native.FocusCalls.Should().Be(0);
        f.ViewModel.CommandText.Should().Be("new dirty composer");
        f.ViewModel.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");
    }

    [Theory]
    [InlineData(SecurityAuditInitiator.LocalUser, RequestOrigin.LocalUi)]
    [InlineData(SecurityAuditInitiator.ModelSuggestion, RequestOrigin.LocalUi)]
    [InlineData(SecurityAuditInitiator.TypedCommand, RequestOrigin.HostSystem)]
    public async Task PendingQuestionNavigationRejectsNonOriginalCommandAuthority(SecurityAuditInitiator initiator, RequestOrigin origin)
    {
        var f = await Fixture.CreateInitializedAsync();
        var native = new PendingNavigationFake();
        f.ViewModel.BindPendingQuestionNavigation(native);
        using var activity = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request);
        await InvokeTranscriptForTest(f.ViewModel, PendingNavigation, initiator);
        native.Captures.Should().Be(0);
        f.ViewModel.PendingQuestionNavigationStatus.Should().StartWith("Pending question navigation unavailable.");
    }

    [Fact]
    public async Task PendingQuestionNavigationRejectsStaleVoiceBeforeGenericFeedbackOrQuestionCapture()
    {
        var f = await Fixture.CreateInitializedAsync();
        var native = new PendingNavigationFake();
        f.ViewModel.BindPendingQuestionNavigation(native);
        var body = f.ViewModel.ResponseBody;
        f.Dispatcher.BeforeInvoke = () => f.Voice.InvalidateCapture();
        await f.RaiseActivatedTranscriptAsync("Kora, " + PendingNavigation, 1);
        native.FocusCalls.Should().Be(0);
        f.ViewModel.PendingQuestionNavigationStatus.Should().Be("Question navigation was not opened because the original voice input or app access changed. Use the control in the unlocked app, or make a new Push-to-talk request.");
        f.ViewModel.ResponseBody.Should().Be(body);

    }

    private sealed class PendingNavigationFake : IPendingQuestionNavigation, IPendingQuestionFocus
    {
        internal int Captures { get; private set; }
        internal int FocusCalls { get; private set; }
        internal Guid Session { get; private set; }
        internal Guid Task { get; private set; }
        internal bool Available { get; init; } = true;
        internal bool Acknowledge { get; init; } = true;
        internal Exception? Failure { get; init; }
        internal Exception? CaptureFailure { get; init; }
        internal Action? DuringFocus { get; init; }
        internal Action? DuringCapture { get; init; }
        internal Func<bool>? Admission { get; private set; }
        public IPendingQuestionFocus? CaptureFocus(Guid sessionId, Guid taskId)
        {
            Captures++;
            if (CaptureFailure is not null) { throw CaptureFailure; }
            DuringCapture?.Invoke();
            Session = sessionId;
            Task = taskId;
            return Available ? this : null;
        }
        public Task<bool> FocusAsync(Func<bool> isAdmitted)
        {
            isAdmitted().Should().BeTrue();
            Admission = isAdmitted;
            FocusCalls++;
            if (Failure is not null) { throw Failure; }
            DuringFocus?.Invoke();
            return System.Threading.Tasks.Task.FromResult(Acknowledge);
        }
    }
}
