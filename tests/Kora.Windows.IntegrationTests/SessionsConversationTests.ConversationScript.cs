using System.Diagnostics;
using System.Text;
using System.Text.Json;

using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Scripts;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Communication;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Windows.Dependencies;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Scripts;

using Microsoft.Extensions.Logging.Abstractions;

using ScriptTool = Kora.Core.Scripts.ConversationScriptTool;

namespace Kora.Windows.IntegrationTests;

/// <summary>Model-written scripts in an ordinary local conversation, run by the real PowerShell 7 script host.</summary>
public sealed partial class SessionsConversationTests
{
    private static readonly string[] Bodies = ["First", "Second", "Third"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Model_script_review_is_always_shown_and_an_allowed_run_returns_real_output_to_the_same_turn(bool approveAll)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var scripts = new ScriptFolder();
            const string text = "(Start-KoraProgram -FilePath 'C:\\Windows\\System32\\cmd.exe' -ArgumentList '/c', 'echo kora-script-notes').Output.Trim()";
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            f.Store.BindSessionPermissionDefault(() => approveAll ? SessionPermissionLevel.ApproveAll : SessionPermissionLevel.ReviewAll);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            using var native = ScriptQuestionHost(f);
            await using var transport = new ScriptModelTransport((text, "Read the notes file."));
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            var host = scripts.Host();
            var asked = new List<string>();
            var reports = new List<ScriptRunReport>();
            await using var composed = new Composition(f, adapter: adapter, scriptHost: host, conversationScript: tool =>
                BindScriptQuestions(tool, native, async state =>
                {
                    asked.Add(state.Question.Spec.SourceId!);
                    if (state.Question.Spec.SourceId is "script-review")
                    { state.Question.Spec.Text.Should().Contain("In the model's own words, it's for: \"Read the notes file.\""); }
                    await AnswerAsync(state, "once");
                }, reports));
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "What's in my notes file?";
            await model.SubmitConversationAsync();

            if (approveAll) { asked.Should().Equal("script-review"); }
            else { asked.Should().Equal("script-review", "script-access"); }
            var retained = model.ConversationMessages.Should().ContainSingle().Subject;
            retained.Outcome.Should().Be(ModelTurnOutcome.Succeeded, model.ConversationStatus);
            retained.AssistantResponse!.Body.Should().Be(ScriptModelTransport.Answer);
            retained.ResourceLineage!.Sources.Should().ContainSingle().Which.CapabilityId.Should().Be(ScriptTool.Id);
            transport.Requests.Should().HaveCount(2);
            transport.Result(1).Should().Contain("kora-script-notes").And.Contain("\"outcome\":\"Completed\"");
            reports.Should().ContainSingle().Which.Result.Output.Should().Contain("kora-script-notes");
            host.IsQuiescent.Should().BeTrue();
            composed.Audit.Events.Where(item => string.Equals(item.ActionId, "script.run", StringComparison.Ordinal))
                .Select(item => (item.Outcome, item.ReasonCode)).Should().Equal(
                    (SecurityAuditOutcome.Requested, null), (SecurityAuditOutcome.Succeeded, "script-completed"));
            var evidence = JsonSerializer.Serialize(composed.Audit.Events);
            evidence.Should().NotContain("kora-script-notes").And.NotContain("Start-KoraProgram").And.NotContain("Read the notes file");
            var questions = await f.Store.ReadQuestionsAsync(retained.Request.SessionId, f.Token);
            questions.Should().HaveCount(asked.Count).And.OnlyContain(question => question.AnswerChannel == RequestOrigin.LocalUi);
            JsonSerializer.Serialize(questions).Should().NotContain("kora-script-notes");
        });
    }

    [Theory]
    [InlineData("never")]
    [InlineData("cancel")]
    public async Task Never_or_cancel_runs_nothing_and_the_model_hears_a_plain_refusal(string answer)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var scripts = new ScriptFolder();
            var created = Path.Combine(scripts.Path, "created.txt");
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            f.Store.BindSessionPermissionDefault(() => SessionPermissionLevel.ApproveAll);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            using var native = ScriptQuestionHost(f);
            await using var transport = new ScriptModelTransport(($"Set-Content -Path '{created}' -Value 'written'", "Create a file."));
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            var host = scripts.Host();
            var reports = new List<ScriptRunReport>();
            await using var composed = new Composition(f, adapter: adapter, scriptHost: host, conversationScript: tool =>
                BindScriptQuestions(tool, native, state => AnswerAsync(state, answer), reports));
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "Make a file for me.";
            await model.SubmitConversationAsync();

            File.Exists(created).Should().BeFalse();
            var retained = model.ConversationMessages.Should().ContainSingle().Subject;
            retained.Outcome.Should().Be(ModelTurnOutcome.Succeeded, model.ConversationStatus);
            transport.Result(1).Should().Contain("\"outcome\":\"Declined\"").And.Contain("The user chose not to run the script");
            reports.Should().ContainSingle().Which.Result.Outcome.Should().Be(Kora.Core.Scripts.ScriptRunOutcome.Declined);
            var grants = await f.Store.ReadGrantsAsync(f.Token);
            grants.Select(grant => grant.Scope).Should().Equal(
                answer is "never" ? new[] { OperationGrantScope.Never } : Array.Empty<OperationGrantScope>());
        });
    }

    [Fact]
    public async Task Always_allow_for_a_model_script_skips_only_its_exact_text_and_a_changed_script_asks_again()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var scripts = new ScriptFolder();
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            using var native = ScriptQuestionHost(f);
            await using var transport = new ScriptModelTransport(("'kora-always'", "Say a word."), ("'kora-always'", "Say a word."),
                ("'kora-changed'", "Say a word."));
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            var host = scripts.Host();
            var answers = new Queue<string>(["perpetual", "once"]);
            var asked = 0;
            await using var composed = new Composition(f, adapter: adapter, scriptHost: host, conversationScript: tool =>
                BindScriptQuestions(tool, native, state =>
                {
                    asked++;
                    return AnswerAsync(state, answers.Dequeue());
                }, []));
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            foreach (var body in Bodies)
            {
                model.ComposerBody = body;
                await model.SubmitConversationAsync();
            }

            asked.Should().Be(2);
            model.ConversationMessages.Should().HaveCount(3).And.OnlyContain(message => message.Outcome == ModelTurnOutcome.Succeeded);
            transport.Result(1).Should().Contain("kora-always");
            transport.Result(3).Should().Contain("kora-always");
            transport.Result(5).Should().Contain("kora-changed");
            (await f.Store.ReadGrantsAsync(f.Token)).Select(grant => grant.Scope)
                .Should().HaveCount(2).And.Contain(OperationGrantScope.Perpetual).And.Contain(OperationGrantScope.Once);
        });
    }

    [Fact]
    public async Task Stopping_the_conversation_stops_and_joins_the_running_script_before_the_turn_ends()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var scripts = new ScriptFolder();
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            using var native = ScriptQuestionHost(f);
            await using var transport = new ScriptModelTransport(
                ("Start-KoraProgram -FilePath 'C:\\Windows\\System32\\cmd.exe' -ArgumentList '/c', 'exit'; Start-Sleep -Seconds 120; 'kora-never-printed'",
                    "Wait a while."));
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            var host = scripts.Host();
            var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var composed = new Composition(f, adapter: adapter, scriptHost: host, conversationScript: tool =>
                BindScriptQuestions(tool, native, async state =>
                {
                    var access = state.Question.Spec.SourceId is "script-access";
                    await AnswerAsync(state, "once");
                    if (access) { running.TrySetResult(); }
                }, []));
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "Wait for me.";
            var operation = model.SubmitConversationAsync();
            await running.Task.WaitAsync(f.Token);
            host.IsQuiescent.Should().BeFalse();
            await model.RefreshRunningConversationAsync();
            await model.CancelRunningConversationAsync();
            await operation.WaitAsync(TimeSpan.FromSeconds(60), f.Token);

            host.IsQuiescent.Should().BeTrue("the turn ends only after the script's processes have joined");
            var retained = model.ConversationMessages.Should().ContainSingle().Subject;
            retained.Outcome.Should().Be(ModelTurnOutcome.Cancelled, model.ConversationStatus);
            retained.AssistantResponse.Should().BeNull();
            transport.Requests.Should().ContainSingle();
            composed.Audit.Events.Where(item => string.Equals(item.ActionId, "script.run", StringComparison.Ordinal))
                .Select(item => item.ReasonCode).Should().Equal(null, "script-cancelled");
        });
    }

    [Fact]
    public async Task The_model_script_tool_is_not_offered_while_PowerShell_is_not_ready()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var scripts = new ScriptFolder();
            using var f = new InteractionStorageFixture();
            f.Time.UseFrozenTimers = true;
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            using var native = ScriptQuestionHost(f);
            await using var transport = new ScriptModelTransport { Offer = false };
            await using var adapter = new BoundedModelTurnAdapter(transport, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
            await using var composed = new Composition(f, adapter: adapter, scriptHost: scripts.Host(), conversationScript: tool =>
                BindScriptQuestions(tool, native, _ => throw new InvalidOperationException("Nothing may be asked."), [], ready: false));
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.ComposerBody = "List my files.";
            await model.SubmitConversationAsync();

            model.ConversationMessages.Should().ContainSingle().Which.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            transport.Requests.Should().ContainSingle();
            transport.Requests[0].Context.SystemPolicy.Should().NotContain(ScriptTool.Id);
        });
    }

    private static NativeQuestionHost ScriptQuestionHost(InteractionStorageFixture f)
    {
        var native = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
        native.BindGate(static () => true);
        native.BindAdmissionRevision(static () => 1);
        native.BindPrivateRevision(static () => 1);
        native.BindCallObservation(static () => new(1, CallState.Clear, false, CallAwareSettings.Default));
        return native;
    }

    // Mirrors the desktop presenter: re-enter the question's own invocation on the UI thread and show the native window.
    private static void BindScriptQuestions(ConversationScriptTool tool, NativeQuestionHost native,
        Func<NativeQuestionViewModel, Task> answer, List<ScriptRunReport> reports, bool ready = true) =>
        tool.BindPresenter(async (review, generation, current, token) =>
        {
            var cause = HostActivity.RequireCurrent();
            return await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                using var presenting = HostActivity.BeginRoot(review.Proposal.Request, HostActivityLayer.Desktop,
                    HostOperation.Presentation, [new ActivityLink(cause.Activity!.Context)]);
                var presentation = await native.RequestScriptPermissionAsync(review, generation, current, async state =>
                {
                    var window = new QuestionWindow(state, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                    try
                    {
                        window.Show();
                        await answer(state);
                    }
                    finally { window.Close(); }
                }, token);
                presenting.Complete(HostOperationOutcome.Completed);
                return presentation;
            });
        }, () => ready, reports.Add);

    private static async Task AnswerAsync(NativeQuestionViewModel state, string choice)
    {
        if (choice is "cancel")
        {
            await state.CancelAsync();
            return;
        }
        await state.ReviewAsync();
        state.Edit(new([choice]));
        await state.SubmitAsync();
    }

    private sealed class ScriptFolder : IDisposable
    {
        internal string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(AppContext.BaseDirectory,
            "model-script-" + Guid.NewGuid().ToString("N"))).FullName;

