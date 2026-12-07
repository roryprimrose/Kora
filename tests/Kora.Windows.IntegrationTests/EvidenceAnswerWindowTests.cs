using System.Diagnostics;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Diagnostics;
using Kora.Application.Diagnostics.EvidenceAnswers;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Context.EvidenceAnswers;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EvidenceAnswerWindowTests
{
    [Theory]
    [InlineData("confirm")]
    [InlineData("selection")]
    [InlineData("close")]
    public Task VoiceSearchAndQuestionUseRealNativeControllerWithoutContentSpeech(string change) =>
        HeadlessSession.RunAsync(async () =>
        {
            var speech = new ExternalBrowserTests.BrowserSpeech();
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true)
            { SpeechOverride = speech };
            await native.InitializeAsync();
            native.Main.BindClipboardOwnershipGate(static () => true);
            await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
            using var f = new Fixture();
            f.MorePages = true;
            f.BeforeRead = () => speech.Text.Should().Contain("Selected conversation");
            using var sessions = new SessionsWindowController(native.Main, native.Sessions, native.Evidence,
                native.Access, NullLogger<SessionsViewModel>.Instance);
            sessions.Bind();
            await SendEvidenceVoice(native, "search evidence log", "Evidence voice operation unavailable");
            f.Reads.Should().Be(0);
            var selectedSession = await native.Sessions.CreateAsync(new("Selected conversation"), RequestOrigin.LocalUi, native.Token);
            var other = await native.Sessions.CreateAsync(new("Other conversation"), RequestOrigin.LocalUi, native.Token);
            SessionsWindow? sessionWindow = null;
            using var sessionOpened = Window.WindowOpenedEvent.AddClassHandler<SessionsWindow>((value, _) => sessionWindow = value);
            sessions.Open();
            var sessionModel = (SessionsViewModel)sessionWindow!.DataContext!;
            await sessionModel.RefreshAsync();
            var selected = sessionModel.Sessions.Single(entry => entry.Authority.SessionId == selectedSession.Authority.SessionId);
            await sessionModel.SelectAsync(selected);
            var workflow = new EvidenceAnswerWorkflow(f, f, f, f, f.Time, NullLogger<EvidenceAnswerWorkflow>.Instance);
            using var controller = new EvidenceWindowController(native.Main,
                new(f, f, f.Time, NullLogger<DurableEvidenceQuery>.Instance), f,
                NullLogger<EvidenceViewModel>.Instance, f, workflow, f.Time);
            EvidenceWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<EvidenceWindow>((value, _) => window = value);
            controller.Bind();
            try
            {
                await SendEvidenceVoice(native, "search evidence log", "Evidence log:");
                f.Model.Close();
                f.Model = (EvidenceViewModel)window!.DataContext!;
                f.Model.Source.Should().Be(EvidenceSource.Log);
                f.Reads.Should().Be(1);
                f.Model.SessionFilter.Should().Be(selected.Authority.SessionId.Value.ToString("D"));
                f.Queries.Single().SessionId.Should().Be(selected.Authority.SessionId);
                speech.Text.Should().Contain("1 records");
                f.Model.IsVoiceLogPage(selected.Authority.SessionId).Should().BeTrue(f.Model.Status);
                await SendEvidenceVoice(native, "next evidence page", "Evidence log:", f.Model);
                f.Queries.Should().HaveCount(2).And.OnlyContain(query => query.SessionId == selected.Authority.SessionId);
                f.Model.SessionFilter.Should().Be(selected.Authority.SessionId.Value.ToString("D"));
                f.Model.CanNext.Should().BeFalse();
                await SendEvidenceVoice(native, "evidence question Original private question?", "Readback complete");
                f.Model.AnswerQuestion.Should().Be("Original private question?");
                f.Model.CanConfirmEvidenceAnswer.Should().BeTrue();
                f.Calls.Should().Be(0);
                speech.Text.Should().Contain("NEW Local context conversation")
                    .And.NotContain(f.Record.Text).And.NotContain(f.Model.AnswerQuestion);
                if (change is "selection")
                {
                    await sessionModel.SelectAsync(other);
                    await sessionModel.SelectAsync(selected);
                }
                if (change is "close")
                {
                    sessionWindow.Close();
                    sessions.Open();
                    var replacement = (SessionsViewModel)sessionWindow.DataContext!;
                    replacement.Should().NotBeSameAs(sessionModel);
                    await replacement.RefreshAsync();
                    await replacement.SelectAsync(replacement.Sessions.Single(entry =>
                        entry.Authority.SessionId == selected.Authority.SessionId));
                }
                await SendEvidenceVoice(native, "confirm evidence answer",
                    change is "confirm" ? "Local evidence answer:" : "Evidence voice operation unavailable");
                f.Calls.Should().Be(change is "confirm" ? 1 : 0);
                if (change is "confirm")
                {
                    f.Model.AnswerText.Should().Be("Validated cited answer.");
                    f.AuditEvents.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
                    f.Model.CanConfirmEvidenceAnswer.Should().BeFalse();
                }
                f.Reads.Should().Be(2);
                speech.Text.Should().NotContain("Validated cited answer.");
            }
            finally { window?.Close(); sessionWindow.Close(); }
        });

    private static async Task SendEvidenceVoice(NativeUxFixtureSession native, string phrase, string outcome,
        EvidenceViewModel? model = null)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(native.Main.Transcript)
                && native.Main.Transcript.StartsWith(outcome, StringComparison.Ordinal)) { completed.TrySetResult(); }
        }
        native.Main.PropertyChanged += Changed;
        try
        {
            await ExternalBrowserTests.SendBrowserVoice(native, "Kora, " + phrase);
            try { await completed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken); }
            catch (TimeoutException exception)
            { throw new InvalidOperationException("Evidence voice did not reach its expected outcome: "
                + native.Main.Transcript + ". Evidence: " + model?.Status, exception); }
        }
        finally { native.Main.PropertyChanged -= Changed; }
    }

    [Fact]
    public Task VoiceLogReaderPreservesExactSessionAndRefusesMissingContinuation() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            f.Model.SafeText = "old";
            f.Model.SessionFilter = Guid.NewGuid().ToString("D");
            f.Model.Source = EvidenceSource.Audit;
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            var session = new HostId<SessionIdentity>(Guid.NewGuid());
            (await f.Model.ReadLogAsync(false, session, () => true, () => true)).Should().BeTrue();
            f.Model.Source.Should().Be(EvidenceSource.Log);
            f.Model.SafeText.Should().BeEmpty();
            f.Model.SessionFilter.Should().Be(session.Value.ToString("D"));
            var next = () => f.Model.ReadLogAsync(true, session, () => true, () => true);
            await next.Should().ThrowAsync<InvalidOperationException>();
            f.Reads.Should().Be(1);
        });

    [Fact]
    public async Task NativeSearchReviewSeparateConfirmationFullContextCitationsAndOneShotResult()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var window = new EvidenceWindow(f.Model);
            window.Show();
            try
            {
                await f.Model.SearchAsync();
                f.Reads.Should().Be(1);
                window.FindControl<Expander>("AskEvidence")!.IsExpanded = true;
                window.UpdateLayout();
                var question = window.GetVisualDescendants().OfType<TextBox>().Single(control =>
                    string.Equals(AutomationProperties.GetName(control), "Original question about this exact diagnostic page", StringComparison.Ordinal));
                question.Text = "What was recorded?";
                f.Model.AnswerQuestion.Should().Be(question.Text);
                f.Model.CanConfirmEvidenceAnswer.Should().BeFalse();
                f.Calls.Should().Be(0);
                FindButton(window, "Review complete page and question").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                f.Model.CanConfirmEvidenceAnswer.Should().BeTrue();
                f.Model.AnswerReviewText.Should().Contain(f.Model.ResultText).And.Contain("What was recorded?")
                    .And.Contain(EvidenceAnswerResponse.Policy).And.Contain("NEW Local context conversation");
                f.PolicyCalls.Should().Be(0);
                f.Calls.Should().Be(0);
                var records = window.GetVisualDescendants().OfType<ComboBox>().Single(control =>
                    string.Equals(AutomationProperties.GetName(control), "Exact stable record citations in the reviewed page", StringComparison.Ordinal));
                records.SelectedItem = f.Record.Reference.Citation;
                FindButton(window, "Show exact inert record (no source read)").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                f.Model.AnswerCitationText.Should().Contain("private native diagnostic");
                var confirm = FindButton(window, "Confirm one tool-free local answer in a new conversation");
                await ((AsyncCommand)confirm.Command!).ExecuteAsync();
                f.Model.AnswerStatus.Should().Contain("Succeeded").And.Contain("Actual durable");
                f.Model.AnswerText.Should().Be("Validated cited answer.");
                f.Model.CanConfirmEvidenceAnswer.Should().BeFalse();
                await f.Model.ConfirmEvidenceAnswerAsync();
                f.Calls.Should().Be(1);
                f.Reads.Should().Be(1, "review, answer and inert citation navigation must never reread evidence");
                f.Model.ShowEvidenceAnswerCitation(f.Record.Reference.Citation);
                f.Model.AnswerCitationText.Should().Contain("private native diagnostic");
                f.Model.AnswerQuestion = "Changed original";
                f.Model.AnswerText.Should().BeEmpty();
                f.Model.AnswerReviewText.Should().BeEmpty();
                f.Model.AnswerCitationText.Should().BeEmpty();
            }
            finally { window.Close(); }
            f.Model.AnswerQuestion.Should().BeEmpty();
        });
    }

    [Theory]
    [InlineData("question")]
    [InlineData("filter")]
    [InlineData("source")]
    [InlineData("page")]
    [InlineData("owner")]
    [InlineData("privacy")]
    [InlineData("control")]
    [InlineData("cancel")]
    [InlineData("close")]
    [InlineData("deadline")]
    public async Task ReviewAndInFlightRevocationSuppressLateOutputAndWaitForIgnoringDependency(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var window = new EvidenceWindow(f.Model);
            window.Show();
            try
            {
                await f.Model.SearchAsync();
                f.Model.AnswerQuestion = "What happened?";
                f.Model.ReviewEvidenceAnswer();
                var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var join = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                f.Hold = () => release.Task;
                f.Join = () => join.Task;
                var operation = f.Model.ConfirmEvidenceAnswerAsync();
                f.Calls.Should().Be(1);
                switch (change)
                {
                    case "question": f.Model.AnswerQuestion = "Changed"; break;
                    case "filter": f.Model.SafeText = "changed"; break;
                    case "source": f.Model.Source = EvidenceSource.Audit; break;
                    case "page": await f.Model.SearchAsync(); break;
                    case "owner": f.Host = false; break;
                    case "privacy": f.CanInspect = false; break;
                    case "control": f.ControlRevision++; break;
                    case "deadline": f.Time.Now = f.Time.Now.AddMinutes(3); break;
                    case "cancel": f.Model.CancelEvidenceAnswer(); break;
                    case "close": window.Close(); break;
                }

                f.Model.RefreshEvidenceAnswerAdmission();
                f.Token.IsCancellationRequested.Should().BeTrue();
                operation.IsCompleted.Should().BeFalse();
                f.Model.IsAnswering.Should().BeTrue();
                release.SetResult();
                await f.JoinEntered.Task;
                operation.IsCompleted.Should().BeFalse();
                join.SetResult();
                await operation;
                f.Model.IsAnswering.Should().BeFalse();
                f.Model.AnswerText.Should().BeEmpty();
                f.Model.AnswerReviewText.Should().BeEmpty();
                f.Model.AnswerCitations.Should().BeEmpty();
                f.Model.AnswerCitationText.Should().BeEmpty();
                f.Calls.Should().Be(1);
                if (change is "privacy" or "close") { f.Model.AnswerQuestion.Should().BeEmpty(); }
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("question")]
    [InlineData("filter")]
    [InlineData("source")]
    [InlineData("page")]
    [InlineData("owner")]
    [InlineData("privacy")]
    [InlineData("control")]
    [InlineData("deadline")]
    [InlineData("close")]
    public async Task RetirementClearsDisclosureBeforeFailingCancellationCallbacksAndRetainsJoinOwnership(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Model.SearchAsync();
            f.Model.AnswerQuestion = "What happened?";
            f.Model.ReviewEvidenceAnswer();
            f.Model.ShowEvidenceAnswerCitation(f.Record.Reference.Citation);
            f.Model.AnswerReviewText.Should().NotBeEmpty();
            f.Model.AnswerCitationText.Should().NotBeEmpty();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var join = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Hold = () => release.Task;
            f.Join = () => join.Task;
            var operation = f.Model.ConfirmEvidenceAnswerAsync();
            var callbackSawRetiredDisclosure = false;
            using var registration = f.Token.Register(() =>
            {
                callbackSawRetiredDisclosure = f.Model.AnswerReviewText.Length == 0
                    && f.Model.AnswerCitations.Count == 0 && f.Model.AnswerCitationText.Length == 0
                    && !f.Model.CanConfirmEvidenceAnswer;
                f.Model.CancelEvidenceAnswer();
                throw new InvalidOperationException("Private cancellation subscriber failure.");
            });
            try
            {
                Func<Task> retire = async () =>
                {
                    switch (change)
                    {
                        case "cancel": f.Model.CancelEvidenceAnswer(); break;
                        case "question": f.Model.AnswerQuestion = "Changed"; break;
                        case "filter": f.Model.SafeText = "changed"; break;
                        case "source": f.Model.Source = EvidenceSource.Audit; break;
                        case "page": await f.Model.SearchAsync(); break;
                        case "owner": f.Host = false; f.Model.RefreshEvidenceAnswerAdmission(); break;
                        case "privacy": f.CanInspect = false; f.Model.RefreshEvidenceAnswerAdmission(); break;
                        case "control": f.ControlRevision++; f.Model.RefreshEvidenceAnswerAdmission(); break;
                        case "deadline": f.Time.Now = f.Time.Now.AddMinutes(3); f.Model.RefreshEvidenceAnswerAdmission(); break;
                        case "close": f.Model.Close(); break;
                    }
                };
                await retire.Should().NotThrowAsync();
                callbackSawRetiredDisclosure.Should().BeTrue();
                f.Token.IsCancellationRequested.Should().BeTrue();
                f.Model.AnswerReviewText.Should().BeEmpty();
                f.Model.AnswerCitations.Should().BeEmpty();
                f.Model.AnswerCitationText.Should().BeEmpty();
                f.Model.AnswerText.Should().BeEmpty();
                f.Model.CanConfirmEvidenceAnswer.Should().BeFalse();
                f.Model.CanReviewEvidenceAnswer.Should().BeFalse();
                if (change is "filter" or "source" or "privacy" or "close")
                {
                    f.Model.ResultText.Should().BeEmpty();
                    f.Model.Records.Should().BeEmpty();
                }
                await f.Model.ConfirmEvidenceAnswerAsync();
                f.Calls.Should().Be(1);
                f.Reads.Should().Be(change is "page" ? 2 : 1);
                f.Model.IsAnswering.Should().BeTrue();
                operation.IsCompleted.Should().BeFalse();
                release.SetResult();
                await f.JoinEntered.Task;
                f.Model.IsAnswering.Should().BeTrue();
                operation.IsCompleted.Should().BeFalse();
                f.AuditEvents.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested);
                join.SetResult();
                await operation;
                f.Model.IsAnswering.Should().BeFalse();
                f.Model.AnswerText.Should().BeEmpty();
                f.Model.AnswerReviewText.Should().BeEmpty();
                f.Model.AnswerCitationText.Should().BeEmpty();
                f.Calls.Should().Be(1);
                f.Reads.Should().Be(change is "page" ? 2 : 1);
                f.AuditEvents.Select(item => item.Outcome).Should().Equal(
                    SecurityAuditOutcome.Requested, SecurityAuditOutcome.Cancelled);
            }
            finally
            {
                release.TrySetResult();
                join.TrySetResult();
                await operation;
            }
        });
    }

    [Theory]
    [InlineData("empty", "NoEvidence")]
    [InlineData("partial", "Unavailable")]
    [InlineData("omitted", "Unavailable")]
    [InlineData("invalid-question", "Unavailable")]
    [InlineData("source", "Unavailable")]
    public async Task InvalidOrUnsupportedReviewDoesNotCallSourcePolicyOrModel(string mode, string expected)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture { Mode = mode };
            await f.Model.SearchAsync();
            f.Model.AnswerQuestion = mode is "invalid-question" ? new string('x', 257) : "What happened?";
            if (mode is "source") { f.Model.Source = EvidenceSource.Audit; }
            f.Model.ReviewEvidenceAnswer();
            f.Model.AnswerStatus.Should().Contain(expected);
            await f.Model.ConfirmEvidenceAnswerAsync();
            f.PolicyCalls.Should().Be(0);
            f.Calls.Should().Be(0);
            f.Model.Close();
        });
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("control")]
    [InlineData("privacy")]
    [InlineData("source")]
    [InlineData("filter")]
    [InlineData("question")]
    [InlineData("cancel")]
    [InlineData("close")]
    public async Task ChangedReviewCannotStartAnyModelOrDurableConversation(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Model.SearchAsync();
            f.Model.AnswerQuestion = "Question?";
            f.Model.ReviewEvidenceAnswer();
            switch (change)
            {
                case "owner": f.Host = false; break;
                case "control": f.ControlRevision++; break;
                case "privacy": f.CanInspect = false; break;
                case "source": f.Model.Source = EvidenceSource.Audit; break;
                case "filter": f.Model.SafeText = "changed"; break;
                case "question": f.Model.AnswerQuestion = "changed"; break;
                case "cancel": f.Model.CancelEvidenceAnswer(); break;
                case "close": f.Model.Close(); break;
            }
            await f.Model.ConfirmEvidenceAnswerAsync();
            f.Model.CanConfirmEvidenceAnswer.Should().BeFalse();
            f.Model.AnswerReviewText.Should().BeEmpty();
            f.PolicyCalls.Should().Be(0);
            f.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(RequestOrigin.HostSystem)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task AmbientNonOriginalOriginCannotBeRewrittenIntoLocalConfirmation(RequestOrigin origin)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Model.SearchAsync();
            f.Model.AnswerQuestion = "Question?";
            f.Model.ReviewEvidenceAnswer();
            using var scope = HostActivity.BeginRoot(HostRequest.Create(origin),
                HostActivityLayer.Application, HostOperation.Request);
            await f.Model.ConfirmEvidenceAnswerAsync();
            f.Model.AnswerStatus.Should().Contain("Denied");
            f.Calls.Should().Be(0);
            f.Model.ReviewEvidenceAnswer();
            f.Model.AnswerStatus.Should().Contain("Denied");
            f.Model.AnswerReviewText.Should().BeEmpty();
        });
    }

    private static Button FindButton(Window window, string content) => window.GetVisualDescendants().OfType<Button>()
        .Single(control => string.Equals(control.Content as string, content, StringComparison.Ordinal));

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Fixture : IDisposable, IEvidenceReader, IEvidenceQueryAccess, ISessionWorkspaceAccess,
        IEvidenceAnswerSourceUsePolicy, IEvidenceAnswerConversation, ISecurityAuditLog
    {
        private readonly ActivityListener listener = new()
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        internal Fixture()
        {
            ActivitySource.AddActivityListener(listener);
            Record = new(new(EvidenceSource.Log, new(Guid.NewGuid())), Time.Now, Time.Now.AddHours(1),
                EvidenceSegmentStatus.Present, HostRequest.Create(RequestOrigin.HostSystem), null, null, null,
                "Information", "Example", 42, "private native diagnostic", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                null, null, []);
            Model = new(new DurableEvidenceQuery(this, this, Time, NullLogger<DurableEvidenceQuery>.Instance),
                () => CanInspect, NullLogger<EvidenceViewModel>.Instance) { Source = EvidenceSource.Log };
            Model.BindEvidenceAnswers(new(this, this, this, this, Time, NullLogger<EvidenceAnswerWorkflow>.Instance),
                () => () => Host, () => ControlRevision, Time);
        }
        internal Clock Time { get; } = new();
        internal EvidenceRecord Record { get; }
        internal EvidenceViewModel Model { get; set; }
        internal string? Mode { get; init; }
        internal bool Host { get; set; } = true;
        public bool CanInspect { get; set; } = true;
        public bool CanControl => Host;
        public long ControlRevision { get; set; }
        internal int Reads { get; private set; }
        internal Action? BeforeRead { get; set; }
        internal bool MorePages { get; set; }
        internal List<EvidenceQuery> Queries { get; } = [];
        internal int Calls { get; private set; }
        internal int PolicyCalls { get; private set; }
        internal CancellationToken Token { get; private set; }
        internal Func<Task>? Hold { get; set; }
        internal Func<Task>? Join { get; set; }
        internal TaskCompletionSource JoinEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<SecurityAuditEvent> AuditEvents { get; } = [];
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Reads++;
            BeforeRead?.Invoke();
            Queries.Add(query);
            var record = Mode is "omitted" ? Record with { ContentOmitted = true } : Record;
            if (query.SessionId is { } session)
            { record = record with { Host = new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.HostSystem) }; }
            return ValueTask.FromResult(new EvidenceReadBatch(new(1, 0, 0, 0), Mode is "empty" ? []
                : [new(new(0, EvidenceSource.Log, Record.Reference.Id.Value.ToString("D"), 0), record)],
                null, MorePages && checkpoint is null, false, Mode is "partial" ? EvidencePageStatus.Partial : null));
        }
        public Task<EvidenceSourceUseDecision> AdmitAsync(EvidenceAnswerReview review, CancellationToken token)
        {
            PolicyCalls++;
            return Task.FromResult(EvidenceSourceUseDecision.Allowed);
        }
        public async Task<ConversationSubmissionReceipt> SubmitAsync(EvidenceAnswerReview review, Func<bool> current,
            Func<CancellationToken, Task> validate, CancellationToken token)
        {
            Calls++;
            Token = token;
            review.Page.Should().Be(Model.ResultText);
            review.Records.Keys.Should().Equal(Record.Reference.Citation);
            await validate(token);
            if (Hold is not null) { await Hold(); }
            var request = new HostRequest(new(Guid.NewGuid()), review.Destination.SessionId, new(Guid.NewGuid()), review.Original.Origin);
            var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
            return new(new(request, new(1), 1, 3, Time.Now, review.Question, ModelTurnOutcome.Succeeded, ModelTurnReason.None)
            {
                Version = 2, Execution = provenance, ExecutionMetadataRevision = 0,
                AssistantResponse = new(provenance, "Validated cited answer."),
            }, new(request, new(3), HostTaskState.Succeeded));
        }
        public async Task JoinAsync()
        {
            JoinEntered.TrySetResult();
            if (Join is not null) { await Join(); }
        }
        public void Write(SecurityAuditEvent auditEvent) => AuditEvents.Add(auditEvent);
        public void Dispose() { Model.Close(); listener.Dispose(); }
    }
}
