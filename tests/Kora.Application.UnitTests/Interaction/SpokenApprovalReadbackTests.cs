using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Interaction;
using Kora.Application.Mcp;
using Kora.Application.Screen;
using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Mcp;
using Kora.Core.Network;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Interaction;

[Collection("Host tracing")]
public sealed class SpokenApprovalReadbackTests
{
    internal static readonly Uri PageAddress = new("https://example.com/exact?item=42");

    internal static async Task<HostQuestionRecord> PresentPage(InteractionFixture f)
    {
        BindUntilAnswered(f);
        var binding = f.Store.Snapshot.Proposal!.Binding;
        f.ChangeProposal(binding: new(WebPageAccessBinding.ActionId, binding.SourcePartition, binding.SkillId,
            binding.DefinitionDigest, binding.DeclaredResourceDigest, binding.TrackedContentDigest, binding.ImplementationDigest,
            binding.InvocationDigest, binding.ResourceDigest, binding.IdentityDigest,
            WebPageAccessBinding.DestinationDigest(PageAddress), binding.TransformationDigest, binding.PolicyRevision));
        return (await f.RunAsync(() => f.Authorization.PresentWebPageOnceAsync(f.Request, PageAddress, CancellationToken.None))).Question!;
    }

    internal static McpReview Mcp(bool stdio, bool source = true)
    {
        var identity = stdio
            ? new McpConnectionIdentity(new McpStdioEndpoint(@"C:\Installed\reference.exe", ["--stdio"],
                @"C:\Workspace", new Dictionary<string, string>(StringComparer.Ordinal)))
            : new McpConnectionIdentity(new McpAccountReference(Guid.NewGuid(), new(1), Guid.NewGuid(),
                new(new Uri("https://example.com/mcp"))));
        return new(McpReviewStage.Invocation, identity, "Synthetic account", "search", """{"type":"object"}""",
            """{"query":"private-native-argument"}""")
        { Source = source ? new("reference", @"C:\Workspace\mcp.json", Hash("source")) : null };
    }

    internal static void BindMcp(InteractionFixture f, McpReview review)
    {
        BindUntilAnswered(f);
        var source = review.Source;
        f.ChangeProposal(binding: new("mcp.read-only", "mcp", "search",
            Hash(review.InputSchema ?? "connection"), source is null ? Hash("source") : Hash(JsonSerializer.Serialize(source)),
            source?.Revision ?? Hash("source"), Hash("implementation"), review.InvocationDigest,
            Hash(review.ToolName ?? "connection"), review.Identity.Digest,
            review.Identity.Account?.Destination.Digest ?? review.Identity.Digest, Hash("transform"), new(1)));
    }

    internal static async Task<HostQuestionRecord> PresentMcp(InteractionFixture f, McpReview review)
    {
        BindMcp(f, review);
        return (await f.RunAsync(() => f.Authorization.PresentMcpOnceAsync(f.Request, review, CancellationToken.None))).Question!;
    }

    private static void BindUntilAnswered(InteractionFixture f) =>
        f.Store.Change(snapshot => snapshot with
        {
            Proposal = new(f.Request, snapshot.Proposal!.ProposalId, snapshot.Proposal.Revision,
                snapshot.Proposal.Binding, snapshot.Proposal.Effect, HostInteractionLifetime.UntilAnswered),
        });