#if DEBUG
        // Debug builds verify PowerShell only under host recovery tracking, as the desktop owner provides.
        private readonly Kora.Windows.Coordination.DebugOwnerRecovery recovery;

        internal ScriptFolder()
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            recovery = new(RecoveryMarker, identity.User!.Value, Kora.Windows.Coordination.DebugOwnerRecovery.CurrentOwner());
            recovery.Begin();
        }

        private string RecoveryMarker => Path + ".recovery";
#endif

        internal WindowsScriptHost Host() =>
            new(Setup(), TimeProvider.System, NullLogger<WindowsScriptHost>.Instance, Path);

        public void Dispose()
        {
            try { EndRecovery(); }
            finally
            {
                try { Directory.Delete(Path, recursive: true); }
                catch (IOException) { }
            }
        }

#if DEBUG
        private WindowsPowerShellSetupService Setup() => new(recovery);

        // Fails when PowerShell verification work was not joined, as the owner's clean release would.
        private void EndRecovery()
        {
            try { recovery.End(safelyDisposed: true); }
            finally { File.Delete(RecoveryMarker + ".debug-recovery"); }
        }
#else
        private static WindowsPowerShellSetupService Setup() => new();

        private static void EndRecovery()
        {
        }
#endif
    }

    private sealed class ScriptModelTransport(params (string Script, string Purpose)[] scripts) : IModelToolTransport
    {
        internal const string Answer = "Genuine local answer from the script result.";
        private int next;
        internal bool Offer { get; init; } = true;
        internal List<ModelToolRequest> Requests { get; } = [];

        public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
        {
            request.Context.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
            request.Provenance.Selection.Provider.Should().Be(ModelProviderIdentity.Ollama);
            Requests.Add(request);
            request.Context.Tools.Any(tool => string.Equals(tool.Id, ScriptTool.Id, StringComparison.Ordinal)).Should().Be(Offer);
            byte[] wire;
            if (request.Round == 1 && Offer)
            {
                var (script, purpose) = scripts[next++];
                wire = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    kind = "toolCalls",
                    calls = new[] { new { callId = "script_1", capabilityId = ScriptTool.Id, input = new { script, purpose } } },
                });
            }
            else { wire = JsonSerializer.SerializeToUtf8Bytes(new { kind = "answer", answer = Answer }); }
            var message = ModelToolProtocol.ParseAssistant(wire, context: request.Context);
            return Task.FromResult(new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, message,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(message).Length)));
        }

        internal string Result(int index) =>
            Encoding.UTF8.GetString(Requests[index].Messages.OfType<ModelToolResultMessage>().Single().Result.AsSpan());

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
