using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Conversation;

public sealed class HostedConversationHistoryContextTests
{
    [Theory]
    [InlineData("request")]
    [InlineData("body")]
    [InlineData("history")]
    [InlineData("unchanged")]
    public void OmittingOptionalTitleCannotReplaceTheAdmittedPromptOrHistory(string change)
    {
        var history = new HostedConversationHistoryContext(Request, "Original task", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddSeconds(15));
        history.Include(new(Message(1), ConversationHistoryRole.User)).Should().BeTrue();
        var ordinary = history.Context;
        history.RequestSessionTitle();
        var replacementRequest = change is "request" ? HostRequest.Create(RequestOrigin.LocalUi) : Request;
        var replacement = new ModelContextEnvelope(replacementRequest,
            ordinary.SystemPolicy, change is "body" ? "changed task" : ordinary.UserRequest,
            change is "history" ? [] : ordinary.Evidence.Select(item => item with { Request = replacementRequest }),
            ordinary.CreatedAt, ordinary.ExpiresAt, ordinary.ToolMode, ordinary.Constraints);
        if (change is "unchanged")
        {
            history.OmitSessionTitle(replacement);
            HostedConversationHistoryContext.Supports(history.Context).Should().BeTrue();
            history.Context.Evidence.Should().Equal(ordinary.Evidence);
        }
        else { history.Invoking(value => value.OmitSessionTitle(replacement)).Should().Throw<InvalidDataException>(); }
    }
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void HostedResourcePolicyExactlyMatchesCapturedPageAndMcpAvailability(bool page, bool mcp)
    {
        var ids = new List<string> { SessionMetadataTool.Id };
        if (page) { ids.Add(Kora.Core.Network.WebPageCapability.Id); }
        if (mcp) { ids.Add(Kora.Core.Mcp.ConversationMcpTool.Id); }
        var history = new HostedConversationHistoryContext(Request, "Original task", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddSeconds(15), ModelToolMode.InteractiveConversation,
            new(3, [.. ids], 3, 4, 32768, 4096, 15000));
        HostedConversationHistoryContext.Supports(history.Context).Should().BeTrue();
        var alteredIds = ids.Where(id => !string.Equals(id, Kora.Core.Mcp.ConversationMcpTool.Id, StringComparison.Ordinal)).ToList();
        if (!mcp) { alteredIds.Add(Kora.Core.Mcp.ConversationMcpTool.Id); }
        var altered = new ModelContextEnvelope(Request, history.Context.SystemPolicy, "Original task", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(15), ModelToolMode.InteractiveConversation,
            new(3, [.. alteredIds], 3, 4, 32768, 4096, 15000));
        HostedConversationHistoryContext.Supports(altered).Should().BeFalse();
    }

