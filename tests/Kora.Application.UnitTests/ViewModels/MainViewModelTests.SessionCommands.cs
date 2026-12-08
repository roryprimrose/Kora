using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Retention_revokes_only_matching_session_presentations_and_never_unrelated_later_responses()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindSessions(fixture);
        await fixture.RunAsync("session list");
        var content = fixture.ViewModel.ResponseBody;
        fixture.ViewModel.RevokeSessionPresentation(new(Guid.NewGuid()));
        fixture.ViewModel.ResponseBody.Should().Be(content);
        fixture.ViewModel.RevokeSessionPresentation(store.Session.Authority.SessionId);
        fixture.ViewModel.ResponseBody.Should().StartWith("Session presentation revoked");
        await fixture.RunAsync("session list");
        await fixture.RunAsync("session help");
        content = fixture.ViewModel.ResponseBody;
        fixture.ViewModel.RevokeSessionPresentation(store.Session.Authority.SessionId);
        fixture.ViewModel.ResponseBody.Should().Be(content);
    }

    [Fact]
    public async Task Busy_bootstrap_keeps_exact_session_controls_available_without_cancelling_or_reasoning()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        BindSessions(fixture);
        fixture.Probe.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var busy = fixture.ViewModel.DetectMicrophonesAsync();
        fixture.ViewModel.IsBusy.Should().BeTrue();
        fixture.ViewModel.CommandText = "session list";
        fixture.ViewModel.RunTypedCommand.CanExecute(null).Should().BeTrue();
        await fixture.RunAsync("session list");
        fixture.ViewModel.ResponseTitle.Should().Be("Session command observed.");
        fixture.ViewModel.IsBusy.Should().BeTrue();
        fixture.ViewModel.CommandText = "session delete selected";
        fixture.ViewModel.RunTypedCommand.CanExecute(null).Should().BeTrue();
        await fixture.RunAsync("session delete selected");
        fixture.ViewModel.ResponseTitle.Should().Be("Session command not accepted.");
        fixture.ViewModel.CommandText = "infer something";
        fixture.ViewModel.RunTypedCommand.CanExecute(null).Should().BeFalse();

        fixture.Probe.Gate.SetResult();
        await busy;
    }

    [Fact]
    public async Task Session_typed_and_activated_voice_entry_points_share_exact_service_and_never_reason()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindSessions(fixture);
        await fixture.RunAsync("session create \"Label\"");
        fixture.ViewModel.ResponseBody.Should().Contain("\"outcome\":\"committed\"").And.Contain("\"name\":\"Label\"");
        var id = store.Session.Authority.SessionId.Value.ToString("D");
        await fixture.RaiseActivatedTranscriptAsync("Kora, session status " + id, 1);
        fixture.ViewModel.ResponseBody.Should().Contain(id);
        store.Origins.Should().Equal(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice);
        await fixture.RaiseActivatedTranscriptAsync("Kora, session rename " + id + " 1 1 \"Voice label\"", 1);
        fixture.ViewModel.ResponseBody.Should().Contain("Voice label");
        await fixture.RaiseActivatedTranscriptAsync("Kora, session done " + id + " 1", 1);
        fixture.ViewModel.ResponseBody.Should().Contain("\"active\":false");
        await fixture.RaiseActivatedTranscriptAsync("Kora, session resume " + id + " 2", 1);
        fixture.ViewModel.ResponseBody.Should().Contain("\"active\":true");
        await fixture.RunAsync("session help");
        fixture.ViewModel.ResponseBody.Should().Contain("session inspect");
        fixture.HostStore.Records.Select(record => record.Request.RequestId).Distinct().Should().HaveCount(6);

        fixture.Session.LockCalls.Should().Be(0);
    }

    [Fact]
    public async Task Session_invalid_and_unbound_commands_are_explicit_without_model_fallback()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.RunAsync("session delete named");
        fixture.ViewModel.ResponseTitle.Should().Be("Session command not accepted.");
        await fixture.RunAsync("session list");
        fixture.ViewModel.ResponseTitle.Should().Be("Session commands unavailable.");
        fixture.HostStore.Records.Should().BeEmpty();

    }

    [Theory]
    [InlineData("create \"Label\"")]
    [InlineData("rename 12345678-1234-1234-1234-123456789012 1 0 \"Label\"")]
    [InlineData("done 12345678-1234-1234-1234-123456789012 1")]
    [InlineData("resume 12345678-1234-1234-1234-123456789012 1")]
    public async Task Protected_call_voice_mutations_are_explicitly_unavailable_not_queued(string arguments)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        BindSessions(fixture);
        fixture.CallState.SetState(CallState.Active);
        await fixture.Dispatcher.LastInvocation;
        await fixture.RaiseActivatedTranscriptAsync("Kora, session " + arguments, 1);
        fixture.ViewModel.ResponseTitle.Should().Contain("unavailable during a protected call");
        fixture.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task Session_private_reads_remain_available_during_protected_call_and_revision_race_fails_closed()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        BindSessions(fixture);
        fixture.CallState.SetState(CallState.Active);
        await fixture.Dispatcher.LastInvocation;
        await fixture.RaiseActivatedTranscriptAsync("Kora, session list", 1);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command observed.");
        fixture.HostStore.BeforeCommit = record =>
        {
            if (record.State == HostTaskState.IntentRecorded) { fixture.CallState.SetState(CallState.Clear); }
        };
        await fixture.RunAsync("session list");
        fixture.ViewModel.ResponseTitle.Should().Be("Session command not confirmed.");
        fixture.ViewModel.ResponseBody.Should().Contain("\"outcome\":\"not-confirmed\"").And.Contain("no rollback");
        fixture.HostStore.Records.Last().State.Should().Be(HostTaskState.Denied);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exact_task_typed_and_activated_voice_reads_and_protected_call_cancellation_share_host_workflow(bool closeAfterCommit)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindSessions(fixture);
        var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var question = new HostQuestionRecord(new(request, new(Guid.NewGuid()), new(1)),
            LocalVersionWait.CreateSpec(), new(1), DateTimeOffset.UtcNow.AddMinutes(1));
        store.TaskResult = new(new(request, new(1), HostTaskState.IntentRecorded), new(1),
            LocalVersionWait.Source, true, question);
        var ids = request.SessionId.Value.ToString("D") + " " + request.TaskId.Value.ToString("D");
        await fixture.RunAsync("task status " + ids);
        fixture.ViewModel.ResponseBody.Should().Contain(request.TaskId.Value.ToString("D"))
            .And.Contain(LocalVersionWait.Source).And.Contain(question.Key.QuestionId.Value.ToString("D"));
        await fixture.RaiseActivatedTranscriptAsync("Kora, task inspect " + ids, 1);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command observed.");
        fixture.CallState.SetState(CallState.Active);
        await fixture.Dispatcher.LastInvocation;
        if (closeAfterCommit) { store.AfterCancellation = fixture.ViewModel.Dispose; }
        await fixture.RaiseActivatedTranscriptAsync("Kora, task cancel " + ids + " 1 1 "
            + question.Key.QuestionId.Value.ToString("D") + " 1", 1);
        if (!closeAfterCommit) { fixture.ViewModel.ResponseTitle.Should().Be("Session command committed."); }
        store.TaskResult.Task.State.Should().Be(HostTaskState.Cancelled);
        store.Origins.Should().Equal(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice, RequestOrigin.ActivatedVoice);

        fixture.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("task delete named", "Session command not accepted.")]
    [InlineData("task help", "Session commands unavailable.")]
    public async Task Task_namespace_never_falls_back_to_model_or_unbound_authority(string text, string title)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        await fixture.RunAsync(text);
        fixture.ViewModel.ResponseTitle.Should().Be(title);
        fixture.HostStore.Records.Should().BeEmpty();

    }

    [Theory]
    [InlineData("disposed")]
    [InlineData("late-disposed")]
    [InlineData("late-locked")]
    public async Task Disposed_task_entry_or_late_storage_failure_never_publishes_private_content(string scenario)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindSessions(fixture);
        if (scenario is "late-disposed") { store.BeforeTaskRead = fixture.ViewModel.Dispose; }
        else if (scenario is "late-locked") { store.BeforeTaskRead = () => fixture.Session.IsUnlocked = false; }
        else { fixture.ViewModel.Dispose(); }
        await fixture.ViewModel.ExecuteSessionCommandAsync(new(SessionCommandOperation.TaskInspect, store.Session.Authority.SessionId.Value)
        { TaskId = Guid.NewGuid() }, Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand);
        fixture.ViewModel.ResponseBody.Should().NotContain("No task with that exact ID");

        if (scenario is "disposed") { fixture.HostStore.Records.Should().BeEmpty(); }
    }

    private static SessionCommandStore BindSessions(Fixture fixture)
    {
        var store = new SessionCommandStore(fixture);
        fixture.ViewModel.BindSessionCommands(new(store, new(fixture.HostStore), store,
            NullLogger<SessionWorkspaceService>.Instance));
        return store;
    }

    private static void SelectWorkConversation(Fixture fixture, SessionCommandStore store, Func<bool>? current = null) =>
        fixture.ViewModel.BindEvidenceVoiceSelection(() => new(store.Session, current ?? (static () => true)));

    [Fact]
    public async Task ConcurrentSelectedCommandRetiresTheIncompleteSpokenInspection()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        await f.RaiseActivatedTranscriptAsync("Kora, session help", 1);
        var store = BindSessions(f);
        SelectWorkConversation(f, store);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.TextToSpeech.BeforeSpeak = () => started.TrySetResult();
        var release = f.TextToSpeech.SpeakGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = model.ExecuteSessionCommandAsync(new(SessionCommandOperation.Inspect) { UseSelectedTarget = true },
            Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand, static () => true, scopeActivationPrefixed: true);
        try
        {
            await started.Task.WaitAsync(TestContext.Current.CancellationToken);
            await model.ExecuteSessionCommandAsync(new(SessionCommandOperation.Inspect) { UseSelectedTarget = true },
                Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand, static () => true);
            model.ResponseTitle.Should().Be("Conversation command not confirmed.");
        }
        finally { release.TrySetResult(); await first; }
        store.Origins.Should().OnlyContain(origin => origin == RequestOrigin.ActivatedVoice);
        await f.RunAsync("task status 1");
        model.ResponseTitle.Should().Be("Conversation command not confirmed.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedInspectionRefusesUntrustedDirectInput(bool hasInput)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        SelectWorkConversation(f, store);
        await model.ExecuteSessionCommandAsync(new(SessionCommandOperation.Inspect) { UseSelectedTarget = true },
            hasInput ? Kora.Core.Auditing.SecurityAuditInitiator.ModelSuggestion
                : Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand,
            hasInput ? static () => true : null);
        model.ResponseTitle.Should().Be("Conversation command not confirmed.");
        store.Origins.Should().BeEmpty();
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("named")]
    [InlineData("page")]
    [InlineData("guid-inspection")]
    [InlineData("missing-row")]
    [InlineData("changed-row")]
    [InlineData("locked")]
    [InlineData("disposed")]
    public async Task SelectedTaskInspectionHandlesEmptyPagesAndRetiresChangedObservations(string scenario)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        SelectWorkConversation(f, store);
        if (scenario is not "empty" and not "named") { SeedNumberedWork(store); }
        if (scenario is "named")
        { store.Session = store.Session with { Metadata = new(store.Session.Authority.SessionId, new(7), new("Chosen conversation")) }; }
        if (scenario is "page") { store.SelectedTaskPageNext = Guid.NewGuid(); }
        if (scenario is "missing-row" or "changed-row")
        {
            store.BeforeTaskRead = () =>
            {
                store.BeforeTaskRead = null;
                store.TaskResult = scenario is "missing-row" ? null
                    : store.TaskResult! with { Task = store.TaskResult.Task.Next(HostTaskState.Failed) };
            };
        }
        if (scenario is "locked") { f.TextToSpeech.BeforeSpeak = () => f.Session.IsUnlocked = false; }
        if (scenario is "disposed") { f.TextToSpeech.BeforeSpeak = model.Dispose; }
        await f.RaiseActivatedTranscriptAsync("Kora, session inspect selected", 1);
        if (scenario is "empty" or "named")
        {
            model.ResponseBody.Should().Contain("No tasks in this page.");
            model.ResponseBody.Should().Contain(scenario is "named" ? "Chosen conversation" : "Unnamed conversation");
        }
        if (scenario is "page") { model.ResponseBody.Should().Contain("first page, not the complete task history"); }
        if (scenario is "guid-inspection")
        { await f.RunAsync("session inspect " + store.Session.Authority.SessionId.Value.ToString("D")); }
        if (scenario is not "page" and not "locked" and not "disposed")
        {
            await f.RunAsync("task status 1");
            model.ResponseTitle.Should().Be("Conversation command not confirmed.");
        }
        store.TaskResult?.Task.State.Should().NotBe(HostTaskState.Cancelled);
    }

    [Theory]
    [InlineData("terminal")]
    [InlineData("old-run")]
    [InlineData("other-kind")]
    [InlineData("no-question")]
    [InlineData("answered")]
    [InlineData("other-question")]
    [InlineData("expired")]
    public async Task NumberedCancellationRefusesNonWaitingOrUnmatchedTaskKinds(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        var row = SeedNumberedWork(store);
        store.TaskResult = boundary switch
        {
            "terminal" => row with { Task = row.Task.Next(HostTaskState.Failed) },
            "old-run" => row with { CurrentSource = false },
            "other-kind" => row with { Source = "other" },
            "no-question" => row with { Question = null },
            "answered" => row with { Question = row.Question! with { Status = QuestionStatus.Cancelled } },
            "other-question" => row with { Question = row.Question! with { Spec = new("Private question", QuestionKind.Text, [], maximumTextLength: 32) } },
            _ => row with { Question = row.Question! with { ExpiresAt = DateTimeOffset.UnixEpoch } },
        };
        SelectWorkConversation(f, store);
        await f.RaiseActivatedTranscriptAsync("Kora, session inspect selected", 1);
        await f.RaiseActivatedTranscriptAsync("Kora, task cancel 1", 2);
        model.ResponseTitle.Should().Be("Conversation command not confirmed.");
        store.TaskResult.Task.State.Should().NotBe(HostTaskState.Cancelled);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task SelectedRetentionUsesOnlyItsHeldReviewAndOriginalChannel(bool voice, bool cancel)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var opened = 0;
        var store = BindRetentionCommands(f, (_, _, _) => { opened++; return Task.CompletedTask; });
        SelectWorkConversation(f, store);
        async Task Run(string text)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, session retention " + text, 1); }
            else { await f.RunAsync("session retention " + text); }
        }
        await Run("status selected");
        model.ResponseTitle.Should().Be("Session command observed.", model.ResponseBody);
        await Run("review keep selected");
        model.ResponseTitle.Should().Be("Session command review.", model.ResponseBody);
        store.RetentionWrites.Should().Be(0);
        await Run(cancel ? "cancel selected" : "confirm selected");
        store.RetentionWrites.Should().Be(!cancel && voice ? 1 : 0, model.ResponseBody);
        model.ResponseTitle.Should().Be(cancel ? "Session command cancelled."
            : voice ? "Session command confirmed." : "Session command native-review.");
        if (!voice && !cancel) { opened.Should().Be(1); }
        if (!cancel)
        {
            store.Origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
        }
        await Run("confirm selected");
        model.ResponseTitle.Should().Be("Conversation command not confirmed.");
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("page-selection")]
    [InlineData("metadata-selection")]
    public async Task SelectedWorkRetiresSelectionLostAcrossPassiveReads(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = boundary is "ordinary"
            ? BindRetentionCommands(f, static (_, _, _) => Task.CompletedTask) : BindSessions(f);
        var current = true;
        SelectWorkConversation(f, store, () => current);
        if (boundary is "page-selection")
        {
            var reads = 0;
            store.BeforeSelectedTaskPageRead = () => { if (++reads == 2) { current = false; } };
        }
        if (boundary is "metadata-selection") { store.BeforeDispatchMetadataRead = () => current = false; }
        await f.RaiseActivatedTranscriptAsync(boundary is "ordinary"
            ? "Kora, session retention review ordinary selected" : "Kora, session inspect selected", 1);
        if (boundary is "ordinary")
        {
            model.ResponseTitle.Should().Be("Session command review.");
            f.TextToSpeech.SpokenText.Should().Contain("ordinary retention");
        }
        else { model.ResponseTitle.Should().Be("Conversation command not confirmed."); }
        store.RetentionWrites.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedDispatchStatusPauseAndResumeUseTheSameConversationLane(bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindManualDispatchCommands(f);
        SelectWorkConversation(f, store);
        foreach (var action in new[] { "status", "pause", "resume" })
        {
            var command = "session dispatch " + action + " selected";
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + command, 1); }
            else { await f.RunAsync(command); }
            model.ResponseTitle.Should().Be("Session command observed.", model.ResponseBody);
        }
        var controls = f.Audit.Events.Where(item =>
            string.Equals(item.ActionId, "conversation.manual-dispatch-hold", StringComparison.Ordinal)
            || string.Equals(item.ActionId, "conversation.manual-dispatch-release", StringComparison.Ordinal)).ToArray();
        controls.Should().HaveCount(4).And.OnlyContain(item =>
            item.Initiator == (voice ? Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand
                : Kora.Core.Auditing.SecurityAuditInitiator.LocalUser));
        store.RequestRetentions.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedTaskOutputReviewsOriginalBodyAndRequiresSeparateSubmit(bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindRequestCommands(f);
        store.Session = store.Session with
        { Metadata = new(store.Session.Authority.SessionId, new(7), new("Exact output target")) };
        SelectWorkConversation(f, store);
        const string body = "Original  body -- retained";
        const string command = "session request output selected VisualOnly -- " + body;
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + command, 1); }
        else { await f.RunAsync(command); }
        model.ResponseTitle.Should().Be("Review this task's response output.", model.ResponseBody);
        model.ResponseBody.Should().Contain(body).And.Contain("VisualOnly");
        store.RequestRetentions.Should().Be(0);
        await f.RunAsync("session request confirm");
        store.RequestRetentions.Should().Be(1, model.ResponseBody);
        store.RequestMessage!.Body.Should().Be(body);
        store.RequestMessage.Request.SessionId.Should().Be(store.Session.Authority.SessionId);
        store.RequestMessage.Request.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedSourceOpenUsesExistingNavigationAndReadback(bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        SelectWorkConversation(f, store);
        var opener = new SourceWindowOpener();
        model.BindSessionKnowledgeSourceOpener(opener);
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, session source open selected", 1); }
        else { await f.RunAsync("session source open selected"); }
        opener.Opened.Should().BeTrue(model.ResponseBody);
        opener.Session.Should().Be(store.Session.Authority.SessionId);
        opener.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        model.ResponseTitle.Should().Be("Conversation source window opened.");
        store.Origins.Should().BeEmpty();
    }

    private static HostTaskObservation SeedNumberedWork(SessionCommandStore store)
    {
        var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var question = new HostQuestionRecord(new(request, new(Guid.NewGuid()), new(1)), LocalVersionWait.CreateSpec(),
            new(1), DateTimeOffset.UtcNow.AddMinutes(5));
        var row = new HostTaskObservation(new(request, new(1), HostTaskState.IntentRecorded), new(1),
            LocalVersionWait.Source, true, question);
        store.TaskResult = row;
        return row;
    }

    [Theory]
    [InlineData(false, "tasks")]
    [InlineData(true, "tasks")]
    [InlineData(true, "questions")]
    public async Task SelectedInspectionBindsNumberedTaskReadsWithoutSpeakingQuestionContent(bool voice, string kind)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        var row = SeedNumberedWork(store);
        SelectWorkConversation(f, store);
        var spoken = new List<string>();
        f.TextToSpeech.BeforeSpeak = () => spoken.Add(f.TextToSpeech.SpokenText ?? "");
        async Task Run(string text, int generation)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, generation); }
            else { await f.RunAsync(text); }
        }
        await Run("session inspect selected " + kind, 1);
        model.ResponseTitle.Should().Be("Selected conversation inspected.", model.ResponseBody);
        model.ResponseBody.Should().Contain("Task 1. Local version check.");
        await Run("task status 1", 2);
        model.ResponseTitle.Should().Be("Session command observed.", model.ResponseBody);
        model.ResponseBody.Should().Contain(row.Task.Request.TaskId.Value.ToString("D"));
        await Run("task inspect 1", 3);
        model.ResponseTitle.Should().Be("Session command observed.", model.ResponseBody);
        store.TaskResult.Should().Be(row);
        spoken.Should().OnlyContain(text => !text.Contains(row.Question!.Key.QuestionId.Value.ToString("D"), StringComparison.Ordinal));
        store.Origins.Should().OnlyContain(origin => origin == (voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NumberedCancellationRequiresSeparateSingleUseExactConfirmation(bool voice)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        SeedNumberedWork(store);
        SelectWorkConversation(f, store);
        async Task Run(string text, int generation)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, generation); }
            else { await f.RunAsync(text); }
        }
        await Run("session inspect selected", 1);
        await Run("task cancel 1", 2);
        model.ResponseTitle.Should().Be("Review task cancellation.", model.ResponseBody);
        store.TaskResult!.Task.State.Should().Be(HostTaskState.IntentRecorded);
        if (voice) { f.TextToSpeech.SpokenText.Should().Contain("confirm task cancel").And.Contain("pending question"); }
        await Run("confirm task cancel", 3);
        model.ResponseTitle.Should().Be("Session command committed.", model.ResponseBody);
        store.TaskResult.Task.State.Should().Be(HostTaskState.Cancelled);
        store.TaskResult.Question!.Status.Should().Be(QuestionStatus.Cancelled);
        store.Origins.Last().Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        await Run("confirm task cancel", 4);
        model.ResponseTitle.Should().Be("Conversation command not confirmed.");
    }

    [Theory]
    [InlineData("confirm task cancel", true)]
    [InlineData("cancel task cancel", false)]
    [InlineData("yes", false)]
    public async Task AutomaticNumberedCancellationAcceptsOnlyTheExactSeparateReply(string reply, bool cancels)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        SeedNumberedWork(store);
        SelectWorkConversation(f, store);
        await f.RaiseActivatedTranscriptAsync("Kora, session inspect selected", 1);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, task cancel 1", 2);
        store.TaskResult!.Task.State.Should().Be(cancels ? HostTaskState.Cancelled : HostTaskState.IntentRecorded, model.ResponseBody);
        f.Voice.StartedPhrases.Should().Equal("confirm task cancel", "cancel task cancel");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        if (cancels) { store.Origins.Last().Should().Be(RequestOrigin.ActivatedVoice); }
    }

    [Theory]
    [InlineData("no-selection")]
    [InlineData("stale-selection")]
    [InlineData("speech")]
    [InlineData("unprefixed")]
    [InlineData("owner")]
    [InlineData("readback-selection")]
    [InlineData("readback-metadata")]
    public async Task SelectedInspectionRefusesMissingStaleOrUnspokenTarget(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        var current = boundary is not "stale-selection";
        if (boundary is not "no-selection") { SelectWorkConversation(f, store, () => current); }
        if (boundary is "speech") { model.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
        if (boundary is "owner") { model.BindVoiceOwnershipGate(static () => false); }
        if (boundary is "readback-selection") { f.TextToSpeech.BeforeSpeak = () => current = false; }
        if (boundary is "readback-metadata")
        { f.TextToSpeech.BeforeSpeak = () => store.Session = store.Session with { Authority = store.Session.Authority with { Generation = new(2) } }; }
        await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + "session inspect selected", 1);
        model.ResponseTitle.Should().Be("Conversation command not confirmed.");
        store.Origins.Should().BeEmpty();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("number")]
    [InlineData("state")]
    [InlineData("question")]
    [InlineData("selection")]
    [InlineData("rebound")]
    [InlineData("channel")]
    [InlineData("call")]
    [InlineData("cancel")]
    [InlineData("no-question")]
    public async Task NumberedTaskCancellationRefusesChangedSnapshotOrAuthority(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        SeedNumberedWork(store);
        var current = true;
        SelectWorkConversation(f, store, () => current);
        if (boundary is not "missing") { await f.RaiseActivatedTranscriptAsync("Kora, session inspect selected", 1); }
        if (boundary is "no-question") { store.TaskResult = store.TaskResult! with { Question = null }; }
        await f.RaiseActivatedTranscriptAsync(boundary is "number" ? "Kora, task cancel 2" : "Kora, task cancel 1", 2);
        if (boundary is "state") { store.TaskResult = store.TaskResult! with { Task = store.TaskResult.Task.Next(HostTaskState.Failed) }; }
        if (boundary is "question") { store.TaskResult = store.TaskResult! with { Question = store.TaskResult.Question! with { Key = store.TaskResult.Question.Key.Next() } }; }
        if (boundary is "selection") { current = false; }
        if (boundary is "rebound") { BindSessions(f); }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); await f.Dispatcher.LastInvocation; }
        if (boundary is "channel") { await f.RunAsync("confirm task cancel"); }
        else { await f.RaiseActivatedTranscriptAsync(boundary is "cancel" ? "Kora, cancel task cancel" : "Kora, confirm task cancel", 3); }
        store.TaskResult!.Task.State.Should().NotBe(HostTaskState.Cancelled);
        model.ResponseTitle.Should().NotBe("Session command committed.");
    }

    [Fact]
    public async Task Voice_origin_without_enabled_trusted_channel_is_denied_before_host_intent()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        BindSessions(fixture);
        await fixture.ViewModel.ExecuteSessionCommandAsync(new(SessionCommandOperation.List),
            Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);
        fixture.ViewModel.ResponseTitle.Should().Be("Session command denied.");
        fixture.HostStore.Records.Should().BeEmpty();
    }

    [Fact]
    public async Task Model_or_system_origin_cannot_acquire_session_management_authority()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        BindSessions(fixture);
        await fixture.ViewModel.ExecuteSessionCommandAsync(new(SessionCommandOperation.List),
            Kora.Core.Auditing.SecurityAuditInitiator.ModelSuggestion);
        fixture.ViewModel.ResponseBody.Should().Contain("original trusted");
        fixture.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("storage")]
    [InlineData("access")]
    [InlineData("cancel")]
    [InlineData("unexpected")]
    public async Task Session_entry_reports_expected_failures_truthfully_and_does_not_hide_programming_failures(string kind)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = BindSessions(fixture);
        store.Failure = kind switch
        {
            "storage" => new IOException("Storage or required receipt failed"),
            "access" => new UnauthorizedAccessException("Private store access denied"),
            "cancel" => new OperationCanceledException("Observation cancelled"),
            _ => new NotSupportedException("Unexpected adapter error"),
        };
        if (kind is "unexpected")
        {
            var act = () => fixture.RunAsync("session list");
            await act.Should().ThrowAsync<NotSupportedException>();
        }
        else
        {
            await fixture.RunAsync("session list");
            fixture.ViewModel.ResponseTitle.Should().Be("Session command not confirmed.");
            fixture.ViewModel.ResponseBody.Should().Contain("no rollback").And.Contain("original request and audit records");
        }
        fixture.HostStore.Records.Should().NotContain(record => record.State == HostTaskState.Succeeded);
    }

    [Theory]
    [InlineData(false, "done selected", true)]
    [InlineData(true, "done selected", true)]
    [InlineData(false, "resume selected", false)]
    [InlineData(true, "resume selected", false)]
    [InlineData(false, "rename selected \"New label\"", true)]
    [InlineData(true, "rename selected \"New label\"", false)]
    public async Task SelectedLifecycleRequiresSingleUseReadbackConfirmation(bool voice, string command, bool active)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        store.Session = store.Session with
        {
            Authority = store.Session.Authority with { IsActive = active },
            Metadata = new(store.Session.Authority.SessionId, new(7), new("Chosen conversation")),
        };
        SelectWorkConversation(f, store);
        async Task Run(string text, int generation)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, generation); }
            else { await f.RunAsync(text); }
        }
        await Run("session " + command, 1);
        model.ResponseTitle.Should().Be("Review conversation lifecycle.", model.ResponseBody);
        model.ResponseBody.Should().Contain("Chosen conversation").And.Contain("Current state: " + (active ? "Active" : "Done"));
        store.Origins.Should().BeEmpty();
        await Run("confirm session lifecycle", 2);
        model.ResponseTitle.Should().Be("Session command committed.", model.ResponseBody);
        store.Origins.Should().Equal(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        if (command.StartsWith("rename", StringComparison.Ordinal))
        { store.Session.Metadata!.Name.Value.Should().Be("New label"); }
        else { store.Session.Authority.IsActive.Should().Be(!active); }
        await Run("confirm session lifecycle", 3);
        model.ResponseTitle.Should().Be("Conversation command not confirmed.");
    }

    [Theory]
    [InlineData("confirm session lifecycle", true)]
    [InlineData("cancel session lifecycle", false)]
    [InlineData("yes", false)]
    public async Task SelectedLifecycleAutomaticReplyPreservesVoiceOriginAndExactChoice(string reply, bool commits)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        SelectWorkConversation(f, store);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, session done selected", 1);
        store.Session.Authority.IsActive.Should().Be(!commits, model.ResponseBody);
        f.Voice.StartedPhrases.Should().Equal("confirm session lifecycle", "cancel session lifecycle");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        if (commits) { store.Origins.Should().Equal(RequestOrigin.ActivatedVoice); }
        else { store.Origins.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("generation")]
    [InlineData("metadata")]
    [InlineData("channel")]
    [InlineData("cancel")]
    [InlineData("intervening")]
    [InlineData("exact-intervening")]
    [InlineData("missing")]
    public async Task SelectedLifecycleRefusesRetiredReviewWithoutMutation(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        var current = true;
        SelectWorkConversation(f, store, () => current);
        if (boundary is not "missing") { await f.RaiseActivatedTranscriptAsync("Kora, session done selected", 1); }
        if (boundary is "selection") { current = false; }
        if (boundary is "generation")
        { store.Session = store.Session with { Authority = store.Session.Authority with { Generation = new(2) } }; }
        if (boundary is "metadata")
        { store.Session = store.Session with { Metadata = new(store.Session.Authority.SessionId, new(1), new("Changed")) }; }
        if (boundary is "intervening") { await f.RunAsync("session inspect selected"); }
        if (boundary is "exact-intervening") { await f.RunAsync("session help"); }
        store.Origins.Clear();
        if (boundary is "channel") { await f.RunAsync("confirm session lifecycle"); }
        else
        {
            await f.RaiseActivatedTranscriptAsync(boundary is "cancel"
            ? "Kora, cancel session lifecycle" : "Kora, confirm session lifecycle", 2);
        }
        store.Session.Authority.IsActive.Should().BeTrue();
        store.Origins.Should().BeEmpty();
    }

    [Fact]
    public async Task SelectedStatusReadsBackTheNameAndObservesTheExactAuthority()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        SelectWorkConversation(f, store);
        await f.RaiseActivatedTranscriptAsync("Kora, session status selected", 1);
        model.ResponseTitle.Should().Be("Session command observed.", model.ResponseBody);
        f.TextToSpeech.SpokenText.Should().Contain("Selected conversation:").And.Contain("Current state: Active");
        store.Origins.Should().Equal(RequestOrigin.ActivatedVoice);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task SelectedHistoryNumbersAndPagesNeverSpeakRetainedContents(bool voice, bool search)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        store.SeedHistory(30);
        SelectWorkConversation(f, store);
        var spoken = new List<string>();
        f.TextToSpeech.BeforeSpeak = () => spoken.Add(f.TextToSpeech.SpokenText ?? "");
        async Task Run(string text, int generation)
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, generation); }
            else { await f.RunAsync(text); }
        }
        var command = search ? "session search selected \"private\"" : "session history selected";
        await Run(command, 1);
        model.ResponseBody.Should().Contain("private retained answer").And.Contain("A next page is available.");
        await Run("session get 1", 2);
        model.ResponseBody.Should().Contain("private retained answer 1");
        await Run(command + " next", 3);
        model.ResponseBody.Should().Contain("private retained answer 26").And.Contain("No next page.");
        await Run("session get 1", 4);
        model.ResponseBody.Should().Contain("private retained answer 26");
        spoken.Should().OnlyContain(text => !text.Contains("private retained answer", StringComparison.Ordinal));
        store.Origins.Should().BeEmpty();
        f.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("missing", "session get 1")]
    [InlineData("missing", "session history selected next")]
    [InlineData("missing", "session search selected \"private\" next")]
    [InlineData("number", "session get 2")]
    [InlineData("head", "session get 1")]
    [InlineData("event", "session get 1")]
    [InlineData("query", "session search selected \"other\" next")]
    [InlineData("kind", "session search selected \"private\" next")]
    [InlineData("end", "session history selected next")]
    [InlineData("selection", "session get 1")]
    [InlineData("exact", "session get 1")]
    public async Task SelectedHistoryRefusesStaleOrUnboundNumbersAndContinuations(string boundary, string command)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var store = BindSessions(f);
        store.SeedHistory(1);
        var current = true;
        SelectWorkConversation(f, store, () => current);
        if (boundary is not "missing")
        { await f.RunAsync(boundary is "query" ? "session search selected \"private\"" : "session history selected"); }
        if (boundary is "head") { store.SeedHistory(2); }
        if (boundary is "event") { store.HistoryEventMissing = true; }
        if (boundary is "selection") { current = false; }
        if (boundary is "exact") { await f.RunAsync("session history " + store.Session.Authority.SessionId.Value.ToString("D")); }
        await f.RunAsync(command);
        model.ResponseTitle.Should().Be("Conversation command not confirmed.", model.ResponseBody);
        model.ResponseBody.Should().NotContain("private retained answer");
    }

    private sealed partial class SessionCommandStore(Fixture fixture) : ISessionWorkspaceStore, ISessionWorkspaceAccess, ISessionHistoryStore
    {
        internal List<SessionHistoryEvent> HistoryEvents { get; } = [];
        internal bool HistoryEventMissing { get; set; }
        internal void SeedHistory(int count)
        {
            HistoryEvents.Clear();
            for (var index = 1; index <= count; index++)
            {
                HistoryEvents.Add(new(Guid.NewGuid(), Session.Authority.SessionId, index, Session.Authority.Generation,
                    SessionHistoryKind.Answer, SessionHistoryAvailability.Available, null, null, null, 1,
                    new string('A', 64), null, false, null, [], "private retained answer " + index, [],
                    null, null, null, RequestOrigin.LocalUi));
            }
        }
        public ValueTask<SessionHistoryPage> ReadHistoryAsync(HostId<SessionIdentity> session,
            SessionHistoryCursor? cursor, int limit, CancellationToken cancellationToken)
        {
            var ceiling = cursor?.Snapshot ?? HistoryEvents.Count;
            var page = HistoryEvents.Where(row => row.Sequence > (cursor?.After ?? 0) && row.Sequence <= ceiling).Take(limit).ToArray();
            return ValueTask.FromResult(new SessionHistoryPage(session, Session.Authority.Generation, false, ceiling,
                [.. page], page.LastOrDefault() is { } last && last.Sequence < ceiling
                    ? new(session, Session.Authority.Generation, ceiling, last.Sequence) : null));
        }
        public ValueTask<SessionHistoryEvent?> ReadHistoryEventAsync(HostId<SessionIdentity> session,
            Guid eventId, CancellationToken cancellationToken) =>
            ValueTask.FromResult(HistoryEventMissing ? null : HistoryEvents.Single(row => row.Id == eventId) with
            { Options = [.. HistoryEvents.Single(row => row.Id == eventId).Options] });
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session,
            HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
            Func<bool> canControl, CancellationToken cancellationToken) => throw new NotSupportedException();
        internal HostTaskObservation? TaskResult { get; set; }
        internal Action? BeforeTaskRead { get; set; }
        internal Action? AfterCancellation { get; set; }
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken cancellationToken)
        {
            BeforeTaskRead?.Invoke();
            if (MemoryEnabled && TaskResult is null)
            {
                var current = fixture.HostStore.Records.LastOrDefault(record => record.Request.TaskId == task);
                return ValueTask.FromResult(current is null ? null
                    : new HostTaskObservation(current, Session.Authority.Generation, "memory-command-test", true, null));
            }
            return ValueTask.FromResult(TaskResult);
        }
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target,
            Func<bool> canControl, CancellationToken cancellationToken)
        {
            canControl().Should().BeTrue();
            var current = TaskResult ?? throw new InvalidOperationException("Unknown target.");
            target.TaskId.Should().Be(current.Task.Request.TaskId);
            target.QuestionRevision.Should().Be(current.Question!.Key.Revision);
            TaskResult = current with
            {
                Task = current.Task.Next(HostTaskState.Cancelled),
                Question = current.Question with { Key = current.Question.Key.Next(), Status = QuestionStatus.Cancelled },
            };
            AfterCancellation?.Invoke();
            return ValueTask.FromResult(TaskResult);
        }
        internal SessionWorkspaceEntry Session { get; set; } =
            new(new(new(Guid.NewGuid()), new(1), true), null);
        internal List<RequestOrigin> Origins { get; } = [];
        internal Exception? Failure { get; set; }
        public bool CanInspect => fixture.ViewModel.CanRevealPrivatePresentation && AttachmentInspectionEligible;
        public bool CanControl => CanInspect && !fixture.ViewModel.IsProtectedCall;
        public long ControlRevision => fixture.ViewModel.CallPolicyRevision + (MemoryEnabled ? 1 : 0);

        public async ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken cancellationToken)
        {
            Origins.Add(request.Origin);
            var intent = new HostTaskRecord(request, new(1), HostTaskState.IntentRecorded);
            await fixture.HostStore.CommitAsync(intent, 0, cancellationToken);
            return intent;
        }
        public async ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken)
        {
            BeforeDispatchMetadataRead?.Invoke();
            if (SpeechTerminalPublished && RequestMessage?.Outcome == ModelTurnOutcome.Succeeded
                && HostActivity.Current?.Request != RequestMessage.Request)
            {
                var before = BeforeSpeechReceiptMetadataRead;
                BeforeSpeechReceiptMetadataRead = null;
                before?.Invoke();
                var beforeAsync = BeforeSpeechReceiptMetadataReadAsync;
                BeforeSpeechReceiptMetadataReadAsync = null;
                if (beforeAsync is not null) { await beforeAsync(); }
            }
            return Session;
        }
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken cancellationToken) =>
            Failure is null ? ValueTask.FromResult(ClaudePageRead?.Invoke(after, limit) ?? new SessionPage<SessionWorkspaceEntry>([Session], null))
                : ValueTask.FromException<SessionPage<SessionWorkspaceEntry>>(Failure);
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        internal Guid? SelectedTaskPageNext { get; set; }
        internal Action? BeforeSelectedTaskPageRead { get; set; }
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken cancellationToken)
        {
            BeforeSelectedTaskPageRead?.Invoke();
            return ValueTask.FromResult(new SessionPage<HostTaskRecord>(TaskResult is { } row ? [row.Task] : [], SelectedTaskPageNext));
        }
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new SessionPage<HostQuestionRecord>(TaskResult?.Question is { } question ? [question] : [], null));
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name,
            Func<bool> canControl, CancellationToken cancellationToken)
        {
            canControl().Should().BeTrue();
            Session = new(new(request.SessionId, new(1), true), new(request.SessionId, new(1), name));
            return ValueTask.FromResult(Session);
        }
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision expectedGeneration,
            long expectedMetadataRevision, SessionName name, Func<bool> canControl, CancellationToken cancellationToken)
        {
            canControl().Should().BeTrue();
            Session = Session with { Metadata = new(request.SessionId, new(expectedMetadataRevision + 1), name) };
            return ValueTask.FromResult(Session);
        }
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision expectedGeneration,
            bool active, Func<bool> canControl, CancellationToken cancellationToken)
        {
            canControl().Should().BeTrue();
            Session = Session with { Authority = new(request.SessionId, new(expectedGeneration.Value + 1), active) };
            return ValueTask.FromResult(Session.Authority);
        }
    }
}