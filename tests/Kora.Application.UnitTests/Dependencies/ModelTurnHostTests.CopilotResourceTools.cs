using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.Network;
using Kora.Application.Tools;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private const string CopilotMetadataCall =
        """{"kind":"toolCalls","calls":[{"callId":"metadata","capabilityId":"sessions.get","input":{}}]}""";

    [Theory]
    [InlineData(false, false, false, "admitted", false)]
    [InlineData(true, false, false, "admitted", false)]
    [InlineData(false, true, false, "admitted", false)]
    [InlineData(true, true, false, "admitted", false)]
    [InlineData(false, false, true, "admitted", false)]
    [InlineData(true, false, true, "admitted", false)]
    [InlineData(false, true, true, "admitted", false)]
    [InlineData(true, true, true, "admitted", false)]
    [InlineData(true, true, true, "admitted", true)]
    [InlineData(true, true, true, "absent", false)]
    [InlineData(true, true, true, "refused", false)]
    public async Task CopilotResourceCatalogueCapturesOnlyAvailableAdmittedResources(
        bool metadataAvailable, bool pageAvailable, bool mcpAvailable, string admission, bool retry)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        using var source = new McpSource();
        var broker = new CapabilityBroker(source.Account);
        var approvals = new McpApprovals(f);
        var mcp = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, new([]),
            approvals, f, f, f.CancelAudit, f.Time);
        if (mcpAvailable)
        {
            mcp.BindPresenters((_, _, _, _) => throw new InvalidOperationException("No MCP operation was requested."),
                approvals.Present);
        }
        var transport = new CopilotToolTransport("success");
        var runtime = new RoutingCopilotRuntime(transport);
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var metadata = new ConversationMetadataTool(workspace, f, f.Questions, f.Time);
        var page = new ConversationWebPageTool(new(new PageNetwork(), new PageAudit(f)), new PageApprovalStore(f), f.Time);
        if (metadataAvailable)
        { metadata.BindPresenter((_, _, _, _) => throw new InvalidOperationException("No metadata was requested.")); }
        if (pageAvailable)
        { page.BindPresenter((_, _, _, _) => throw new InvalidOperationException("No page was requested.")); }
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, metadataTool: metadata,
            conversationPageTool: page, conversationMcpTool: mcp, copilotToolAdmission: admission is "absent" ? null
                : new CopilotConversationAdmission((_, _) => admission is "admitted" ? Profile(ProviderService.Copilot) : null));
        ConversationSubmissionReceipt receipt;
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
        else { receipt = await service.SubmitAsync(new(f.Session, null), "Original resource request", () => true, Token); }
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded, "terminal reason: {0}", receipt.Message.Reason);
        runtime.Streams.Should().Be(admission is "admitted" ? 0 : 1);
        if (admission is "admitted")
        {
            transport.Requests.Should().HaveCount(2);
            var context = transport.Requests[0].Context;
            context.Constraints!.Version.Should().Be(metadataAvailable || pageAvailable || mcpAvailable ? 3 : 2);
            var expected = ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation).Select(tool => tool.Id).ToList();
            if (retry) { expected.Remove(SurfaceVisibilityTool.Id); }
            if (metadataAvailable) { expected.Add(SessionMetadataTool.Id); }
            if (pageAvailable) { expected.Add(Kora.Core.Network.WebPageCapability.Id); }
            if (mcpAvailable) { expected.Add(Kora.Core.Mcp.ConversationMcpTool.Id); }
            context.Tools.Select(tool => tool.Id).Should().Equal(expected);
            context.SystemPolicy.Should().Be(HostedConversationHistoryContext.ToolPolicy
                + (metadataAvailable ? " " + SessionMetadataTool.ConversationPolicy : string.Empty)
                + (pageAvailable ? " " + Kora.Core.Network.LocalWebPageTool.ConversationPolicy : string.Empty)
                + (mcpAvailable ? " " + Kora.Core.Mcp.ConversationMcpTool.Policy : string.Empty));
            HostedConversationHistoryContext.Supports(context).Should().BeTrue();
            context.Evidence.Should().BeEmpty();
        }
        else { transport.Requests.Should().BeEmpty(); }
        broker.Methods.Should().BeEmpty();
        approvals.Questions.Should().Be(0);
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("page", RequestOrigin.LocalUi, SessionPermissionLevel.ReviewAll)]
    [InlineData("metadata", RequestOrigin.LocalUi, SessionPermissionLevel.ReviewAll)]
    [InlineData("both", RequestOrigin.LocalUi, SessionPermissionLevel.ReviewAll)]
    [InlineData("metadata-first", RequestOrigin.LocalUi, SessionPermissionLevel.ReviewAll)]
    [InlineData("page", RequestOrigin.ActivatedVoice, SessionPermissionLevel.ApproveAll)]
    [InlineData("metadata", RequestOrigin.ActivatedVoice, SessionPermissionLevel.ApproveAll)]
    public async Task CopilotResourcesUseIndependentPermissionAndLineageWithAuditedBudgetedRounds(
        string resources, RequestOrigin origin, SessionPermissionLevel level)
    {
        using var f = new Fixture(origin);
        var replies = resources switch
        {
            "page" => new[] { PageCall, PageAnswer },
            "metadata" => [CopilotMetadataCall, PageAnswer],
            "both" => [PageCall, CopilotMetadataCall, PageAnswer],
            _ => [CopilotMetadataCall, PageCall, PageAnswer],
        };
        var transport = new CopilotToolTransport("resources") { Replies = replies };
        var runtime = new RoutingCopilotRuntime(transport);
        var permissions = new AutomaticPermissionStore(SessionPermissionPolicy.Default(f.Session) with { Level = level });
        var host = f.CopilotProfiles(runtime, new(f, f.Time, permissions));
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var network = new PageNetwork();
        var store = new PageApprovalStore(f) { PermissionLevel = level };
        var page = new ConversationWebPageTool(new(network, new PageAudit(f)), store, f.Time);
        page.BindPresenter((review, generation, current, token) =>
        {
            network.Resolves.Should().Be(0);
            review.Execution.Selection.Provider.Should().Be(ModelProviderIdentity.Copilot);
            review.Spec.Text.Should().Contain("Copilot");
            return store.PresentConversation(review, generation, current, token);
        });
        var workReads = 0;
        f.RemainingProjection = value => { workReads++; return value; };
        var metadata = new ConversationMetadataTool(workspace, f, f.Questions, f.Time);
        metadata.BindPresenter((review, _, current, token) =>
        {
            workReads.Should().Be(0);
            current().Should().BeTrue();
            return PresentCopilotMetadataAsync(f, review, level, null, token);
        });
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, interactions: f.Questions,
            metadataTool: metadata, conversationPageTool: page,
            copilotToolAdmission: new CopilotConversationAdmission((_, _) => Profile(ProviderService.Copilot)));
        var receipt = await service.SubmitAsync(new(f.Session, null),
            "Summarize https://example.com/ and this conversation's work.", () => true, Token, origin: origin);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded, "terminal reason: {0}", receipt.Message.Reason);
        receipt.Message.AssistantResponse!.Body.Should().Contain("summary of the approved page");
        var expectedSources = new List<string>();
        if (resources is not "metadata") { expectedSources.Add(Kora.Core.Network.WebPageCapability.Id); }
        if (resources is not "page") { expectedSources.Add(SessionMetadataTool.Id); }
        receipt.Message.ResourceLineage!.Sources.Select(source => source.CapabilityId)
            .Should().BeEquivalentTo(expectedSources);
        receipt.Message.ResourceLineage.Sources.Select(source => source.Invocation).Should().OnlyHaveUniqueItems();
        receipt.Message.Observations.Should().BeNull();
        network.Sends.Should().Be(resources is "metadata" ? 0 : 1);
        if (resources is "page") { workReads.Should().Be(0); }
        else { workReads.Should().BeGreaterThan(0); }
        store.Presentations.Should().Be(resources is "metadata" ? 0 : 1);
        f.Questions.Snapshot.Admissions.Should().HaveCount(resources is "page" ? 0 : 1);
        transport.Requests.Should().HaveCount(replies.Length);
        transport.Requests.Should().OnlyContain(request => request.Context.Constraints!.Version == 3
            && request.Provenance.Request == receipt.Message.Request);
        var input = 0;
        foreach (var request in transport.Requests)
        {
            request.Budget.InputUtf8Bytes.Should().Be(ModelToolProtocol.CopilotConversationInputUtf8Bytes - input);
            request.Budget.OutputUtf8Bytes.Should().Be(ModelToolProtocol.MaximumOutputUtf8Bytes
                - request.Messages.Sum(message => ModelToolProtocol.SerializeMessage(message).Length));
            input += ModelToolProtocol.SerializeRequest(request).Length;
        }
        f.Audits.Where(item => string.Equals(item.ActionId, "model.copilot.transmission", StringComparison.Ordinal)
                && item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded)
            .Should().HaveCount(replies.Length)
            .And.OnlyContain(item => item.ReasonCode == HostedTransmissionReviewService.AutomaticReason);
        permissions.Audits.Should().HaveCount(level == SessionPermissionLevel.ApproveAll ? replies.Length : 0)
            .And.OnlyContain(audit => audit.Request == receipt.Message.Request && !audit.GrantsEvaluated);
        var history = new HostedConversationHistoryContext(f.Request, "Next request", f.Time.Now, f.Time.Now.AddSeconds(15));
        history.Include(new(receipt.Message, ConversationHistoryRole.Assistant)).Should().BeFalse();
        runtime.Streams.Should().Be(0);
        transport.Disposed.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(true, "deny")]
    [InlineData(false, "deny")]
    [InlineData(true, "revoked")]
    [InlineData(false, "revoked")]
    [InlineData(true, "admission-revoked")]
    [InlineData(false, "admission-revoked")]
    public async Task CopilotResourcesRefuseDeniedOrRevokedAuthorityWithoutContinuingOrRetainingResults(bool pageCall, string fault)
    {
        using var f = new Fixture();
        var revoked = false;
        var transport = new CopilotToolTransport("resources")
        { Replies = [pageCall ? PageCall : CopilotMetadataCall, PageAnswer] };
        var runtime = new RoutingCopilotRuntime(transport);
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var store = new PageApprovalStore(f) { Fault = fault };
        var network = new PageNetwork { AfterSend = () => revoked = fault is "admission-revoked" };
        var page = new ConversationWebPageTool(new(network, new PageAudit(f)), store, f.Time);
        page.BindPresenter(store.PresentConversation);
        var workReads = 0;
        f.RemainingProjection = value => { workReads++; revoked = fault is "admission-revoked"; return value; };
        var metadata = new ConversationMetadataTool(workspace, f, f.Questions, f.Time);
        metadata.BindPresenter((review, _, _, token) =>
            PresentCopilotMetadataAsync(f, review, SessionPermissionLevel.ReviewAll, fault, token));
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, interactions: f.Questions,
            metadataTool: metadata, conversationPageTool: page,
            copilotToolAdmission: new CopilotConversationAdmission((_, _) => revoked ? null : Profile(ProviderService.Copilot)));
        var receipt = await service.SubmitAsync(new(f.Session, null), "Summarize https://example.com/ and work.", () => true, Token);
        receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        receipt.Message.ResourceLineage.Should().BeNull();
        if (pageCall) { store.Presentations.Should().Be(1); }
        else { f.Questions.Commits.Should().NotBeEmpty(); }
        transport.Requests.Should().ContainSingle();
        network.Sends.Should().Be(pageCall && fault is "admission-revoked" ? 1 : 0);
        if (pageCall || fault is not "admission-revoked") { workReads.Should().Be(0); }
        runtime.Streams.Should().Be(0);
        transport.Disposed.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("deny-invocation")]
    [InlineData("deny-continuation")]
    [InlineData("source-retired")]
    [InlineData("admission-revoked-after-read")]
    public async Task CopilotMcpRefusesDeniedOrRevokedAuthorityWithoutModelContinuationOrRetainedResults(string fault)
    {
        using var f = new Fixture(RequestOrigin.ActivatedVoice);
        using var source = new McpSource();
        var revoked = false;
        var transport = new CopilotToolTransport("mcp")
        { Replies = [ConversationMcpCall("tool", "search", """{"query":"reference"}"""), PageAnswer] };
        var runtime = new RoutingCopilotRuntime(transport);
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        var broker = new CapabilityBroker(source.Account)
        {
            ReplyResult = (method, _) => method is "tools/call"
                ? """{"content":[{"type":"text","text":"observed reference"}],"structuredContent":{"value":42}}""" : null,
        };
        var approvals = new McpApprovals(f)
        {
            InvocationDeclineChannel = fault is "deny-invocation" ? RequestOrigin.ActivatedVoice : null,
            ContinuationDeclineChannel = fault is "deny-continuation" ? RequestOrigin.ActivatedVoice : null,
        };
        using var policy = await source.Policy();
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, policy,
            approvals, f, f, f.CancelAudit, f.Time);
        tool.BindPresenters((_, _, _, _) =>
        {
            return Task.FromResult<Kora.Application.Mcp.ConversationMcpSourceSelection?>(
                new(source.ServerId, source.Account, () => fault is not "source-retired"));
        }, async (proposal, generation, review, current, token) =>
        {
            var presented = await approvals.Present(proposal, generation, review, current, token);
            if (review.Stage == Kora.Application.Mcp.McpReviewStage.ResultContinuation)
            { revoked = fault is "admission-revoked-after-read"; }
            return presented;
        });
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationMcpTool: tool,
            copilotToolAdmission: new CopilotConversationAdmission((_, _) =>
                revoked ? null : Profile(ProviderService.Copilot)));
        var receipt = await service.SubmitAsync(new(f.Session, null), "Use the exact MCP reference.", () => true, Token,
            origin: RequestOrigin.ActivatedVoice);
        receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        receipt.Message.ResourceLineage.Should().BeNull();
        transport.Requests.Should().ContainSingle();
        broker.Methods.Count(method => method is "tools/call")
            .Should().Be(fault is "deny-continuation" or "admission-revoked-after-read" ? 1 : 0);
        runtime.Streams.Should().Be(0);
        transport.Disposed.Should().BeTrue();
        host.IsQuiescent.Should().BeTrue();
    }

    private static async Task<ConversationQuestionPresentation> PresentCopilotMetadataAsync(Fixture f,
        ConversationMetadataReview review, SessionPermissionLevel level, string? fault, CancellationToken token)
    {
        f.Questions.Change(value => value with
        {
            Intent = f.Task!.Task, Session = f.Session, Proposal = review.Proposal,
            Policy = new(true, true, false, true),
            Permission = SessionPermissionPolicy.Default(f.Session) with { Level = level },
        });
        var authorization = new HostAuthorizationService(f.Questions, f.Time);
        var decision = await authorization.AuthorizeMetadataAsync(review, token);
        var presented = decision.Question;
        if (fault is "deny") { return new(presented, new(HostInteractionOutcome.Denied, "user-denied")); }
        if (level != SessionPermissionLevel.ApproveAll)
        { decision = await authorization.ApproveAsync(presented!.Key, new(["once"]), f.Request.Origin, token); }
        if (fault is "revoked")
        {
            f.Questions.Change(value => value with
            { Grants = [.. value.Grants.Select(grant => grant with { Status = OperationGrantStatus.Revoked })] });
        }
        return new(presented, decision);
    }
}
