using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData(false, "admitted")]
    [InlineData(false, "refused")]
    [InlineData(false, "absent")]
    [InlineData(true, "admitted")]
    [InlineData(true, "refused")]
    [InlineData(true, "absent")]
    public async Task CopilotSettingsAndRetryRoutesUseBufferedToolsOnlyForTheAdmittedProfile(bool retry, string admission)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var source = new CopilotConversationAdmission((_, _) => admission is "admitted" ? Profile(ProviderService.Copilot) : null);
        var transport = new CopilotToolTransport("success");
        var runtime = new RoutingCopilotRuntime(transport);
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        var cached = await SignedInCatalogue(f);
        ICopilotConversationToolAdmission? configuredAdmission = admission switch
        {
            "admitted" => new SignedInCopilotConversationToolAdmission(f, f.ProfilePreferences, cached, f.Time),
            "absent" => null,
            _ => source,
        };
        await using var service = f.ConversationService(host, execution: host,
            copilotToolAdmission: configuredAdmission);
        var previews = 0;
        service.ProvisionalAnswerChanged += (_, _) => { previews++; return ValueTask.CompletedTask; };
        Kora.Core.Conversation.ConversationSubmissionReceipt receipt;
        if (retry)
        {
            var failed = SeedFailedRetry(f);
            failed = failed with { Execution = failed.Execution! with
                { Selection = ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Copilot } } };
            f.PendingRecords[failed.Request.RequestId] = f.PendingRecords[failed.Request.RequestId] with { Message = failed };
            var commands = service.CreateRequestCommands();
            var review = (await commands.ExecuteAsync(FailedReview(failed), RequestOrigin.LocalUi, () => true, Token)).RequestReview!;
            receipt = (await commands.ExecuteAsync(FailedConfirm(review), RequestOrigin.LocalUi, () => true, Token)).RequestSubmission!;
            receipt.Message.Body.Should().Be(failed.Body);
        }
        else { receipt = await service.SubmitAsync(new(f.Session, null), "original request", () => true, Token); }
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse!.Body.Should().Be(admission is "admitted" ? "bounded Copilot answer" : "streamed answer");
        runtime.Streams.Should().Be(admission is "admitted" ? 0 : 1);
        previews.Should().Be(admission is "admitted" ? 0 : 1);
        source.Sessions.Should().OnlyContain(session => session == f.Session);
        if (admission is "admitted")
        {
            transport.Requests.Should().HaveCount(2);
            var context = transport.Requests[0].Context;
            context.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
            context.Tools.Select(tool => tool.Id).Should().Equal(
                ReadOnlyCapabilityCatalog.Descriptors.Select(tool => tool.Id).Append(SettingsNavigationTool.Id)
                    .Concat(ScreenTools.Descriptors.Select(tool => tool.Id)));
            context.Evidence.Should().BeEmpty();
            transport.Requests[0].Budget.InputUtf8Bytes.Should().Be(ModelToolProtocol.CopilotConversationInputUtf8Bytes);
            transport.Disposed.Should().BeTrue();
            cached.Reads.Should().BeGreaterThan(2);
            f.ProfilePreferences.Writes.Should().Be(0);
        }
        else { transport.Requests.Should().BeEmpty(); }
        f.Audits.Where(item => string.Equals(item.ActionId, "model.copilot.transmission", StringComparison.Ordinal)
                && item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded)
            .Should().HaveCount(admission is "admitted" ? 2 : 1)
            .And.OnlyContain(item => item.ReasonCode == HostedTransmissionReviewService.AutomaticReason);
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("wrong-service", false)]
    [InlineData("foreign-profile", false)]
    [InlineData("revoked-before-dispatch", false)]
    [InlineData("revoked-before-dispatch", true)]
    [InlineData("revoked-after-open", false)]
    public async Task CopilotRoutingRejectsInvalidChangedOrRevokedToolAdmissionWithoutPhysicalSends(string fault, bool retry)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        var revoked = false;
        var source = new CopilotConversationAdmission((_, read) => revoked || fault is "revoked-before-dispatch" && read > 1
            ? null : Profile(fault is "wrong-service" ? ProviderService.Claude : ProviderService.Copilot) with
            { Account = fault is "foreign-profile" ? new("foreign-account") : Profile(ProviderService.Copilot).Account });
        var transport = new CopilotToolTransport("success");
        var runtime = new RoutingCopilotRuntime(transport)
        { AfterOpen = () => revoked = fault is "revoked-after-open" };
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        await using var service = f.ConversationService(host, execution: host, copilotToolAdmission: source);
        Kora.Core.Conversation.ConversationSubmissionReceipt receipt;
        if (retry)
        {
            var failed = SeedFailedRetry(f);
            failed = failed with { Execution = failed.Execution! with
                { Selection = ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Copilot } } };
            f.PendingRecords[failed.Request.RequestId] = f.PendingRecords[failed.Request.RequestId] with { Message = failed };
            var commands = service.CreateRequestCommands();
            var review = (await commands.ExecuteAsync(FailedReview(failed), RequestOrigin.LocalUi, () => true, Token)).RequestReview!;
            receipt = (await commands.ExecuteAsync(FailedConfirm(review), RequestOrigin.LocalUi, () => true, Token)).RequestSubmission!;
        }
        else { receipt = await service.SubmitAsync(new(f.Session, null), "original", () => true, Token); }
        receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        if (fault is "foreign-profile") { receipt.Message.Reason.Should().Be(ModelTurnReason.PolicyChanged); }
        transport.Requests.Should().BeEmpty();
        runtime.Streams.Should().Be(0);
        f.Audits.Should().NotContain(item => string.Equals(item.ActionId, "model.copilot.transmission", StringComparison.Ordinal));
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("settings", true)]
    [InlineData("screen", false)]
    [InlineData("page", false)]
    [InlineData("mcp", false)]
    [InlineData("metadata", false)]
    public async Task CopilotRoutingAllowsNativeNavigationButNeverUncomposedScreenOrResourceTools(string tool, bool allowed)
    {
        using var f = new Fixture();
        var transport = new CopilotToolTransport(tool);
        var host = f.CopilotProfiles(new RoutingCopilotRuntime(transport), new(f, f.Time));
        var navigation = 0;
        host.BindSettingsNavigation((query, current, _) =>
        {
            current().Should().BeTrue();
            query.Should().Be("speech");
            navigation++;
            return Task.CompletedTask;
        });
        await using var service = f.ConversationService(host, execution: host,
            copilotToolAdmission: new CopilotConversationAdmission((_, _) => Profile(ProviderService.Copilot)));
        var receipt = await service.SubmitAsync(new(f.Session, null), "original", () => true, Token);
        receipt.Message.Outcome.Should().Be(allowed ? ModelTurnOutcome.Succeeded
            : tool is "screen" ? ModelTurnOutcome.Unavailable : ModelTurnOutcome.Unknown);
        navigation.Should().Be(allowed ? 1 : 0);
        transport.Requests.Should().HaveCount(allowed ? 2 : 1);
        if (allowed)
        {
            using var result = JsonDocument.Parse(transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single().Result.ToArray());
            result.RootElement.GetProperty("reason").GetString().Should().Be(SettingsNavigationTool.ResultReason);
        }
        else { receipt.Message.AssistantResponse.Should().BeNull(); }
        transport.Disposed.Should().BeTrue();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task CopilotSettingsRoutingBindsOneOrdinaryClarificationAndResumesTheExactTurn(RequestOrigin origin)
    {
        using var f = new Fixture(origin);
        var earlier = Earlier(f, 1);
        f.HistoryMessages[earlier.Request.RequestId] = earlier;
        f.AfterRetain = () => f.Retained = f.Retained! with { Sequence = 2 };
        f.HostedHistoryPage = (_, cursor, limit) => new(f.Session, 4, 2,
            [.. new[] { earlier, f.Retained! }.Where(item => item.Sequence > (cursor?.After ?? 0)).Take(limit)], null);
        var transport = new CopilotToolTransport("before-observation");
        var runtime = new RoutingCopilotRuntime(transport);
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        f.Time.AdditionalExpectedDeadline = ModelToolProtocol.Deadline;
        await using var service = f.ConversationService(host, execution: host,
            copilotToolAdmission: new CopilotConversationAdmission((_, _) => Profile(ProviderService.Copilot)),
            interactions: f.Questions);
        ConversationQuestionPresenter presenter = async (request, _, spec, expiry, _, token) =>
        {
            f.Questions.Change(snapshot => snapshot with { Intent = f.Task!.Task, Session = f.Session });
            var questions = new HostQuestionService(f.Questions, f.Time);
            var initial = (await questions.CreateAsync(request, spec, expiry, token)).Question!;
            return new(initial, await questions.SubmitAsync(initial.Key, new(["option-1"]), origin, token));
        };
        var queued = await service.SubmitQueuedAsync(new(f.Session, null), "original", () => true, Token,
            origin: origin, questionPresenter: presenter);
        var receipt = (await queued.Completion.WaitAsync(Token)).RequireReceipt();
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        transport.Requests.Should().HaveCount(3);
        transport.Requests[0].Context.Evidence.Should().ContainSingle()
            .Which.Disclosure.Should().Be(ModelEvidenceDisclosure.HostedEligible);
        transport.Requests.Should().OnlyContain(request => request.Provenance.Request == receipt.Message.Request);
        var answer = transport.Requests[^1].Messages.OfType<ModelQuestionAnswerMessage>().Single();
        answer.Answer.Choices.Should().Equal("option-1");
        answer.Channel.Should().Be(origin);
        f.Questions.Snapshot.Grants.Should().BeEmpty();
        runtime.Streams.Should().Be(0);
    }

    private sealed class CopilotConversationAdmission(Func<WorkSessionAuthorization, int, ProviderProfileTuple?> resolve)
        : ICopilotConversationToolAdmission
    {
        internal List<WorkSessionAuthorization> Sessions { get; } = [];
        public Task<ProviderProfileTuple?> ResolveAsync(WorkSessionAuthorization session, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Sessions.Add(session);
            return Task.FromResult(resolve(session, Sessions.Count));
        }
    }

    private sealed class RoutingCopilotRuntime(CopilotToolTransport transport) : ICopilotToolTurnRuntime, ICopilotAnswerTurnRuntime
    {
        private readonly CopilotToolRuntime tools = new() { Transport = transport };
        private readonly SegmentedCopilotStream stream = new() { Updates = [(0, "streamed answer")], Answer = "streamed answer" };
        internal Action? AfterOpen { get; init; }
        internal int Streams => stream.Streams;
        public bool IsQuiescent => tools.IsQuiescent && stream.IsQuiescent;
        public Task<CopilotTurnReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invoke,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit, CancellationToken token) =>
            stream.RunAsync(provenance, profile, context, invoke, admit, token);
        public Task<CopilotTurnReply> RunWithAnswerAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invoke,
            Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<ModelAnswerUpdate, CancellationToken, ValueTask> publish, CancellationToken token) =>
            stream.RunWithAnswerAsync(provenance, profile, context, invoke, admit, publish, token);
        public async Task<IModelToolTransport?> OpenToolTurnAsync(ModelTurnProvenance provenance, ProviderProfileTuple profile,
            ModelContextEnvelope context, Func<CopilotTransmission, CancellationToken, ValueTask<bool>> admit,
            Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
        {
            var result = await tools.OpenToolTurnAsync(provenance, profile, context, admit, current, token);
            AfterOpen?.Invoke();
            return result;
        }
    }
}