    [Theory]
    [InlineData("resource", true, false)]
    [InlineData("old-policy", false, false)]
    [InlineData("old-version", false, false)]
    [InlineData("no-constraints", false, false)]
    [InlineData("wrong-mode", false, false)]
    [InlineData("resource", true, true)]
    [InlineData("old-policy", false, true)]
    [InlineData("old-version", false, true)]
    [InlineData("no-constraints", false, true)]
    [InlineData("wrong-mode", false, true)]
    [InlineData("wrong-resource-policy", false, false)]
    [InlineData("wrong-resource-policy", false, true)]
    public void FreshResourceHistoryRequiresItsExactCapturedPolicyModeAndVersion(string fault, bool allowed, bool page)
    {
        var constraints = new ModelTurnConstraints(3, [page ? Kora.Core.Network.WebPageCapability.Id : SessionMetadataTool.Id],
            1, 2, 32768, 4096, 15000);
        var history = new HostedConversationHistoryContext(Request, "Original", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddSeconds(15), ModelToolMode.InteractiveConversation, constraints);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), Request, ModelProviderSelection.OllamaCandidate);
        var context = ModelToolProtocol.ReadContext(history.Context.Serialize(), provenance);
        var candidate = new ModelToolContext(provenance,
            fault is "old-policy" ? HostedConversationHistoryContext.ToolPolicy
                : fault is "wrong-resource-policy" ? page
                    ? HostedConversationHistoryContext.ResourceToolPolicy : HostedConversationHistoryContext.PageResourceToolPolicy
                    : context.SystemPolicy,
            context.UserRequest, [], fault is "wrong-mode" ? ModelToolMode.None : context.ToolMode, context.Wire,
            fault is "no-constraints" ? null : fault is "old-version"
                ? new(2, [ReadOnlyCapabilityCatalog.Version], 1, 2, 32768, 4096, 15000) : constraints);
        HostedConversationHistoryContext.Supports(candidate).Should().Be(allowed);
        if (allowed)
        {
            HostedConversationHistoryContext.NativeInput(context).Should().Contain("\"Version\":3")
                .And.Be(HostedConversationHistoryContext.NativeInput(history.Context));
        }
    }

    [Theory]
    [InlineData(ModelToolMode.None, 3)]
    [InlineData(ModelToolMode.InteractiveConversation, 1)]
    public void FreshHistoryCannotReinterpretConstraintsUnderAnotherMode(ModelToolMode mode, int version)
    {
        Action create = () => _ = new HostedConversationHistoryContext(Request, "Original", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddSeconds(15), mode, new(version, [], 0, 1, 32768, 4096, 15000));
        create.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(ModelToolMode.None, false)]
    [InlineData(ModelToolMode.None, true)]
    [InlineData(ModelToolMode.InteractiveConversation, false)]
    [InlineData(ModelToolMode.InteractiveConversation, true)]
    public void NativeHistoryFramePreservesExactInputSourcesAndConstraints(ModelToolMode mode, bool restricted)
    {
        var constraints = restricted
            ? new ModelTurnConstraints(2, mode == ModelToolMode.None ? [] : [ReadOnlyCapabilityCatalog.Version],
                mode == ModelToolMode.None ? 0 : 1, mode == ModelToolMode.None ? 1 : 2, 32768, 4096, 1000) : null;
        var history = new HostedConversationHistoryContext(Request, "  unchanged\r\nquestion ",
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), mode, constraints);
        history.Include(new(Message(1), ConversationHistoryRole.Assistant)).Should().BeTrue();
        var wire = history.Context.Serialize();
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), Request,
            ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Claude });
        var parsed = ModelToolProtocol.ReadContext(wire, provenance);
        var native = HostedConversationHistoryContext.NativeInput(history.Context);
        HostedConversationHistoryContext.NativeInput(parsed).Should().Be(native);
        if (mode == ModelToolMode.None)
        {
            native.Should().Be(Encoding.UTF8.GetString(wire));
            return;
        }
        using var json = JsonDocument.Parse(native);
        json.RootElement.GetProperty("ContextVersion").GetInt32().Should().Be(2);
        json.RootElement.GetProperty("UserRequest").GetString().Should().Be(history.Context.UserRequest);
        json.RootElement.GetProperty("Evidence")[0].GetProperty("Content").GetString()
            .Should().Be(history.Context.Evidence[0].Content);
        if (restricted)
        {
            json.RootElement.GetProperty("Constraints").GetProperty("ToolIds")[0].GetString()
                .Should().Be(ReadOnlyCapabilityCatalog.Version);
        }
        else { json.RootElement.GetProperty("Constraints").ValueKind.Should().Be(JsonValueKind.Null); }
        json.RootElement.GetProperty("MaximumOutputUtf8Bytes").GetInt32().Should().Be(ModelToolProtocol.MaximumOutputUtf8Bytes);
        json.RootElement.TryGetProperty("SystemPolicy", out _).Should().BeFalse();
        json.RootElement.TryGetProperty("Tools", out _).Should().BeFalse();
    }

    [Fact]
    public void NativeHistoryFrameRejectsUnrecognizedPolicyAndLocalOnlySources()
    {
        var history = Create();
        var local = ConversationHistoryContext.CreateEnvelope(Request, "new question",
            [new(Message(1), ConversationHistoryRole.User)], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1));
        var unsupported = new ModelContextEnvelope(Request, history.Context.SystemPolicy, "new question",
            local.Evidence, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.None);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), Request, ModelProviderSelection.OllamaCandidate);
        var parsed = ModelToolProtocol.ReadContext(unsupported.Serialize(), provenance);
        Action envelopeFrame = () => HostedConversationHistoryContext.NativeInput(unsupported);
        Action parsedFrame = () => HostedConversationHistoryContext.NativeInput(parsed);
        envelopeFrame.Should().Throw<InvalidDataException>();
        parsedFrame.Should().Throw<InvalidDataException>();
        HostedConversationHistoryContext.Supports(new ModelContextEnvelope(Request, "unknown", "new question",
            [], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.None)).Should().BeFalse();
        HostedConversationHistoryContext.Supports(new ModelContextEnvelope(Request, HostedConversationHistoryContext.Policy,
            "question", [], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            ModelToolMode.InteractiveConversation)).Should().BeFalse();
        HostedConversationHistoryContext.Supports(new ModelContextEnvelope(Request, HostedConversationHistoryContext.Policy,
            "question", [], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            ModelToolMode.None, new(2, [], 0, 1, 16000, 2000, 1000))).Should().BeFalse();
        var toolHistory = new HostedConversationHistoryContext(Request, "question", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.InteractiveConversation);
        HostedConversationHistoryContext.Supports(new ModelContextEnvelope(Request, toolHistory.Context.SystemPolicy,
            "question", [], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            ModelToolMode.ReadOnly)).Should().BeFalse();
        HostedConversationHistoryContext.Supports(new ModelContextEnvelope(Request, toolHistory.Context.SystemPolicy,
            "question", [], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            ModelToolMode.None, new(1, [], 0, 1, 16000, 2000, 1000))).Should().BeFalse();
        Action legacyConstraints = () => _ = new HostedConversationHistoryContext(Request, "question",
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.None,
            new(1, [], 0, 1, 16000, 2000, 1000));
        legacyConstraints.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void OrdinaryToolHistoryPreservesWholeSourcesAndExactSerialQuestionObservationCorrelation()
    {
        var history = new HostedConversationHistoryContext(Request, "new question", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.InteractiveConversation);
        var message = Message(1);
        history.Include(new(message, ConversationHistoryRole.Assistant)).Should().BeTrue();
        history.Include(new(message, ConversationHistoryRole.User)).Should().BeTrue();
        var copy = history.Copy();
        copy.Context.Should().BeSameAs(history.Context);
        copy.Context.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
        copy.Context.Evidence.Should().HaveCount(2);
        ClaudeObservationTools.Supports(copy.Context).Should().BeTrue();
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), Request,
            ModelProviderSelection.OllamaCandidate with { Provider = ModelProviderIdentity.Claude });
        var context = ModelToolProtocol.ReadContext(copy.Context.Serialize(), provenance);
        HostedConversationHistoryContext.Supports(context).Should().BeTrue();
        var question = new ModelClarificationQuestion(new("Which observation?", ["Version", "Readiness"]), "ask_1");
        var answer = new ModelQuestionAnswerMessage(question, new(["option-0"]), RequestOrigin.LocalUi);
        var calls = (ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(
            """{"kind":"toolCalls","calls":[{"callId":"version_1","capabilityId":"application.get_version","input":{}}]}"""u8);
        var result = ModelToolProtocol.CreateToolResult(calls.Calls[0],
            new(Kora.Core.Tools.CapabilityOutcome.Succeeded, "observed", Version: new("1.0", "recorded")));
        ModelToolProtocol.CreateRequest(provenance, null, context, [question, answer, calls, result], 3,
            clarificationAllowed: true).Messages.Should().Equal(question, answer, calls, result);
        var local = ConversationHistoryContext.CreateEnvelope(Request, "new question",
            [new(message, ConversationHistoryRole.User)], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1));
        HostedConversationHistoryContext.Supports(new ModelContextEnvelope(Request, context.SystemPolicy, context.UserRequest,
            local.Evidence, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            ModelToolMode.InteractiveConversation)).Should().BeFalse();
        var wrongMode = () => new HostedConversationHistoryContext(Request, "q", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.ReadOnly);
        wrongMode.Should().Throw<InvalidDataException>();
    }

    private static readonly HostRequest Request = HostRequest.Create(RequestOrigin.LocalUi);
    private static HostedConversationHistoryContext Create(string body = "new question") =>
        new(Request, body, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1));

    private static ConversationMessage Message(long sequence, string body = "original", bool local = false)
    {
        var request = new HostRequest(new(Guid.NewGuid()), Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request,
            ModelProviderSelection.OllamaCandidate with { Provider = local ? ModelProviderIdentity.Ollama : ModelProviderIdentity.Copilot });
        return new(request, new(1), sequence, 3, DateTimeOffset.UnixEpoch, body, ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome)
        { Version = 2, Execution = provenance, ExecutionMetadataRevision = 0, AssistantResponse = new(provenance, "genuine answer") };
    }

    [Fact]
    public void NewestWholeMessagesAreSelectedAndEmittedChronologicallyWithSharedCountBound()
    {
        var history = Create();
        for (var sequence = 10; sequence > 0; sequence--)
        {
            var message = Message(sequence);
            history.Include(new(message, ConversationHistoryRole.Assistant));
            history.Include(new(message, ConversationHistoryRole.User));
        }
        history.Selections.Should().HaveCount(16);
        history.Selections.Select(item => item.Message.Sequence).Should().Equal(Enumerable.Range(3, 8).SelectMany(value => new long[] { value, value }));
        history.Context.Evidence.Should().OnlyContain(item => item.Disclosure == ModelEvidenceDisclosure.HostedEligible
            && item.HistorySource == null && item.Request == Request);
        history.Context.RequireCompleteInputLimit();
    }

    [Fact]
    public void CompleteByteBudgetOmitsOlderWholeMessagesWithoutTruncatingOrChangingNewInput()
    {
        var history = Create("  unchanged\r\nnew input ");
        var accepted = new List<long>();
        for (var sequence = 16; sequence > 0; sequence--)
        {
            var message = Message(sequence, new string('x', 4000));
            if (history.Include(new(message, ConversationHistoryRole.User))) { accepted.Add(sequence); }
        }

        accepted.Count.Should().BeInRange(1, 15);
        accepted.Should().Equal(Enumerable.Range(17 - accepted.Count, accepted.Count).Reverse().Select(value => (long)value));
        history.Context.Serialize().Length.Should().BeLessThanOrEqualTo(ModelContextEnvelope.MaximumInputUtf8Bytes);
        history.Context.UserRequest.Should().Be("  unchanged\r\nnew input ");
        foreach (var evidence in history.Context.Evidence)
        {
            using var content = JsonDocument.Parse(evidence.Content);
            content.RootElement.GetProperty("Body").GetString().Should().Be(new string('x', 4000));
        }
    }

    [Fact]
    public void ExactCompleteLimitIsAdmittedAndOneExtraByteOmitsTheOldestWholeMessage()
    {
        var messages = Enumerable.Range(2, 8).Select(sequence => Message(sequence, new string('x', 3500))).ToArray();
        var measured = Create("q");
        foreach (var message in messages.Reverse()) { measured.Include(new(message, ConversationHistoryRole.User)); }
        var remaining = ModelContextEnvelope.MaximumInputUtf8Bytes - measured.Context.Serialize().Length;
        remaining.Should().BePositive();
        for (var index = 0; remaining > 0; index++)
        {
            var added = Math.Min(remaining, ConversationText.MaximumUtf16Characters - messages[index].Body.Length);
            messages[index] = messages[index] with { Body = messages[index].Body + new string('x', added) };
            remaining -= added;
        }
        var exact = Create("q");
        var over = Create("qq");
        foreach (var message in messages.Reverse())
        {
            exact.Include(new(message, ConversationHistoryRole.User)).Should().BeTrue();
            over.Include(new(message, ConversationHistoryRole.User));
        }
        exact.Context.Serialize().Length.Should().Be(ModelContextEnvelope.MaximumInputUtf8Bytes);
        over.Selections.Should().HaveCount(7);
        over.Selections.Min(item => item.Message.Sequence).Should().Be(3);
        exact.Include(new(Message(1), ConversationHistoryRole.User)).Should().BeFalse();
    }

    [Fact]
    public void OverBudgetNewMessageAloneFailsAndForeignHistoryCannotBeDisclosed()
    {
        var over = () => Create(new string('x', ModelContextEnvelope.MaximumInputUtf8Bytes));
        over.Should().Throw<InvalidDataException>();
        var history = Create();
        var foreign = Message(1);
        var request = new HostRequest(foreign.Request.RequestId, new(Guid.NewGuid()), foreign.Request.TaskId,
            foreign.Request.Origin);
        var provenance = foreign.Execution! with { Request = request };
        foreign = foreign with { Request = request, Execution = provenance, AssistantResponse = new(provenance, "foreign answer") };
        history.Invoking(value => value.Include(new(foreign, ConversationHistoryRole.User))).Should().Throw<InvalidDataException>();
        history.Context.Evidence.Should().BeEmpty();
    }

    [Fact]
    public void UnknownLocalAnswersAndFailedOrPendingHostOutcomesAreNotEvidence()
    {
        var history = Create();
        var local = Message(1, local: true);
        history.Include(new(local, ConversationHistoryRole.Assistant)).Should().BeFalse();
        history.Include(new(local, ConversationHistoryRole.User)).Should().BeTrue();
        var request = new HostRequest(new(Guid.NewGuid()), Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var failed = new ConversationMessage(request, new(1), 2, 2, DateTimeOffset.UnixEpoch,
            "failed", ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed);
        history.Include(new(failed, ConversationHistoryRole.User)).Should().BeFalse();
        history.Include(new(failed with { Revision = 1, Outcome = null, Reason = null }, ConversationHistoryRole.User)).Should().BeFalse();
        history.Context.Evidence.Should().ContainSingle();
    }

    [Fact]
    public void ToolVariantCarriesTheConversationToolSetAndPolicyThroughCopiesAndIncludedHistory()
    {
        var history = new HostedConversationHistoryContext(Request, "new question", DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.InteractiveConversation);
        history.Context.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
        history.Context.SystemPolicy.Should().Be(HostedConversationHistoryContext.ToolPolicy)
            .And.Contain(Kora.Core.Tools.ScreenTools.ModelPolicy);
        history.Context.Tools.Should().Equal(ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation));
        HostedConversationHistoryContext.Supports(history.Context).Should().BeTrue();
        var copy = history.Copy();
        copy.Include(new(Message(1), ConversationHistoryRole.User)).Should().BeTrue();
        copy.Context.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
        copy.Context.SystemPolicy.Should().Be(HostedConversationHistoryContext.ToolPolicy);
        copy.Context.Evidence.Should().ContainSingle().Which.Disclosure.Should().Be(ModelEvidenceDisclosure.HostedEligible);
        history.Context.Evidence.Should().BeEmpty("the copy owns its own selection");
        HostedConversationHistoryContext.Supports(copy.Context).Should().BeTrue();
        ClaudeObservationTools.Supports(copy.Context).Should().BeTrue();
        Create().Context.ToolMode.Should().Be(ModelToolMode.None, "the default variant remains tool-free");
    }

    [Fact]
    public void HostedHistoryDoesNotChangeExistingReviewedLocalOnlyClassification()
    {
        var source = Message(1);
        var local = ConversationHistoryContext.CreateEnvelope(Request, "new question",
            [new(source, ConversationHistoryRole.User)], DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1));
        local.Evidence.Should().OnlyContain(item => item.Disclosure == ModelEvidenceDisclosure.LocalOnly && item.HistorySource != null);
        ClaudeObservationTools.Supports(local).Should().BeFalse();
        var history = Create();
        history.Include(new(source, ConversationHistoryRole.User));
        ClaudeObservationTools.Supports(history.Context).Should().BeTrue();
        HostedConversationHistoryContext.Supports(new ModelContextEnvelope(Request, HostedConversationHistoryContext.Policy, "q",
            local.Evidence, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.None)).Should().BeFalse();
    }
}
