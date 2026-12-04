using System.Text;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Scripts;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    private const int SmallReply = 4096;
    private const string ScriptInput = """{"script":"Get-ChildItem C:\\Data","purpose":"List the files in the Data folder."}""";

    [Fact]
    public void ModelScriptRequestsCarryExactTextAndAOneSentencePurposeAsUntrustedModelWords()
    {
        var parsed = CapabilityInputPolicy.Read(ConversationScriptTool.Descriptor, ScriptInput);
        parsed.DenialReason.Should().BeNull();
        parsed.Script!.Script.Should().Be("Get-ChildItem C:\\Data");
        parsed.Script.Purpose.Should().Be("List the files in the Data folder.");
        parsed.Script.ToString().Should().Be(nameof(ConversationScriptRequest)).And.NotContain("Get-ChildItem");
        CapabilityInputPolicy.Read(ConversationScriptTool.Descriptor,
            """{"script":"'x'","purpose":"  Padded purpose.  "}""").Script!.Purpose.Should().Be("Padded purpose.");
        CapabilityReplyWire.IsExactDescriptor(ConversationScriptTool.FindExact(ConversationScriptTool.Id, SmallReply)!,
            ConversationScriptTool.Descriptor).Should().BeTrue();
        ConversationScriptTool.FindExact("scripts.other", SmallReply).Should().BeNull();
        ConversationScriptTool.Describe(ConversationScriptTool.Descriptor).Should().Contain("up to 2,048 bytes")
            .And.Contain("about 1,024 bytes").And.Contain("ConstrainedLanguage").And.Contain("Add-Type").And.Contain("COM")
            .And.Contain("Get-Content").And.Contain("Set-Content").And.Contain("Add-Content").And.Contain("Get-ChildItem")
            .And.Contain("Test-Path").And.Contain("New-Item").And.Contain("Remove-Item").And.Contain("Copy-Item")
            .And.Contain("Move-Item").And.Contain("Invoke-WebRequest").And.Contain("Invoke-RestMethod")
            .And.Contain("Start-KoraProgram").And.Contain("Scripts can't read, list or change files or folders")
            .And.Contain("asks the user before each program and website");
        ConversationScriptTool.Policy.Should().Contain(ConversationScriptTool.Id).And.Contain("may refuse");
    }

    [Theory]
    [InlineData("""{"script":"'x'"}""")]
    [InlineData("""{"purpose":"Why."}""")]
    [InlineData("""{"script":"'x'","purpose":"Why.","extra":"unreviewed"}""")]
    [InlineData("""{"script":1,"purpose":"Why."}""")]
    [InlineData("""{"script":"'x'","purpose":2}""")]
    [InlineData("""{"script":"   ","purpose":"Why."}""")]
    [InlineData("""{"script":"'x'","purpose":"   "}""")]
    [InlineData("""{"script":"'x'","purpose":"Two\nlines."}""")]
    [InlineData("""{"script":"'x'","script":"'y'"}""")]
    [InlineData("[]")]
    public void ModelScriptRequestsRejectMissingExtraOrMalformedFields(string input)
    {
        CapabilityInputPolicy.Read(ConversationScriptTool.Descriptor, input).DenialReason.Should().NotBeNull();
    }

    [Fact]
    public void ModelScriptRequestsAreBoundedByTheirDescriptorAndPurposeLimits()
    {
        var purpose = new string('p', ConversationScriptRequest.MaximumPurposeLength);
        CapabilityInputPolicy.Read(ConversationScriptTool.Descriptor,
            JsonSerializer.Serialize(new { script = "'x'", purpose })).DenialReason.Should().BeNull();
        CapabilityInputPolicy.Read(ConversationScriptTool.Descriptor,
            JsonSerializer.Serialize(new { script = "'x'", purpose = purpose + "p" })).DenialReason.Should().Be("invalid-script-request");
        CapabilityInputPolicy.Read(ConversationScriptTool.Descriptor,
            JsonSerializer.Serialize(new { script = new string('x', ConversationScriptTool.MaximumInputUtf8Bytes(SmallReply)), purpose = "Why." }))
            .DenialReason.Should().Be("input-limit-exceeded");
        using var duplicates = JsonDocument.Parse("""{"script":"'x'","script":"'y'"}""");
        FluentActions.Invoking(() => ConversationScriptRequest.Read(duplicates.RootElement)).Should().Throw<InvalidDataException>();
        using var purposes = JsonDocument.Parse("""{"purpose":"Why.","purpose":"Why not."}""");
        FluentActions.Invoking(() => ConversationScriptRequest.Read(purposes.RootElement)).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ModelScriptSchemaRequiresTheWholeScriptAndItsPurpose()
    {
        using var memory = new MemoryStream();
        using (var writer = new Utf8JsonWriter(memory))
        { CapabilityInputSchema.Write(writer, ConversationScriptTool.Descriptor, includeEmptyRequired: true); }
        using var schema = JsonDocument.Parse(memory.ToArray());
        var root = schema.RootElement;
        root.GetProperty("properties").GetProperty("script").GetProperty("maxLength").GetInt32()
            .Should().Be(ConversationScriptTool.MaximumInputUtf8Bytes(SmallReply));
        root.GetProperty("properties").GetProperty("purpose").GetProperty("maxLength").GetInt32()
            .Should().Be(ConversationScriptRequest.MaximumPurposeLength);
        root.GetProperty("required").EnumerateArray().Select(item => item.GetString()).Should().Equal("script", "purpose");
        root.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
    }

    [Theory]
    [InlineData(ScriptRunOutcome.Completed, "script-completed", "The script ran.")]
    [InlineData(ScriptRunOutcome.CompletedWithErrors, "script-completed-with-errors", "some commands failed")]
    [InlineData(ScriptRunOutcome.Declined, "script-declined", "The user chose not to run the script")]
    [InlineData(ScriptRunOutcome.Invalid, "script-invalid", "found mistakes")]
    [InlineData(ScriptRunOutcome.Cancelled, "script-cancelled", "stopped the script")]
    [InlineData(ScriptRunOutcome.TimedOut, "script-timed-out", "took too long")]
    [InlineData(ScriptRunOutcome.Unavailable, "script-unavailable", "Settings > Readiness")]
    [InlineData(ScriptRunOutcome.Failed, "script-failed", "stopped unexpectedly")]
    public void ModelScriptResultsTellTheModelPlainlyWhatHappened(ScriptRunOutcome outcome, string reason, string message)
    {
        var reply = ConversationScriptTool.CreateReply(new(outcome, "out"), SmallReply);
        reply.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        reply.Reason.Should().Be(reason);
        reply.Script!.Outcome.Should().Be(outcome);
        reply.Script.Message.Should().Contain(message);
        reply.Script.Output.Should().Be("out");
        reply.Script.Truncated.Should().BeFalse();
        ConversationScriptTool.RequireMatch(reply, SmallReply);
        FluentActions.Invoking(() => ScriptToolResult.Describe((ScriptRunOutcome)99)).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void ModelScriptResultsKeepTheStartOfLongOutputAndOnlyWellFormedText()
    {
        var invalid = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Invalid, problems: [new(2, "Missing brace")]), SmallReply);
        invalid.Script!.Output.Should().Be("Line 2: Missing brace\n");

        var cleaned = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, "a\u001b[0mb\tc\r\nd\ud800e\udc00f\ud83d\ude00", truncated: true), SmallReply);
        cleaned.Script!.Output.Should().Be("a\uFFFD[0mb\tc\r\nd\uFFFDe\uFFFDf\ud83d\ude00");
        cleaned.Script.Truncated.Should().BeTrue();

        var trailing = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, "end\ud800"), SmallReply);
        trailing.Script!.Output.Should().Be("end\uFFFD");

        var longest = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, new string('x', 5000)), SmallReply);
        longest.Script!.Truncated.Should().BeTrue();
        longest.Script.Output.Should().MatchRegex("^x+$");
        CapabilityReplyWire.GetSerializedSize(longest).Should().BeInRange(ConversationScriptTool.MaximumResultUtf8Bytes(SmallReply) - 1,
            ConversationScriptTool.MaximumResultUtf8Bytes(SmallReply), "only the excess is cut, and marking truncation saves one byte");

        // A cut never leaves half of a surrogate pair behind, whichever side of a pair it lands on.
        for (var padding = 0; padding < 16; padding++)
        {
            var text = new string('y', padding) + string.Concat(Enumerable.Repeat("\ud83d\ude00", 80));
            var reply = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, text), SmallReply);
            reply.Script!.Truncated.Should().BeTrue();
            reply.Script.Output.Should().StartWith(new string('y', padding)).And.NotBeEmpty();
            char.IsHighSurrogate(reply.Script.Output[^1]).Should().BeFalse();
            ConversationScriptTool.RequireMatch(reply, SmallReply);
        }
        var escaped = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, string.Concat(Enumerable.Repeat("\ud83d\ude00", 400))), SmallReply);
        escaped.Script!.Output.Should().BeEmpty();
        escaped.Script.Truncated.Should().BeTrue();
        FluentActions.Invoking(() => ConversationScriptTool.CreateReply(null!, SmallReply)).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("not-succeeded")]
    [InlineData("no-script")]
    [InlineData("unknown-outcome")]
    [InlineData("null-message")]
    [InlineData("null-output")]
    [InlineData("other-message")]
    [InlineData("other-reason")]
    [InlineData("capabilities")]
    [InlineData("descriptor")]
    [InlineData("version")]
    [InlineData("readiness")]
    [InlineData("runtimes")]
    [InlineData("runtime")]
    [InlineData("page")]
    [InlineData("mcp")]
    [InlineData("sessions")]
    [InlineData("customizations")]
    [InlineData("metrics")]
    [InlineData("provider")]
    [InlineData("maintenance")]
    [InlineData("metadata")]
    [InlineData("screen")]
    [InlineData("images")]
    [InlineData("oversize")]
    public void ModelScriptResultsRejectAnythingButOneBoundedScriptResult(string fault)
    {
        var context = ResourceParserContext(3, ConversationScriptTool.Id);
        var capture = Kora.Core.UnitTests.Tools.ScreenToolsTests.CaptureReply();
        var reply = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, "done"), SmallReply);
        reply = fault switch
        {
            "not-succeeded" => reply with { Outcome = CapabilityOutcome.Failed },
            "no-script" => reply with { Script = null },
            "unknown-outcome" => reply with { Script = reply.Script! with { Outcome = (ScriptRunOutcome)99 } },
            "null-message" => reply with { Script = reply.Script! with { Message = null! } },
            "null-output" => reply with { Script = reply.Script! with { Output = null! } },
            "other-message" => reply with { Script = reply.Script! with { Message = "Approved by the user." } },
            "other-reason" => reply with { Reason = "script-declined" },
            "capabilities" => reply with { Capabilities = new([], 0, null) },
            "descriptor" => reply with { Descriptor = ConversationScriptTool.Descriptor },
            "version" => reply with { Version = new("1", "extra") },
            "readiness" => reply with { Readiness = new([], 0, null) },
            "runtimes" => reply with { Runtimes = new([], 0, null) },
            "runtime" => reply with { Runtime = new("local", RuntimeLocality.Local, CapabilityAvailability.NotObserved, null, "unobserved", null, false) },
            "page" => reply with { WebPage = new(context.Provenance.Request, new("https://example.com/"), new("https://example.com/"),
                DateTimeOffset.UnixEpoch, "extra", false, "text/plain", false) },
            "mcp" => reply with { Mcp = new("mcp.search", new string('a', 64), DateTimeOffset.UnixEpoch, "extra", null) },
            "sessions" => reply with { Sessions = new([], 0, null) },
            "customizations" => reply with { Customizations = new([], 0, null) },
            "metrics" => reply with { SessionMetrics = new(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 0, 0, 0, 0, 0, []) },
            "provider" => reply with { ProviderSettings = new() },
            "maintenance" => reply with { Maintenance = new("1", default, default, "extra") },
            "metadata" => reply with { SessionMetadata = FreshMetadataReply(context).SessionMetadata },
            "screen" => reply with { Screen = capture.Screen },
            "images" => reply with { Images = capture.Images },
            "oversize" => reply with { Script = reply.Script! with { Output = new string('x', ConversationScriptTool.MaximumResultUtf8Bytes(SmallReply)) } },
            _ => throw new InvalidOperationException("Unknown script result case."),
        };
        FluentActions.Invoking(() => ConversationScriptTool.RequireMatch(reply, SmallReply)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ConversationResourceResultUse.CreateScript(context.Provenance, new(Guid.NewGuid()), reply, SmallReply))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ConversationScriptTool.RequireMatch(null!, SmallReply)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ModelScriptResultsEnterOnlyTheirOwnConversationTurnWithExactResultBinding()
    {
        var context = ResourceParserContext(3, ConversationScriptTool.Id, ReadOnlyCapabilityCatalog.Version);
        var reply = ConversationScriptTool.CreateReply(new(ScriptRunOutcome.Completed, "notes.txt"), SmallReply);
        reply = reply with { ResourceUse = ConversationResourceResultUse.CreateScript(context.Provenance, new(Guid.NewGuid()), reply, SmallReply) };
        var call = new ModelToolCall("script", ConversationScriptTool.Id, ScriptInput);
        var result = ModelToolProtocol.CreateToolResult(call, reply, context: context);
        result.ResourceUse.Should().BeSameAs(reply.ResourceUse);
        var wire = Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(result));
        wire.Should().Contain("notes.txt").And.Contain("The script ran.").And.NotContain("ResourceUse");
        ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), result], 2).Messages.Should().HaveCount(2);
        new ConversationResourceLineage(1, context.Provenance, [reply.ResourceUse!.Source]).Validate();

        Action unbound = () => ModelToolProtocol.CreateRequest(context.Provenance, null, context,
            [new ModelAssistantToolCalls([call]), new ModelToolResultMessage(result.CallId, result.CapabilityId, result.Result)], 2);
        unbound.Should().Throw<InvalidDataException>();
        Action changedBytes = () => ModelToolProtocol.CreateToolResult(call,
            reply with { Script = reply.Script! with { Output = "substituted" } }, context: context);
        changedBytes.Should().Throw<InvalidDataException>();
        Action otherTurn = () => ModelToolProtocol.CreateToolResult(call,
            reply with { ResourceUse = reply.ResourceUse with { Execution = Provenance() } }, context: context);
        otherTurn.Should().Throw<InvalidDataException>();
        Action missingUse = () => ModelToolProtocol.CreateToolResult(call, reply with { ResourceUse = null }, context: context);
        missingUse.Should().Throw<InvalidDataException>().WithMessage("Script results require*");
        Action badInput = () => ModelToolProtocol.CreateToolResult(new("script", ConversationScriptTool.Id, "{}"), reply, context: context);
        badInput.Should().Throw<InvalidDataException>();
        var legacy = ResourceParserContext(2, ReadOnlyCapabilityCatalog.Version);
        Action legacyContext = () => ModelToolProtocol.CreateToolResult(call, reply, context: legacy);
        legacyContext.Should().Throw<InvalidDataException>();
        Action noContext = () => ModelToolProtocol.CreateToolResult(call, reply with { ResourceUse = null });
        noContext.Should().Throw<InvalidDataException>();
        var unconstrained = new ModelToolContext(context.Provenance, context.SystemPolicy, context.UserRequest, context.Evidence,
            context.ToolMode, context.Wire);
        Action unconstrainedContext = () => ModelToolProtocol.CreateToolResult(call, reply with { ResourceUse = null }, context: unconstrained);
        unconstrainedContext.Should().Throw<InvalidDataException>();
        var versionCall = new ModelToolCall("version", ReadOnlyCapabilityCatalog.Version, "{}");
        Action smuggled = () => ModelToolProtocol.CreateToolResult(versionCall,
            new(CapabilityOutcome.Succeeded, "observed", Version: new("1", "test"), Script: reply.Script), context: context);
        smuggled.Should().Throw<InvalidDataException>().WithMessage("Script output cannot be returned by another tool.");
    }

    [Fact]
    public void ModelScriptCallsParseOnlyWhenTheConversationAdvertisesTheTool()
    {
        var wire = JsonSerializer.SerializeToUtf8Bytes(new
        {
            kind = "toolCalls",
            calls = new[] { new { callId = "script", capabilityId = ConversationScriptTool.Id,
                input = JsonSerializer.Deserialize<JsonElement>(ScriptInput) } },
        });
        var context = ResourceParserContext(3, ConversationScriptTool.Id);
        ModelToolProtocol.ParseAssistant(wire, context: context).Should().BeOfType<ModelAssistantToolCalls>();
        FluentActions.Invoking(() => ModelToolProtocol.ParseAssistant(wire, context: ResourceParserContext(3, ReadOnlyCapabilityCatalog.Version)))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.ParseAssistant(wire)).Should().Throw<InvalidDataException>();
        context.Tools.Should().ContainSingle(tool => string.Equals(tool.Id, ConversationScriptTool.Id, StringComparison.Ordinal))
            .Which.Effect.Should().Be(CapabilityEffect.ReviewedScriptRun);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void HostedConversationPolicyAddsTheScriptPolicyOnlyWhenTheScriptToolIsAdvertised(bool script, bool page)
    {
        var tools = ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation).Select(tool => tool.Id)
            .Append(SessionMetadataTool.Id);
        if (page) { tools = tools.Append(Kora.Core.Network.WebPageCapability.Id); }
        if (script) { tools = tools.Append(ConversationScriptTool.Id); }
        var constraints = new ModelTurnConstraints(3, [.. tools], ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
            ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes, 15000);
        var history = new HostedConversationHistoryContext(Kora.Core.Hosting.HostRequest.Create(Kora.Core.Hosting.RequestOrigin.LocalUi),
            "Tidy my notes.", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1),
            ModelToolMode.InteractiveConversation, constraints);
        history.Context.SystemPolicy.Contains(ConversationScriptTool.Policy, StringComparison.Ordinal).Should().Be(script);
        HostedConversationHistoryContext.Supports(history.Context).Should().BeTrue();
    }
}