    [Fact]
    public async Task PageReadbackPinsTheCompleteUrlHostAndCard()
    {
        using var f = new InteractionFixture();
        var question = await PresentPage(f);
        var readback = SpokenApprovalReadback.ForWebPage(question, PageAddress);
        readback.Text.Should().Contain(question.Spec.Text).And.Contain("Exact URL: " + PageAddress.AbsoluteUri)
            .And.Contain("Host: example.com");
        readback.Matches(question).Should().BeTrue();
        readback.Matches(question with { Key = question.Key.Next() }).Should().BeFalse();
        readback.ToString().Should().Be(nameof(SpokenApprovalReadback));
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("generic")]
    [InlineData("source")]
    [InlineData("destination")]
    public async Task PageReadbackRefusesUnboundOrRelabeledCards(string boundary)
    {
        using var f = new InteractionFixture();
        var question = boundary is "ordinary" ? await f.QuestionAsync()
            : boundary is "generic" ? (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!
            : await PresentPage(f);
        if (boundary is "source")
        { question = question with { Spec = new("Relabeled", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "host-operation") }; }
        Action readback = () => SpokenApprovalReadback.ForWebPage(question,
            boundary is "destination" ? new("https://other.example/") : PageAddress);
        readback.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task McpReadbackNamesServerToolAndDisclosureWithoutToolArguments(bool stdio, bool source)
    {
        using var f = new InteractionFixture();
        var review = Mcp(stdio, source);
        var question = await PresentMcp(f, review);
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        var readback = SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        readback.Text.Should().Contain(question.Spec.Text).And.Contain("Tool: search")
            .And.Contain("Server: " + (source ? "reference" : review.Identity.NativeDestination))
            .And.Contain("Destination: " + review.Identity.NativeDestination)
            .And.NotContain(review.Arguments!).And.NotContain(review.InputSchema!);
        readback.Matches(question).Should().BeTrue();
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("source")]
    [InlineData("tool")]
    public async Task McpReadbackRejectsChangedOrRelabeledReview(string boundary)
    {
        using var f = new InteractionFixture();
        var review = Mcp(false);
        var question = boundary is "ordinary" ? await f.QuestionAsync() : await PresentMcp(f, review);
        if (boundary is "source")
        { question = question with { Spec = new("Changed", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-stdio-read-only") }; }
        Action readback = () => SpokenApprovalReadback.ForMcpToolCall(question,
            boundary is "tool" ? review with { ToolName = "other" } : review);
        readback.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("process")]
    [InlineData("capability")]
    [InlineData("missing-tool")]
    [InlineData("selection-missing-tool")]
    [InlineData("selection-capability")]
    public async Task NonToolMcpConsentNeverAcquiresSpokenReadback(string boundary)
    {
        using var f = new InteractionFixture();
        var review = Mcp(true);
        var question = await PresentMcp(f, review);
        review = boundary switch
        {
            "process" => review with { ProcessAction = "launch" },
            "capability" => review with { Capability = new(McpCapabilityKind.Tool, "search", "search", review.InputSchema!) },
            "selection-missing-tool" => review with { Stage = McpReviewStage.ToolSelection, ToolName = null },
            "selection-capability" => review with { Stage = McpReviewStage.ToolSelection,
                Capability = new(McpCapabilityKind.Tool, "search", "search", review.InputSchema!) },
            _ => review with { ToolName = null },
        };
        SpokenApprovalReadback.ForMcpToolCall(question, review).Should().BeNull();
    }

    [Theory]
    [InlineData(false, McpReviewStage.Connection)]
    [InlineData(true, McpReviewStage.Connection)]
    [InlineData(false, McpReviewStage.ToolSelection)]
    [InlineData(true, McpReviewStage.ToolSelection)]
    public async Task PreparationReadbackPinsDestinationAccountAndSelectionWithoutInvokingTools(bool stdio, McpReviewStage stage)
    {
        using var f = new InteractionFixture();
        var review = Mcp(stdio) with { Stage = stage, Arguments = null };
        if (stage == McpReviewStage.Connection) { review = review with { ToolName = null, InputSchema = null }; }
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        readback.Text.Should().Contain("Server: reference").And.Contain("Destination: " + review.Identity.NativeDestination)
            .And.Contain("Account or local profile: Synthetic account").And.Contain("no tool invocation is approved.");
        if (stage == McpReviewStage.ToolSelection)
        {
            readback.Text.Should().Contain("Tool: search").And.Contain("Schema SHA-256: " + Hash(review.InputSchema!))
                .And.NotContain(review.InputSchema!);
        }
        else { readback.Text.Should().Contain("Connection and bounded discovery only").And.NotContain("Tool:"); }
        readback.Matches(question with { Key = question.Key.Next() }).Should().BeFalse();
        var changed = review with { Identity = Mcp(!stdio).Identity };
        FluentActions.Invoking(() => SpokenApprovalReadback.ForMcpToolCall(question, changed))
            .Should().Throw<InvalidOperationException>();
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    internal static async Task<HostQuestionRecord> PresentScreen(InteractionFixture f, string? sourceId = null,
        HostOperationEffect? effect = null)
    {
        BindUntilAnswered(f);
        f.ChangeProposal(binding: ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Capture, ModelProviderIdentity.Claude),
            effect: effect);
        var spec = new QuestionSpec("Allow screen capture for Claude?", QuestionKind.SingleChoice,
            [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
            purpose: "authorization", sourceId: sourceId ?? ScreenToolPermissionPolicy.QuestionSourceId(ScreenTools.Capture));
        return (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request, spec, CancellationToken.None))).Question!;
    }

    [Fact]
    public async Task ScreenReadbackNamesTheExactToolAndDestinationOfItsCard()
    {
        using var f = new InteractionFixture();
        var question = await PresentScreen(f);
        HostAuthorizationService.SupportsSpokenReply(question).Should().BeTrue();
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        var readback = SpokenApprovalReadback.ForScreenTool(question);
        readback.Text.Should().Contain(question.Spec.Text).And.Contain("Tool: " + ScreenTools.Capture)
            .And.Contain("Destination: Claude");
        readback.Matches(question).Should().BeTrue();
    }

    [Theory]
    [InlineData("ordinary", false)]
    [InlineData("generic", false)]
    [InlineData("relabeled", false)]
    [InlineData("effect", true)]
    public async Task ScreenReadbackRefusesUnboundRelabeledOrWideningCards(string boundary, bool required)
    {
        using var f = new InteractionFixture();
        var question = boundary switch
        {
            "ordinary" => await f.QuestionAsync(),
            "generic" => (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!,
            "relabeled" => await PresentScreen(f, ScreenToolPermissionPolicy.QuestionSourceId(ScreenTools.Monitors)),
            _ => await PresentScreen(f, effect: HostOperationEffect.BoundedWrite),
        };
        SpokenApprovalReadback.IsRequired(question).Should().Be(required);
        if (boundary is not ("ordinary" or "generic")) { HostAuthorizationService.SupportsSpokenReply(question).Should().BeFalse(); }
        Action readback = () => SpokenApprovalReadback.ForScreenTool(question);
        readback.Should().Throw<InvalidOperationException>();
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SkillToolReadbackNamesTheExactSkillWithoutOriginalArguments(bool stdio)
    {
        using var f = new InteractionFixture();
        var review = Mcp(stdio) with { Skill = new("reference-skill", Hash("skill"), "original private request", Hash("arguments")) };
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        readback.Text.Should().Contain("Skill: reference-skill").And.Contain("Tool: search")
            .And.NotContain(review.Arguments!).And.NotContain(review.Skill.OriginalRequest);
    }

    internal static McpReview Continuation(bool structured = true) => Mcp(false) with
    {
        Stage = McpReviewStage.ResultContinuation,
        Continuation = new(new("mcp.search", Hash("source"), DateTimeOffset.UnixEpoch, "complete private result",
            structured ? """{"value":42}""" : null), "original task", "conversation", RequestOrigin.LocalUi, 1),
    };

    internal static McpReview CapabilityReview(McpCapabilityKind kind = McpCapabilityKind.Prompt,
        McpReviewStage stage = McpReviewStage.Invocation, bool stdio = false)
    {
        var review = Mcp(stdio);
        var capability = new McpCapability(kind, "reference-id", "Reference capability", """{"name":"Reference capability"}""");
        return review with
        {
            Stage = stage, ToolName = capability.Id, InputSchema = capability.DefinitionJson, Capability = capability,
            Arguments = kind == McpCapabilityKind.ResourceTemplate
                ? """{"Parameters":"{\"query\":\"private-native-argument\"}","ResourceUri":"data://private-native-argument"}"""
                : """{"query":"private-native-argument"}""",
            ContentContinuation = stage == McpReviewStage.ResultContinuation
                ? new(capability, new([new("first complete private block", "data://item", "text/plain", "user"),
                    new("last complete private block", null, null, "assistant")]),
                    DateTimeOffset.UnixEpoch, "original task", "conversation", RequestOrigin.LocalUi, 1)
                : null,
        };
    }

    [Theory]
    [InlineData(McpCapabilityKind.Resource, McpReviewStage.Invocation, false)]
    [InlineData(McpCapabilityKind.ResourceTemplate, McpReviewStage.Invocation, false)]
    [InlineData(McpCapabilityKind.Prompt, McpReviewStage.Invocation, true)]
    [InlineData(McpCapabilityKind.Resource, McpReviewStage.ToolSelection, true)]
    [InlineData(McpCapabilityKind.Prompt, McpReviewStage.Invocation, false, false)]
    [InlineData(McpCapabilityKind.Prompt, McpReviewStage.Invocation, false, true, true)]
    public async Task CapabilityReadbackNamesTheExactCapabilityAndOnlyArgumentNames(
        McpCapabilityKind kind, McpReviewStage stage, bool stdio, bool source = true, bool provider = false)
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview(kind, stage, stdio);
        if (!source) { review = review with { Source = null }; }
        if (provider) { review = ForSelectedProvider(f, review); }
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForMcpCapability(question, review)!;
        readback.Text.Should().Contain("Server: " + (source ? "reference" : review.Identity.NativeDestination))
            .And.Contain("Capability: " + kind + " Reference capability")
            .And.NotContain("private-native-argument").And.NotContain(review.InputSchema!);
        if (provider) { readback.Text.Should().Contain("Result-use provider: Claude"); }
        if (stage == McpReviewStage.ToolSelection)
        { readback.Text.Should().Contain("Capability selection only; no invocation is approved."); }
        else
        { readback.Text.Should().Contain("Argument names (values shown on screen): " + (kind == McpCapabilityKind.Resource ? "(none)" : "query")); }
        readback.Matches(question).Should().BeTrue();
        foreach (var changed in new[]
        {
            review with { Capability = review.Capability! with { Name = "Substitute" } },
            review with { Capability = review.Capability! with { Kind = McpCapabilityKind.Tool } },
            review with { Arguments = "{}" },
        })
        { changed.IsBoundTo(question.Proposal!).Should().BeFalse(); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ContentContinuationReadbackPinsCompleteBlocksRolesResourcesAndDestination(bool provider, bool noSource)
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview(stage: McpReviewStage.ResultContinuation);
        if (provider) { review = ForSelectedProvider(f, review); }
        if (noSource) { review = review with { Source = null }; }
        var question = await PresentMcp(f, review);
        var readback = SpokenApprovalReadback.ForResultContinuation(question, review)!;
        readback.Text.Should().Contain("Capability: Prompt Reference capability")
            .And.Contain(review.ContentContinuation!.Document.Display)
            .And.NotContain("private-native-argument");
        if (provider) { readback.Text.Should().Contain("Result-use provider: Claude"); }
        readback.Matches(question with { Key = question.Key.Next() }).Should().BeFalse();
        var altered = review with { ContentContinuation = review.ContentContinuation with
            { Document = new([new("substituted", null, null, null)]) } };
        altered.IsBoundTo(question.Proposal!).Should().BeFalse();
        FluentActions.Invoking(() => SpokenApprovalReadback.ForResultContinuation(question, altered))
            .Should().Throw<InvalidOperationException>();
        (review with { Capability = review.Capability! with { Name = "Changed" } })
            .IsBoundTo(question.Proposal!).Should().BeFalse();
        question.Spec.Options.Select(option => option.Id).Should().Equal("once");
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("relabeled")]
    [InlineData("transport")]
    [InlineData("changed")]
    [InlineData("tool")]
    [InlineData("process")]
    [InlineData("missing")]
    public async Task CapabilityReadbackRejectsUnboundOrIneligibleCards(string boundary)
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview();
        var question = boundary is "ordinary" ? await f.QuestionAsync() : await PresentMcp(f, review);
        if (boundary is "relabeled")
        { question = question with { Spec = new("Changed", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-native-review") }; }
        if (boundary is "transport")
        { question = question with { Spec = new("Changed", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-stdio-read-only") }; }
        if (boundary is "changed") { review = review with { Arguments = "{}" }; }
        if (boundary is "tool" or "process" or "missing")
        {
            review = boundary switch
            {
                "tool" => review with { Capability = review.Capability! with { Kind = McpCapabilityKind.Tool } },
                "process" => review with { ProcessAction = "launch" },
                _ => review with { ToolName = null },
            };
            SpokenApprovalReadback.ForMcpCapability(question, review).Should().BeNull();
        }
        else
        { FluentActions.Invoking(() => SpokenApprovalReadback.ForMcpCapability(question, review)).Should().Throw<InvalidOperationException>(); }
    }

    [Theory]
    [InlineData("missing-capability")]
    [InlineData("mismatched-capability")]
    [InlineData("unsupported-capability")]
    [InlineData("missing-name")]
    [InlineData("missing-content")]
    [InlineData("missing-both")]
    public async Task IncompleteOrMismatchedContentCannotAcquireASpokenContinuation(string boundary)
    {
        using var f = new InteractionFixture();
        var review = CapabilityReview(stage: McpReviewStage.ResultContinuation);
        var question = await PresentMcp(f, review);
        var changed = boundary switch
        {
            "missing-capability" => review with { Capability = null },
            "mismatched-capability" => review with { Capability = review.Capability! with { Name = "Changed" } },
            "unsupported-capability" => review with
            {
                Capability = review.Capability! with { Kind = McpCapabilityKind.Tool },
                ContentContinuation = review.ContentContinuation! with
                    { Capability = review.Capability with { Kind = McpCapabilityKind.Tool } },
            },
            "missing-name" => review with { ToolName = null },
            "missing-content" => review with { ContentContinuation = null },
            _ => review with { Capability = null, ContentContinuation = null },
        };
        SpokenApprovalReadback.ForResultContinuation(question, changed).Should().BeNull();
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Questions.Single().Should().Be(question);
    }

    internal static McpReview ForSelectedProvider(InteractionFixture f, McpReview review,
        ModelProviderIdentity provider = ModelProviderIdentity.Claude) => review with
    {
        Conversation = new(new(new(Guid.NewGuid()), f.Request,
            ModelProviderSelection.OllamaCandidate with { Provider = provider }), null,
            new(McpCapabilityKind.Tool, review.ToolName!, review.Arguments!)),
    };

    [Theory]
    [InlineData(ModelProviderIdentity.Ollama, false)]
    [InlineData(ModelProviderIdentity.Claude, false)]
    [InlineData(ModelProviderIdentity.Ollama, true)]
    [InlineData(ModelProviderIdentity.Claude, true)]
    public async Task SelectedProviderReadbackPinsTheProviderAndRejectsChangedDestination(ModelProviderIdentity provider, bool continuation)
    {
        using var f = new InteractionFixture();
        var review = ForSelectedProvider(f, continuation ? Continuation() : Mcp(false), provider);
        var question = await PresentMcp(f, review);
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        var readback = continuation ? SpokenApprovalReadback.ForResultContinuation(question, review)!
            : SpokenApprovalReadback.ForMcpToolCall(question, review)!;
        readback.Text.Should().Contain("Result-use provider: " + provider).And.Contain("Server: reference")
            .And.Contain("Tool: search").And.NotContain(review.Arguments!);
        if (continuation)
        {
            question.Spec.SourceId.Should().Be("mcp-selected-provider-result-continuation");
            readback.Text.Should().Contain(review.Continuation!.Result.Text).And.Contain(review.Continuation.Result.StructuredJson!);
        }
        var changed = review with { Conversation = review.Conversation! with
            { Execution = review.Conversation.Execution with { Selection = ModelProviderSelection.OllamaCandidate with
                { Provider = provider == ModelProviderIdentity.Claude ? ModelProviderIdentity.Ollama : ModelProviderIdentity.Claude } } } };
        Action changedDestination = () =>
        {
            if (continuation) { SpokenApprovalReadback.ForResultContinuation(question, changed); }
            else { SpokenApprovalReadback.ForMcpToolCall(question, changed); }
        };
        changedDestination.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ContinuationReadbackCannotRelabelSelectedProviderAndLegacyLocalCards(bool selectedProvider)
    {
        using var f = new InteractionFixture();
        var review = selectedProvider ? ForSelectedProvider(f, Continuation()) : Continuation();
        var question = await PresentMcp(f, review);
        question = question with { Spec = new(question.Spec.Text, QuestionKind.SingleChoice, question.Spec.Options,
            purpose: "authorization", sourceId: selectedProvider ? "mcp-local-result-continuation" : "mcp-selected-provider-result-continuation") };
        Action readback = () => SpokenApprovalReadback.ForResultContinuation(question, review);
        readback.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(true, false)]
    public async Task ContinuationReadbackBindsAndSpeaksTheCompleteActualResult(bool structured, bool source = true)
    {
        using var f = new InteractionFixture();
        var review = Continuation(structured);
        if (!source) { review = review with { Source = null }; }
        var question = await PresentMcp(f, review);
        SpokenApprovalReadback.IsRequired(question).Should().BeTrue();
        var readback = SpokenApprovalReadback.ForResultContinuation(question, review)!;
        readback.Text.Should().Contain("Server: " + (source ? "reference" : review.Identity.NativeDestination)).And.Contain("Tool: search")
            .And.Contain(review.Continuation!.Result.Text)
            .And.Contain(review.Continuation.Result.StructuredJson ?? "(none)").And.NotContain(review.Arguments!);
        readback.Matches(question).Should().BeTrue();
        var result = await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["perpetual"]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Grants.Should().BeEmpty();
        (await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["once"]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None))).Grant!.Scope.Should().Be(OperationGrantScope.Once);
    }

    [Theory]
    [InlineData("not-continuation")]
    [InlineData("changed-result")]
    [InlineData("source")]
    [InlineData("spoken-source")]
    public async Task ContinuationReadbackRefusesMissingOrChangedEvidence(string boundary)
    {
        using var f = new InteractionFixture();
        var review = Continuation();
        var question = await PresentMcp(f, review);
        if (boundary is "not-continuation")
        {
            SpokenApprovalReadback.ForResultContinuation(question, Mcp(false)).Should().BeNull();
            return;
        }
        if (boundary is "source")
        { question = question with { Spec = new("Relabeled", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-native-review") }; }
        else if (boundary is "spoken-source")
        { question = question with { Spec = new("Relabeled", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-https-read-only") }; }
        else { review = review with { Continuation = review.Continuation! with
            { Result = review.Continuation.Result with { Text = "changed" } } }; }
        Action readback = () => SpokenApprovalReadback.ForResultContinuation(question, review);
        readback.Should().Throw<InvalidOperationException>();
    }
}
