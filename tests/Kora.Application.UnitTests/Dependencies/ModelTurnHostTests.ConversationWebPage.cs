using System.Text;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Application.Network;
using Kora.Application.Tools;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Tools;
using Kora.Core.Network;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private static async Task<ModelTurn> AdmitConversationPage(Fixture f)
    {
        var context = new ModelContextEnvelope(f.Request, "Use only the admitted fresh page.", "Summarize https://example.com/",
            [], f.Time.Now, f.Time.Now.AddSeconds(15), ModelToolMode.InteractiveConversation,
            new(3, [WebPageCapability.Id], ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
                ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes, 15000));
        return (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token)).Turn!;
    }

    [Fact]
    public async Task FreshPageOwnerRequiresPresentationAndOneCurrentInvocationWithoutReusingRevokedPermission()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = await AdmitConversationPage(f);
        var network = new PageNetwork();
        var store = new PageApprovalStore(f);
        var tool = new ConversationWebPageTool(new(network, new PageAudit(f)), store, f.Time);
        Action unavailable = () => tool.Bind(turn, () => true, _ => Task.CompletedTask);
        unavailable.Should().Throw<InvalidOperationException>();
        Action nullPresenter = () => tool.BindPresenter(null!);
        nullPresenter.Should().Throw<ArgumentNullException>();
        tool.BindPresenter(store.PresentConversation);
        using var invocation = tool.Bind(turn, () => true, _ => Task.CompletedTask);
        (await invocation.ValidateAsync(Token)).Should().BeTrue();
        (await invocation.InvokeAsync("""{"unknown":true}""", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        (await invocation.InvokeAsync("""{"address":"https://example.com/"}""", Token)).Outcome.Should().Be(CapabilityOutcome.Succeeded);
        (await invocation.InvokeAsync("""{"address":"https://example.com/"}""", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        await invocation.JoinAsync();
        (await invocation.ValidateAsync(Token)).Should().BeTrue();
        using var joinedBeforeUse = tool.Bind(turn, () => true, _ => Task.CompletedTask);
        await joinedBeforeUse.JoinAsync();
        (await joinedBeforeUse.InvokeAsync("""{"address":"https://example.com/"}""", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        store.Revoke();
        (await invocation.ValidateAsync(Token)).Should().BeFalse();
        invocation.Dispose();
        (await invocation.ValidateAsync(Token)).Should().BeFalse();
        network.Sends.Should().Be(1);
        store.Presentations.Should().Be(1);
        var checks = 0;
        using var retiring = tool.Bind(turn, () => ++checks == 1, _ => Task.CompletedTask);
        (await retiring.ValidateAsync(Token)).Should().BeFalse();
        using var retired = tool.Bind(turn, () => false, _ => Task.CompletedTask);
        (await retired.InvokeAsync("""{"address":"https://example.com/"}""", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("mode")]
    [InlineData("version")]
    [InlineData("provider")]
    [InlineData("duplicate")]
    public async Task FreshPageBindingCannotTransferToAnotherOwnerModeProviderOrInvocation(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = await AdmitConversationPage(f);
        var store = new PageApprovalStore(f);
        var tool = new ConversationWebPageTool(new(new PageNetwork(), new PageAudit(f)), store, f.Time);
        tool.BindPresenter(store.PresentConversation);
        using var invocation = tool.Bind(turn, () => true, _ => Task.CompletedTask);
        if (fault is "provider" or "mode" or "version")
        {
            var context = fault is "mode" ? f.Context(toolMode: ModelToolMode.ReadOnly)
                : fault is "version" ? f.Context(toolMode: ModelToolMode.InteractiveConversation) : turn.Context;
            turn = new(turn.Owner, turn.Issuer, fault is "provider"
                ? turn.Provenance with { Selection = turn.Provenance.Selection with { Provider = ModelProviderIdentity.Codex } } : turn.Provenance,
                context, turn.Wire, turn.SessionGeneration, turn.TaskRevision, turn.ControlRevision, turn.Registration);
        }
        if (fault is "duplicate") { f.Host.BindConversationPage(turn, invocation); }
        var host = fault is "owner" ? f.Qualified(ModelProviderSelection.OllamaCandidate) : f.Host;
        Action bind = () => host.BindConversationPage(turn, invocation);
        bind.Should().Throw<InvalidOperationException>();
        store.Presentations.Should().Be(0);
    }

    [Fact]
    public async Task FreshPageSourceRevalidationRefusesRetiredTurnBeforeNetwork()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = await AdmitConversationPage(f);
        f.CanControl = false;
        Func<Task> validate = () => f.Host.ValidateConversationPageSourceAsync(turn, Token);
        await validate.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task OrdinaryCopilotOmitsPageEvenWithItsNativePermissionPresenterComposed()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var network = new PageNetwork();
        var tool = new ConversationWebPageTool(new(network, new PageAudit(f)), new PageApprovalStore(f), f.Time);
        tool.BindPresenter((_, _, _, _) => throw new InvalidOperationException("Copilot must not request page permission."));
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationPageTool: tool);
        (await service.SubmitAsync(new(f.Session, null), "Summarize https://example.com/", () => true, Token))
            .Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        runtime.ToolMode.Should().Be(ModelToolMode.None);
        network.Resolves.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OrdinaryPageAndMetadataKeepIndependentPermissionAndBothAnswerLineageSources(bool pageFirst)
    {
        using var f = new Fixture();
        using var root = f.Root();
        const string metadataCall = """{"kind":"toolCalls","calls":[{"callId":"metadata","capabilityId":"sessions.get","input":{}}]}""";
        var transport = new ToolTransport(pageFirst ? PageCall : metadataCall, pageFirst ? metadataCall : PageCall, PageAnswer);
        await using var loop = CreateLoop(f, transport);
        var preferences = new Tools.KoraMcpServerTests.MemoryStore();
        var directories = new LocalArtifactDirectoryPreferences(preferences);
        var capabilities = new McpCapabilityPreferences(new ArtifactUsePreferences(preferences), directories,
            new ArtifactDirectoryConfigurationService(directories, f));
        var host = MetadataHost(f, loop, capabilities);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var store = new PageApprovalStore(f);
        var network = new PageNetwork();
        var page = new ConversationWebPageTool(new(network, new PageAudit(f)), store, f.Time);
        page.BindPresenter(store.PresentConversation);
        var metadata = new ConversationMetadataTool(workspace, f, f.Questions, f.Time);
        metadata.BindPresenter(async (review, _, _, token) =>
        {
            f.Questions.Change(value => value with
            {
                Intent = f.Task!.Task, Session = f.Session, Proposal = review.Proposal,
                Policy = new(true, true, false, true),
                Permission = SessionPermissionPolicy.Default(f.Session) with { Level = SessionPermissionLevel.ApproveAll },
            });
            return new(null, await new HostAuthorizationService(f.Questions, f.Time).AuthorizeMetadataAsync(review, token));
        });
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, interactions: store,
            metadataTool: metadata, conversationPageTool: page);

        var receipt = await service.SubmitAsync(new(f.Session, null), "Summarize https://example.com/ and this conversation's work.", () => true, Token);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.ResourceLineage!.Sources.Select(source => source.CapabilityId)
            .Should().BeEquivalentTo([WebPageCapability.Id, SessionMetadataTool.Id]);
        receipt.Message.ResourceLineage.Sources.Select(source => source.Invocation).Should().OnlyHaveUniqueItems();
        receipt.Message.Observations.Should().BeNull();
        store.Snapshot!.Proposal!.Request.InvocationId.Should().NotBe(f.Questions.Snapshot.Proposal!.Request.InvocationId);
        network.Sends.Should().Be(1);
        transport.Requests.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("session")]
    [InlineData("perpetual")]
    public async Task OrdinaryPageReusesOnlyItsExactProviderAndDestinationGrant(string scope)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var transport = new ToolTransport(PageCall, PageAnswer, PageCall, PageAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var network = new PageNetwork();
        var store = new PageApprovalStore(f) { KeepPrevious = true, Choice = scope };
        var tool = new ConversationWebPageTool(new(network, new PageAudit(f)), store, f.Time);
        tool.BindPresenter(store.PresentConversation);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, interactions: store, conversationPageTool: tool);
        for (var index = 0; index < 2; index++)
        {
            (await service.SubmitAsync(new(f.Session, null), "Summarize https://example.com/", () => true, Token))
                .Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        }
        store.Questions.Should().Be(1);
        store.Snapshot!.Grants.Should().ContainSingle().Which.UseCount.Should().Be(2);
        network.Sends.Should().Be(2);
    }

    [Theory]
    [InlineData("deny")]
    [InlineData("forged")]
    [InlineData("private")]
    [InlineData("redirect")]
    [InlineData("revoked")]
    [InlineData("retired")]
    [InlineData("dispatch-denied")]
    [InlineData("automatic-retired")]
    public async Task OrdinaryPageRefusesUnapprovedOrRetiredRetrievalWithoutAnAnswer(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var transport = new ToolTransport(PageCall, PageAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var network = new PageNetwork { Fault = fault };
        var store = new PageApprovalStore(f)
        { Fault = fault, Automatic = fault is "automatic-retired", RetireAutomaticPolicy = fault is "automatic-retired" };
        var tool = new ConversationWebPageTool(new(network, new PageAudit(f)), store, f.Time);
        tool.BindPresenter(store.PresentConversation);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, interactions: store, conversationPageTool: tool);
        try
        {
            var receipt = await service.SubmitAsync(new(f.Session, null), "Summarize https://example.com/", () => true, Token);
            receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
            receipt.Message.AssistantResponse.Should().BeNull();
            receipt.Message.ResourceLineage.Should().BeNull();
        }
        catch (ConversationSubmissionUnconfirmedException)
        { fault.Should().Be("retired"); }
        network.Sends.Should().Be(fault is "redirect" ? 1 : 0);
        transport.Requests.Should().ContainSingle();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, SessionPermissionLevel.ReviewAll, false)]
    [InlineData(RequestOrigin.ActivatedVoice, SessionPermissionLevel.ReviewAll, false)]
    [InlineData(RequestOrigin.LocalUi, SessionPermissionLevel.ModelReview, false)]
    [InlineData(RequestOrigin.LocalUi, SessionPermissionLevel.ApproveAll, false)]
    [InlineData(RequestOrigin.LocalUi, SessionPermissionLevel.ReviewAll, true)]
    [InlineData(RequestOrigin.ActivatedVoice, SessionPermissionLevel.ApproveAll, true)]
    public async Task OrdinarySubmitApprovesExactPageBeforeDnsAndRetainsSelectedProviderAnswer(
        RequestOrigin origin, SessionPermissionLevel level, bool claude)
    {
        using var f = new Fixture(origin);
        using var root = f.Root();
        var transport = new ToolTransport(PageCall, PageAnswer);
        await using var loop = claude ? null : CreateLoop(f, transport);
        var host = claude ? f.ClaudeProfiles(new ClaudeRuntime(toolTransport: transport), new(f, f.Time))
            : MetadataHost(f, loop!);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var network = new PageNetwork();
        var store = new PageApprovalStore(f) { PermissionLevel = level };
        var tool = new ConversationWebPageTool(new(network, new PageAudit(f)), store, f.Time);
        var permissions = 0;
        tool.BindPresenter((review, generation, current, token) =>
        {
            permissions++;
            network.Resolves.Should().Be(0);
            network.Sends.Should().Be(0);
            review.Address.Should().Be(new Uri("https://example.com/"));
            review.Spec.Text.Should().Contain(claude ? "Claude" : "Ollama").And.Contain("fresh text");
            review.Execution.Selection.Provider.Should().Be(claude ? ModelProviderIdentity.Claude : ModelProviderIdentity.Ollama);
            return store.PresentConversation(review, generation, current, token);
        });
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, interactions: store,
            conversationPageTool: tool);
        var receipt = await service.SubmitAsync(new(f.Session, null), "Summarize https://example.com/",
            () => true, Token, origin: origin);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse!.Body.Should().Contain("summary of the approved page");
        permissions.Should().Be(1);
        network.Resolves.Should().Be(1);
        network.Sends.Should().Be(1);
        transport.Requests.Should().HaveCount(2);
        var result = transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single();
        Encoding.UTF8.GetString(result.Result.AsSpan()).Should().Contain("\"localOnly\":false").And.NotContain("ResourceUse");
        receipt.Message.ResourceLineage!.Sources.Should().ContainSingle().Which.CapabilityId.Should().Be(WebPageCapability.Id);
        receipt.Message.Observations.Should().BeNull();
        store.Snapshot!.Admissions.Should().ContainSingle().Which.Dispatched.Should().BeTrue();
        store.Questions.Should().Be(level == SessionPermissionLevel.ApproveAll ? 0 : 1);
        if (level == SessionPermissionLevel.ApproveAll)
        {
            store.Snapshot.Grants.Should().BeEmpty();
            store.AutomaticAudits.Should().ContainSingle();
        }
        var history = new HostedConversationHistoryContext(f.Request, "Next question", f.Time.Now, f.Time.Now.AddSeconds(15));
        history.Include(new(receipt.Message, ConversationHistoryRole.Assistant)).Should().BeFalse();
    }
}
