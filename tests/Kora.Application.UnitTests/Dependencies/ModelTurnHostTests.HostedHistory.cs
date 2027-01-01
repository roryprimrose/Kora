using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Providers;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public async Task CopilotConversationBudgetAdmitsExactCumulativeBoundaryAndDeniesOverflowBeforeSend(int excessBytes)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new BudgetedCopilotRuntime(excessBytes);
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var host = f.CopilotProfiles(runtime, reviews);
        var context = new HostedConversationHistoryContext(f.Request, "what version is this", f.Time.Now,
            f.Time.Now.AddMinutes(1), ModelToolMode.InteractiveConversation).Context;
        var turn = (await host.AdmitCopilotAsync(reviews.PrepareTurn(context, Profile(ProviderService.Copilot)), Token)).Turn!;
        var result = await host.RunAsync(turn, Token);
        result.Outcome.Should().Be(excessBytes > 0 ? ModelTurnOutcome.DeniedEgress : ModelTurnOutcome.Succeeded);
        result.Response?.Answer.Should().Be(excessBytes > 0 ? null : "The observed version is 1.0.");
        runtime.Budgets.Should().Equal(716_800, 358_400);
        runtime.Sends.Should().Be(excessBytes > 0 ? 1 : 2);
        runtime.Disposed.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

    private sealed class BudgetedCopilotRuntime(int excessBytes) : ICopilotToolTurnRuntime
    {
        private bool opened;
        public bool IsQuiescent => !opened || Disposed;
        internal List<int> Budgets { get; } = [];
        internal int Sends { get; private set; }
        internal bool Disposed { get; private set; }

        public Task<CopilotTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<CancellationToken, ValueTask<bool>> current,
            Func<string, string, CancellationToken, ValueTask<Kora.Core.Tools.CapabilityReply>> invokeTool,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admitTransmission, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The budget test requires the canonical tool transport.");

        public Task<IModelToolTransport?> OpenToolTurnAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
        {
            opened = true;
            return Task.FromResult<IModelToolTransport?>(new Transport(this, profile, admit, excessBytes));
        }

        private sealed class Transport(BudgetedCopilotRuntime owner, ProviderProfileTuple profile,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit, int excessBytes) : IModelToolTransport
        {
            public async Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken cancellationToken)
            {
                owner.Budgets.Add(request.Budget.InputUtf8Bytes);
                var charge = 358_400 + (owner.Budgets.Count == 2 ? excessBytes : 0);
                if (charge > request.Budget.InputUtf8Bytes
                    || !await admit(new(request.Provenance, profile, new("https://api.githubcopilot.com/chat/completions"),
                        ModelToolProtocol.SerializeRequest(request)), cancellationToken))
                { return new(ModelTurnOutcome.DeniedEgress, request.Provenance); }
                owner.Sends++;
                var reply = ToolTransport.Reply(request, owner.Budgets.Count == 1 ? VersionCall : FinalAnswer);
                return reply with { Usage = new(charge, reply.Usage!.OutputUtf8Bytes) };
            }

            public ValueTask DisposeAsync()
            {
                owner.Disposed = true;
                return ValueTask.CompletedTask;
            }
        }
    }

    [Theory]
    [InlineData("configuration")]
    [InlineData("sessions")]
    [InlineData("request")]
    [InlineData("context")]
    [InlineData("private")]
    [InlineData("stopped")]
    [InlineData("completed")]
    [InlineData("held")]
    [InlineData("inactive")]
    [InlineData("session")]
    [InlineData("privacy")]
    [InlineData("unset")]
    [InlineData("local")]
    [InlineData("catalogue")]
    [InlineData("changed-observation")]
    [InlineData("missing-registration")]
    [InlineData("wrong-adapter")]
    [InlineData("wrong-selection")]
    [InlineData("expired-registration")]
    [InlineData("registration-profile-drift")]
    [InlineData("registration-privacy")]
    public async Task ClaudeHistoryPreparationRejectsUnavailableOrChangedAuthorityWithoutProviderExecution(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new ClaudeRuntime();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var source = new RegistrationSource
        {
            Resolve = (selection, _, _) =>
            {
                if (fault is "registration-profile-drift") { f.ProfilePreferences.Value = new(ProviderService.Unset, []); }
                if (fault is "registration-privacy") { f.CanControl = false; }
                return Task.FromResult<ModelProviderRegistration?>(fault is "missing-registration" ? null
                    : new(fault is "wrong-selection" ? ModelProviderSelection.CopilotCandidate : selection,
                        Fixture.Gates(selection),
                        fault is "expired-registration" ? f.Time.Now : f.Time.Now.AddMinutes(5), fault is "wrong-adapter" ? f.Adapter
                            : new ClaudeModelTurnAdapter(runtime, reviews, f.Time, NullLogger<BoundedModelTurnAdapter>.Instance)));
            },
        };
        var host = f.ClaudeProfiles(runtime, reviews, fault is not "configuration", fault is not "sessions",
            registrationSource: source);
        var context = new HostedConversationHistoryContext(
            fault is "request" ? HostRequest.Create(RequestOrigin.LocalUi) : f.Request, "new question",
            f.Time.Now, f.Time.Now.AddMinutes(1), ModelToolMode.InteractiveConversation).Context;
        if (fault is "context") { context = f.Context(); }
        if (fault is "private") { f.CanControl = false; }
        if (fault is "stopped") { root.Activity!.Stop(); System.Diagnostics.Activity.Current = root.Activity; }
        if (fault is "completed") { root.Complete(HostOperationOutcome.Completed); }
        if (fault is "held") { f.SessionProfileHeld = true; }
        if (fault is "inactive") { f.Session = f.Session with { IsActive = false }; }
        if (fault is "session") { f.Session = f.Session with { SessionId = new(Guid.NewGuid()) }; }
        if (fault is "privacy") { f.AfterProfileRead = () => f.CanControl = false; }
        if (fault is "unset") { f.ProfilePreferences.Value = new(ProviderService.Unset, []); }
        if (fault is "local") { f.ProfilePreferences.Value = new(ProviderService.Local, [Profile(ProviderService.Local)]); }
        if (fault is "catalogue") { f.ProfileCatalogue.Status = ProviderCatalogueStatus.Unavailable; }
        if (fault is "changed-observation") { f.ProfileCatalogue.AfterObservation = () => f.CanControl = false; }
        await host.Invoking(value => value.PrepareClaudeHistoryInputBudgetAsync(context, static () => null, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        runtime.Calls.Should().Be(0);
        runtime.Sends.Should().BeEmpty();
    }

    [Theory]
    [InlineData("invalid-bytes")]
    [InlineData("private-before")]
    [InlineData("profile-before")]
    [InlineData("session-before")]
    [InlineData("foreign-request")]
    [InlineData("private-after")]
    [InlineData("profile-after")]
    [InlineData("session-after")]
    public async Task ClaudeHistoryMeasurementRejectsInvalidOrStalePreparationWithoutProviderExecution(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new ClaudeRuntime();
        var host = f.ClaudeProfiles(runtime, new(f, f.Time));
        var context = new HostedConversationHistoryContext(f.Request, "new question", f.Time.Now, f.Time.Now.AddMinutes(1),
            ModelToolMode.InteractiveConversation).Context;
        var budget = await host.PrepareClaudeHistoryInputBudgetAsync(context, static () => null, Token);
        if (fault is "private-before") { f.CanControl = false; }
        if (fault is "profile-before") { f.ProfilePreferences.Value = new(ProviderService.Unset, []); }
        if (fault is "session-before") { f.SessionProfileRevision++; }
        if (fault is "foreign-request")
        { context = new HostedConversationHistoryContext(HostRequest.Create(RequestOrigin.LocalUi), "foreign question",
            f.Time.Now, f.Time.Now.AddMinutes(1), ModelToolMode.InteractiveConversation).Context; }
        runtime.HistoryInputBytes = candidate =>
        {
            if (fault is "private-after") { f.CanControl = false; }
            if (fault is "profile-after") { f.ProfilePreferences.Value = new(ProviderService.Unset, []); }
            if (fault is "session-after") { f.SessionProfileRevision++; }
            return fault is "invalid-bytes" ? 0 : candidate.Serialize().Length;
        };
        await budget.Invoking(value => value.Measure(context, Token)).Should().ThrowAsync<InvalidOperationException>();
        runtime.Calls.Should().Be(0);
        runtime.Sends.Should().BeEmpty();
    }

    [Fact]
    public async Task ClaudeHistoryCannotUseARuntimeWithoutLocalExactPreparation()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new ClaudeRuntime();
        var adapter = new ClaudeModelTurnAdapter(new ClaudeRuntimeWithoutHistoryPreparation(runtime),
            new(f, f.Time), f.Time, NullLogger<BoundedModelTurnAdapter>.Instance);
        var context = new HostedConversationHistoryContext(f.Request, "new question", f.Time.Now, f.Time.Now.AddMinutes(1)).Context;
        await adapter.Invoking(value => value.MeasureHistoryInputAsync(ModelProviderSelection.CopilotCandidate,
            Profile(ProviderService.Claude), context, Token)).Should().ThrowAsync<InvalidOperationException>();
        runtime.Calls.Should().Be(0);
    }

    private sealed class ClaudeRuntimeWithoutHistoryPreparation(ClaudeRuntime inner) : IClaudeTurnRuntime
    {
        public bool IsQuiescent => inner.IsQuiescent;
        public Task<ClaudeTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<ClaudeTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token) =>
            inner.RunAsync(provenance, profile, context, admit, current, token);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task ClaudeHistoryOmitsOlderWholeMessagesThatExceedTheExactPhysicalInputBudget(int measuredBytesPerEnvelopeByte)
    {
        using var f = new Fixture();
        // Compact catalogue references leave room for eight 3200-character messages within one history envelope.
        const int bodyLength = 3200;
        var messages = Enumerable.Range(1, 8).Select(sequence => Earlier(f, sequence) with
        { Body = new string((char)('a' + sequence), bodyLength) }).ToArray();
        foreach (var message in messages) { f.HistoryMessages[message.Request.RequestId] = message; }
        f.AfterRetain = () => f.Retained = f.Retained! with { Sequence = 9 };
        f.HostedHistoryPage = (_, cursor, limit) => new(f.Session, 19, 9,
            [.. messages.Append(f.Retained!).Where(item => item.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        // The fake provider preparation charges two or four physical bytes per envelope byte (body, count body, escaping).
        var runtime = new ClaudeRuntime { HistoryInputBytes = context => context.Serialize().Length * measuredBytesPerEnvelopeByte };
        var host = f.ClaudeProfiles(runtime, new(f, f.Time));
        await using var service = f.ConversationService(host, execution: host);
        var receipt = await service.SubmitAsync(new(f.Session, null), "new question", () => true, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var context = runtime.Context!;
        var measured = runtime.HistoryInputBytes(context);
        measured.Should().BeLessThanOrEqualTo(SessionConversationService.ClaudeToolHistoryInputUtf8Bytes);
        var sequences = context.Evidence.Select(item =>
        {
            using var content = JsonDocument.Parse(item.Content);
            content.RootElement.GetProperty("Body").GetString()!.Length.Should().Be(bodyLength);
            return content.RootElement.GetProperty("Sequence").GetInt64();
        }).ToArray();
        sequences.Should().Equal(Enumerable.Range(9 - sequences.Length, sequences.Length).Select(value => (long)value));
        if (measuredBytesPerEnvelopeByte == 2)
        {
            // A near-complete history envelope now fits beside the tool declarations, beyond the shared 32 KiB input.
            sequences.Should().HaveCount(8);
            context.Serialize().Length.Should().BeGreaterThan(ModelContextEnvelope.MaximumInputUtf8Bytes * 9 / 10);
            measured.Should().BeGreaterThan(ModelContextEnvelope.MaximumInputUtf8Bytes);
            return;
        }
        sequences.Length.Should().BeInRange(1, 7);
        var next = new HostedConversationHistoryContext(context.Request, context.UserRequest, context.CreatedAt,
            context.ExpiresAt, ModelToolMode.InteractiveConversation);
        foreach (var item in messages.Where(message => message.Sequence >= 9 - sequences.Length - 1).Reverse())
        { next.Include(new(item, ConversationHistoryRole.User)).Should().BeTrue(); }
        runtime.HistoryInputBytes(next.Context).Should().BeGreaterThan(SessionConversationService.ClaudeToolHistoryInputUtf8Bytes,
            "the next older whole message would exceed the exact measured first-round history budget");
    }

    [Fact]
    public async Task ClaudeOrdinarySubmitWithIncludedHistoryResumesTheSameTurnAfterOneClarification()
    {
        using var f = new Fixture();
        var earlier = Earlier(f, 1) with { Body = new string('a', 1000) };
        f.HistoryMessages[earlier.Request.RequestId] = earlier;
        f.AfterRetain = () => f.Retained = f.Retained! with { Sequence = 2 };
        f.HostedHistoryPage = (_, cursor, limit) => new(f.Session, 4, 2,
            [.. new[] { earlier, f.Retained! }.Where(item => item.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        var runtime = new ClaudeRuntime(interactiveQuestion: true);
        var host = f.ClaudeProfiles(runtime, new(f, f.Time));
        await using var service = QuestionService(f, host);
        var asks = 0;
        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "new Claude question", static () => true, Token,
            questionPresenter: async (request, _, spec, expiry, _, token) =>
            {
                asks++;
                f.Questions.Change(snapshot => snapshot with { Intent = f.Task!.Task, Session = f.Session });
                var questions = new Kora.Application.Interaction.HostQuestionService(f.Questions, f.Time);
                var initial = (await questions.CreateAsync(request, spec, expiry, token)).Question!;
                return new(initial, await questions.SubmitAsync(initial.Key, new(["option-1"]), RequestOrigin.LocalUi, token));
            });
        var receipt = (await submitted.Completion.WaitAsync(Token)).RequireReceipt();
        asks.Should().Be(1);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse!.Body.Should().Be("The observed version is 1.0.");
        runtime.Context!.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
        runtime.Context.Evidence.Should().ContainSingle()
            .Which.Disclosure.Should().Be(ModelEvidenceDisclosure.HostedEligible);
        f.Questions.Commits.Should().Contain(commit => commit.Audit.ActionId == "question.continue");
        f.Questions.Snapshot.Grants.Should().BeEmpty();
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(ModelProviderMode.LocalOnly)]
    [InlineData(ModelProviderMode.LocalFirst)]
    public async Task LocalRoutesDoNotReadOrIncludeEarlierConversationHistory(ModelProviderMode mode)
    {
        using var f = new Fixture();
        Earlier(f);
        f.HostedHistoryPage = (_, _, _) => throw new InvalidOperationException("Local turns must not read hosted history.");
        var host = QualifiedHistoryHost(f);
        f.ProviderPreferences.Mode = mode;
        await using var service = f.ConversationService(host, execution: host);
        var receipt = await service.SubmitAsync(new(f.Session, null), "original local request", () => true, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        using var wire = JsonDocument.Parse(f.Adapter.Wire!);
        wire.RootElement.GetProperty("Evidence").GetArrayLength().Should().Be(0);
        f.HistoryReads.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ForeignHistorySnapshotOrRecordCannotReachTheHostedProvider(bool snapshot)
    {
        using var f = new Fixture();
        var source = Earlier(f);
        var request = new HostRequest(source.Request.RequestId, new(Guid.NewGuid()), source.Request.TaskId, source.Request.Origin);
        var provenance = source.Execution! with { Request = request };
        var foreign = source with { Request = request, Execution = provenance, AssistantResponse = new(provenance, "foreign private answer") };
        f.AfterRetain = () => f.Retained = f.Retained! with { Sequence = 2 };
        f.HostedHistoryPage = (_, cursor, limit) => new(snapshot ? f.Session with { SessionId = request.SessionId } : f.Session,
            4, 2, [.. new[] { foreign, f.Retained! }.Where(item => item.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        await using var service = f.ConversationService(host, execution: host);
        var receipt = await service.SubmitAsync(new(f.Session, null), "new question", () => true, Token);
        receipt.Message.Outcome.Should().Be(snapshot ? ModelTurnOutcome.Denied : ModelTurnOutcome.Unknown);
        receipt.Message.Reason.Should().Be(snapshot ? ModelTurnReason.HostAdmissionClosed : ModelTurnReason.InvalidProviderResponse);
        receipt.Message.AssistantResponse.Should().BeNull();
        runtime.Calls.Should().Be(0);
        runtime.Transmissions.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettingsHostedSubmitIncludesWholeSameSessionHistoryAndExcludesHostAndUnknownLocalAnswers(bool claude)
    {
        using var f = new Fixture();
        var first = Earlier(f);
        var second = Earlier(f, 2);
        var hosted = second.Execution! with
        { Selection = second.Execution.Selection with { Provider = ModelProviderIdentity.Copilot } };
        second = second with { Execution = hosted, AssistantResponse = new(hosted, "eligible hosted answer") };
        f.HistoryMessages[second.Request.RequestId] = second;
        var failed = new ConversationMessage(new(new(Guid.NewGuid()), f.Session.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            new(1), 3, 2, DateTimeOffset.UnixEpoch, "failed user must not be folded", ModelTurnOutcome.Denied,
            ModelTurnReason.HostAdmissionClosed);
        f.HistoryMessages.Add(failed.Request.RequestId, failed);
        f.AfterRetain = () => f.Retained = f.Retained! with { Sequence = 4 };
        f.HostedHistoryPage = (session, cursor, limit) =>
        {
            session.Should().Be(f.Session.SessionId);
            var messages = f.HistoryMessages.Values.Append(f.Retained!).OrderBy(item => item.Sequence).ToArray();
            return new(f.Session, messages.Sum(item => item.Revision), 4,
                [.. messages.Where(item => item.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        };
        var copilot = new HostedRuntime();
        var anthropic = new ClaudeRuntime();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var host = claude ? f.ClaudeProfiles(anthropic, reviews) : f.CopilotProfiles(copilot, reviews);
        f.ProviderPreferences.Mode = ModelProviderMode.LocalOnly;
        f.HostedProcessing = Kora.Core.Storage.SessionHostedProcessingAuthorization.AllowEligibleHistory;
        await using var service = f.ConversationService(host, execution: host);
        var receipt = await service.SubmitAsync(new(f.Session, null), "unchanged new question", () => true, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var bytes = claude ? anthropic.Context!.Serialize() : copilot.ContextBytes!;
        using var wire = JsonDocument.Parse(bytes);
        if (!claude)
        {
            copilot.ToolMode.Should().Be(ModelToolMode.None);
            wire.RootElement.GetProperty("Tools").EnumerateArray().Should().BeEmpty();
        }
        wire.RootElement.GetProperty("UserRequest").GetString().Should().Be("unchanged new question");
        var bodies = wire.RootElement.GetProperty("Evidence").EnumerateArray().Select(item =>
        {
            using var content = JsonDocument.Parse(item.GetProperty("Content").GetString()!);
            return (content.RootElement.GetProperty("Role").GetString(), content.RootElement.GetProperty("Body").GetString());
        }).ToArray();
        bodies.Should().Equal(("USER", first.Body), ("USER", second.Body), ("ASSISTANT", "eligible hosted answer"));
        System.Text.Encoding.UTF8.GetString(bytes).Should().NotContain(failed.Body).And.NotContain(first.AssistantResponse!.Body);
        f.HistoryReads.Should().BeGreaterThan(0);
        f.Messages.Should().NotContain(message => message.Contains("eligible hosted answer", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HostedHistoryIsFixedWhenPreparedSoALaterRowWrittenBeforeTheSendIsNeverIncluded(bool claude)
    {
        // A held message prepares before it waits, so a retry appended while it waits must not reach its provider.
        using var f = new Fixture();
        var earlier = Earlier(f);
        var hosted = earlier.Execution! with { Selection = earlier.Execution.Selection with { Provider = ModelProviderIdentity.Copilot } };
        earlier = earlier with { Execution = hosted, AssistantResponse = new(hosted, "prepared earlier answer") };
        f.HistoryMessages[earlier.Request.RequestId] = earlier;
        f.AfterRetain = () => f.Retained = f.Retained! with { Sequence = 2 };
        f.HostedHistoryPage = (_, cursor, limit) =>
        {
            var messages = f.HistoryMessages.Values.Append(f.Retained!).OrderBy(item => item.Sequence).ToArray();
            return new(f.Session, messages.Sum(item => item.Revision), messages.Max(item => item.Sequence),
                [.. messages.Where(item => item.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        };
        void AppendLaterRetry()
        {
            var later = Earlier(f, 3);
            var provenance = later.Execution! with { Selection = later.Execution.Selection with { Provider = ModelProviderIdentity.Copilot } };
            f.HistoryMessages[later.Request.RequestId] = later with
            { Body = "physically later retry question", Execution = provenance, AssistantResponse = new(provenance, "physically later retry answer") };
        }
        var copilot = new HostedRuntime { BeforeTransmission = AppendLaterRetry };
        var anthropic = new ClaudeRuntime { BeforeAdmit = AppendLaterRetry };
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var host = claude ? f.ClaudeProfiles(anthropic, reviews) : f.CopilotProfiles(copilot, reviews);
        f.ProviderPreferences.Mode = ModelProviderMode.LocalOnly;
        f.HostedProcessing = Kora.Core.Storage.SessionHostedProcessingAuthorization.AllowEligibleHistory;
        await using var service = f.ConversationService(host, execution: host);

        var receipt = await service.SubmitAsync(new(f.Session, null), "held question", () => true, Token);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.HistoryMessages.Should().HaveCount(2, "the later row existed before the physical send");
        var sent = System.Text.Encoding.UTF8.GetString(claude ? anthropic.Context!.Serialize() : copilot.ContextBytes!);
        sent.Should().Contain("prepared earlier answer");
        sent.Should().NotContain("physically later retry");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HostedHistorySourceRevocationBeforePhysicalSendProducesNoAnswerOrTransmission(bool claude)
    {
        using var f = new Fixture();
        var source = Earlier(f);
        f.AfterRetain = () => f.Retained = f.Retained! with { Sequence = 2 };
        f.HostedHistoryPage = (_, cursor, limit) => new(f.Session, 4, 2,
            [.. new[] { source, f.Retained! }.Where(item => item.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        var copilot = new HostedRuntime { BeforeTransmission = () => f.HistoryMessages.Clear() };
        var anthropic = new ClaudeRuntime { BeforeAdmit = () => f.HistoryMessages.Clear() };
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var host = claude ? f.ClaudeProfiles(anthropic, reviews) : f.CopilotProfiles(copilot, reviews);
        await using var service = f.ConversationService(host, execution: host);
        await service.Invoking(value => value.SubmitAsync(new(f.Session, null), "new question", () => true, Token))
            .Should().ThrowAsync<Exception>();
        copilot.Transmissions.Should().Be(0);
        anthropic.Sends.Should().BeEmpty();
        f.Retained!.AssistantResponse.Should().BeNull();
    }
}
