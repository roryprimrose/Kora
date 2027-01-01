using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Diagnostics;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;
using Microsoft.Copilot;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class CopilotSdkTurnRuntimeTests
{
    [Theory]
    [InlineData("json", null)]
    [InlineData("responses", null)]
    [InlineData("json", "omitted-image")]
    [InlineData("responses", "altered-image")]
    [InlineData("json", "duplicate-image")]
    [InlineData("responses", "reordered-images")]
    [InlineData("json", "changed-result")]
    [InlineData("json", "denied-second-send")]
    [InlineData("json", "image-size")]
    [InlineData("json", "image-count")]
    public async Task ToolTransportCarriesOnlyExactHostImagesThroughTheFinalSend(string framing, string? fault)
    {
        var images = ScreenImageFixture.Images(2, payloadBytes: 60_000);
        var fixture = VisionFixture(images);
        if (fault is "image-size") { fixture.Client.Models[0].Capabilities!.Limits!.Vision!.MaxPromptImageSize = 100; }
        if (fault is "image-count") { fixture.Client.Models[0].Capabilities!.Limits!.Vision!.MaxPromptImages = 1; }
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 1, framing, capture: true) { Fault = fault };
        await using var transport = await scenario.Open();
        AssertSystemInstruction(fixture.Client.Configuration!);
        var first = await transport!.CompleteAsync(scenario.Request([]), Token);
        first.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var calls = first.Message.Should().BeOfType<ModelAssistantToolCalls>().Which;
        var result = ScreenImageFixture.Result(calls.Calls.Single(), images);
        scenario.ExpectedResults = [result];
        var next = scenario.Request([calls, result], first.Usage);
        var second = await transport.CompleteAsync(next, Token);
        second.Outcome.Should().Be(fault is null ? ModelTurnOutcome.Succeeded
            : fault is "image-size" or "image-count" ? ModelTurnOutcome.Denied : ModelTurnOutcome.DeniedEgress);
        if (fault is null)
        {
            var textBytes = scenario.LastBodyBytes - images.Sum(image => ScreenImageFixture.Base64(image).Length);
            second.Usage!.InputUtf8Bytes.Should().Be(Math.Max(textBytes, ModelToolProtocol.SerializeRequest(next).Length));
        }
        fixture.Network.Sends.Should().Be(fault is null ? 2 : 1);
        scenario.ReturnedResults.Should().Be(fault is "image-size" or "image-count" ? 0 : 1);
        scenario.Reviews.Should().Be(fault is null or "denied-second-send" ? 2 : 1);
        await transport.DisposeAsync();
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("vision", true)]
    [InlineData("no-vision", false)]
    [InlineData("missing-limits", false)]
    [InlineData("png-unsupported", false)]
    public async Task ToolTransportOffersCaptureOnlyForTheExactLiveVisionModel(string variant, bool expected)
    {
        var fixture = VisionFixture(ScreenImageFixture.Images(1));
        if (variant is "no-vision") { fixture.Client.Models[0].Capabilities!.Supports!.Vision = false; }
        if (variant is "missing-limits") { fixture.Client.Models[0].Capabilities!.Limits!.Vision = null; }
        if (variant is "png-unsupported") { fixture.Client.Models[0].Capabilities!.Limits!.Vision!.SupportedMediaTypes = ["image/jpeg"]; }
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 1, "json");
        var transport = await scenario.Open();
        var vision = transport.Should().BeAssignableTo<IModelVisionCapability>().Which;
        (await vision.SupportsVisionAsync(fixture.Provenance, fixture.Profile, Token)).Should().Be(expected);
        (await vision.SupportsVisionAsync(fixture.Provenance with { Turn = new(Guid.NewGuid()) },
            fixture.Profile, Token)).Should().BeFalse();
        (await vision.SupportsVisionAsync(fixture.Provenance, fixture.Profile with { Model = new("foreign") },
            Token)).Should().BeFalse();
        fixture.Client.Configuration!.Tools.AvailableTools!.Contains("kora_context_capture_screen", StringComparer.Ordinal)
            .Should().Be(expected);
        fixture.Client.Configuration.Tools.AvailableTools.Should().Contain("kora_screen_list_monitors");
        fixture.AccountAvailable = false;
        (await vision.SupportsVisionAsync(fixture.Provenance, fixture.Profile, Token)).Should().BeFalse();
        fixture.AccountAvailable = true;
        await transport!.DisposeAsync();
        (await vision.SupportsVisionAsync(fixture.Provenance, fixture.Profile, Token)).Should().BeFalse();
        fixture.Network.Sends.Should().Be(0);
    }

    [Theory]
    [InlineData(1, "json")]
    [InlineData(2, "json")]
    [InlineData(2, "sse")]
    [InlineData(1, "responses")]
    [InlineData(1, "responses-sse")]
    public async Task ToolTransportHoldsWholeBatchAndResumesOnlyWithCanonicalResults(int count, string framing)
    {
        var clock = new SdkWaitClock();
        var fixture = new Fixture(time: clock);
        using var root = fixture.Root();
        using var timings = new ModelDispatchMeasurements();
        var scenario = new ToolScenario(fixture, count, framing);
        fixture.Client.BeforeSend = _ => { clock.Advance(TimeSpan.FromMilliseconds(7)); return Task.CompletedTask; };
        fixture.Current = _ =>
        {
            clock.Advance(TimeSpan.FromMilliseconds(3));
            return ValueTask.FromResult(true);
        };
        await using var transport = await scenario.Open();
        transport.Should().NotBeNull();
        fixture.Client.Sent.Should().BeFalse();
        fixture.Runtime.IsQuiescent.Should().BeFalse();
        var initial = scenario.Request([]);
        var first = await transport!.CompleteAsync(initial, Token);
        first.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var canonical = ModelToolProtocol.SerializeRequest(initial);
        fixture.Client.Prompt.Should().Be(Encoding.UTF8.GetString(canonical));
        first.Usage!.InputUtf8Bytes.Should().Be(Math.Max(scenario.LastBodyBytes, canonical.Length));
        var calls = first.Message.Should().BeOfType<ModelAssistantToolCalls>().Which;
        calls.Calls.Should().HaveCount(count);
        scenario.ReturnedResults.Should().Be(0);
        fixture.Network.Sends.Should().Be(1);
        var results = calls.Calls.Select(call => ModelToolProtocol.CreateToolResult(call, new(CapabilityOutcome.Succeeded,
            "observed", Version: new("1.0", "synthetic-version")))).ToArray();
        var next = scenario.Request([calls, .. results], first.Usage);
        scenario.ExpectedResults = results;
        var second = await transport.CompleteAsync(next, Token);
        second.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        second.Usage!.InputUtf8Bytes.Should().Be(Math.Max(scenario.LastBodyBytes, ModelToolProtocol.SerializeRequest(next).Length));
        second.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("bounded-answer");
        scenario.ReturnedResults.Should().Be(count);
        scenario.Reviews.Should().Be(2);
        fixture.Network.Sends.Should().Be(2);
        timings.Read(fixture.Request).Where(item => item.Stage is "CopilotSdkSendToHandlerEntry" or "CopilotHandlerEntryToReview")
            .Should().Equal(("CopilotSdkSendToHandlerEntry", "Completed", 7d), ("CopilotHandlerEntryToReview", "Completed", 3d));
        await transport.DisposeAsync();
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("call-id")]
    [InlineData("foreign-session")]
    [InlineData("foreign-agent")]
    [InlineData("foreign-name")]
    [InlineData("unknown-call")]
    [InlineData("denied-send")]
    [InlineData("denied-second-send")]
    [InlineData("changed-result")]
    [InlineData("budget")]
    [InlineData("account-loss")]
    [InlineData("account-on-review")]
    [InlineData("unexpected-send")]
    [InlineData("duplicate-response-field")]
    [InlineData("truncated-stream")]
    public async Task ToolTransportRejectsUnboundCallbacksResultsAndPhysicalSends(string fault)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 1, "json") { Fault = fault };
        await using var transport = await scenario.Open();
        var first = await transport!.CompleteAsync(scenario.Request([]), Token);
        if (fault is "foreign-session" or "foreign-agent" or "foreign-name" or "unknown-call" or "denied-send"
            or "account-on-review" or "unexpected-send" or "duplicate-response-field" or "truncated-stream")
        {
            first.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
            fixture.Network.Sends.Should().Be(fault is "denied-send" or "account-on-review" ? 0 : 1);
        }
        else
        {
            var calls = first.Message.Should().BeOfType<ModelAssistantToolCalls>().Which;
            var results = calls.Calls.Select(call => ModelToolProtocol.CreateToolResult(call,
                new(CapabilityOutcome.Succeeded, "observed", Version: new("1.0", "synthetic-version")))).ToArray();
            scenario.ExpectedResults = results;
            ModelToolMessage[] messages = [calls, .. results];
            if (fault is "call-id")
            {
                var other = ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(
                    """{"kind":"toolCalls","calls":[{"callId":"foreign-id","capabilityId":"application.get_version","input":{}}]}"""));
                messages = [other, ModelToolProtocol.CreateToolResult(((ModelAssistantToolCalls)other).Calls[0],
                    new(CapabilityOutcome.Succeeded, "observed", Version: new("1.0", "synthetic-version")))];
            }
            if (fault is "account-loss") { fixture.AccountAvailable = false; }
            var request = scenario.Request(messages, first.Usage);
            if (fault is "budget")
            {
                request = ModelToolProtocol.CreateRequest(fixture.Provenance, fixture.Profile, request.Context,
                    request.Messages, 2, new(ModelToolProtocol.SerializeRequest(request).Length, request.Budget.OutputUtf8Bytes));
            }
            var second = await transport.CompleteAsync(request, Token);
            second.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
            fixture.Network.Sends.Should().Be(1);
        }
        scenario.ReturnedResults.Should().Be(fault is "denied-second-send" or "changed-result" or "budget" ? 1 : 0);
        await transport.DisposeAsync();
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("data: [DONE]\n\n")]
    public async Task ResponsesStreamChargesCompleteNativeOutputNotRepeatedEventFraming(string trailer)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 0, "responses-sse");
        const string reasoning = """{"type":"reasoning","id":"rs_1","summary":[{"type":"summary_text","text":"private summary"}]}""";
        var output = $"[{reasoning},{ResponseAnswer}]";
        var metadata = new string('x', ModelToolProtocol.MaximumOutputUtf8Bytes);
        var body = "data: {\"type\":\"response.created\",\"response\":{\"metadata\":\"" + metadata + "\"}}\n\n"
            + CompletedResponse(output) + trailer;
        fixture.Network.Respond = (_, _) => Task.FromResult(StreamResponse(body));

        await using var transport = await scenario.Open();
        var reply = await transport!.CompleteAsync(scenario.Request([]), Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        reply.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("bounded-answer");
        reply.Usage!.OutputUtf8Bytes.Should().Be(Encoding.UTF8.GetByteCount(output));
        scenario.Reviews.Should().Be(1);
        fixture.Network.Sends.Should().Be(1);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("double-marker")]
    [InlineData("extra-completion")]
    [InlineData("late-data")]
    public async Task ResponsesTerminatorCannotReplaceCompletionOrConcealLaterData(string fault)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 0, "responses-sse");
        const string end = "data: [DONE]\n\n";
        var complete = CompletedResponse($"[{ResponseAnswer}]");
        var body = fault switch
        {
            "missing" => end,
            "double-marker" => complete + end + end,
            "extra-completion" => complete + complete,
            "late-data" => complete + end + "data: {\"type\":\"error\"}\n\n",
            _ => throw new ArgumentOutOfRangeException(nameof(fault)),
        };
        fixture.Network.Respond = (_, _) => Task.FromResult(StreamResponse(body));
        await using var transport = await scenario.Open();
        var reply = await transport!.CompleteAsync(scenario.Request([]), Token);
        reply.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        reply.Message.Should().BeNull();
        fixture.Network.Sends.Should().Be(1);
    }

    [Fact]
    public async Task TitleFallbackCannotReplaceTheContextBoundAtOpen()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 0, "json", requestTitle: true);
        await using var transport = await scenario.Open();
        var initial = scenario.Request([]);
        var limit = ModelToolProtocol.SerializeRequest(initial).Length - 1;
        var fallback = ModelToolProtocol.CreateRequest(fixture.Provenance, fixture.Profile, initial.Context,
            [], 1, new(limit, initial.Budget.OutputUtf8Bytes));
        fallback.Context.SystemPolicy.Should().Be("policy");

        var reply = await transport!.CompleteAsync(fallback, Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Denied);
        fixture.Client.Sent.Should().BeFalse();
        scenario.Reviews.Should().Be(0);
        fixture.Network.Sends.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SdkMustConfirmTheWholeAnswerBeforeSeparatingTheSessionTitle(bool exact)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 0, "responses-sse", requestTitle: true);
        const string answer = "Canberra observes AEST in winter and AEDT during daylight saving.";
        var observed = answer + "\n<KoraSessionTitle v=1 id=" + fixture.Request.RequestId.Value.ToString("N")
            + ">\n\"Canberra time zones\"\n</KoraSessionTitle>";
        var output = JsonSerializer.Serialize(new[] { new { type = "message", role = "assistant", status = "completed",
            content = new[] { new { type = "output_text", text = observed } } } });
        fixture.Network.Respond = (_, _) => Task.FromResult(StreamResponse(CompletedResponse(output)));
        var send = fixture.Client.Send;
        fixture.Client.Send = async token => { await send(token); return exact ? observed : answer; };
        await using var transport = await scenario.Open();

        var reply = await transport!.CompleteAsync(scenario.Request([]), Token);

        if (exact)
        {
            reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            var final = reply.Message.Should().BeOfType<ModelFinalResponse>().Which;
            final.Answer.Should().Be(answer);
            final.ProposedSessionTitle!.Value.Should().Be("Canberra time zones");
        }
        else
        {
            reply.Outcome.Should().Be(ModelTurnOutcome.Denied);
            reply.Message.Should().BeNull();
        }
        fixture.Network.Sends.Should().Be(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ResponsesStreamIncludesReasoningInTheExactRemainingNativeOutputLimit(int extra)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 0, "responses-sse");
        var request = scenario.Request([]);
        const string prefix = "[{\"type\":\"reasoning\",\"id\":\"rs_1\",\"summary\":[],\"encrypted_content\":\"";
        var suffix = "\"}," + ResponseAnswer + "]";
        var padding = request.Budget.OutputUtf8Bytes - Encoding.UTF8.GetByteCount(prefix + suffix) + extra;
        var output = prefix + new string('x', padding) + suffix;
        fixture.Network.Respond = (_, _) => Task.FromResult(StreamResponse(CompletedResponse(output)));
        await using var transport = await scenario.Open();
        var reply = await transport!.CompleteAsync(request, Token);
        if (extra == 0)
        {
            reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            reply.Usage!.OutputUtf8Bytes.Should().Be(request.Budget.OutputUtf8Bytes);
        }
        else
        {
            reply.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
            reply.Message.Should().BeNull();
        }
        fixture.Network.Sends.Should().Be(1);
    }

    [Theory]
    [InlineData("""{"type":"reasoning","id":"rs_1","summary":[],"status":"incomplete"}""")]
    [InlineData("""{"type":"reasoning","id":"rs_1","summary":[],"tool_calls":[]}""")]
    [InlineData("""{"type":"reasoning","id":"rs_1","summary":[{"type":"output_text","text":"not an answer"}]}""")]
    [InlineData("""{"type":"reasoning","id":"rs_1","summary":[],"summary":[]}""")]
    [InlineData("""{"type":"unknown","id":"rs_1"}""")]
    public async Task InvalidResponsesItemCannotSupplyAnAnswerOrTool(string item)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 0, "responses-sse");
        fixture.Network.Respond = (_, _) => Task.FromResult(StreamResponse(CompletedResponse($"[{item},{ResponseAnswer}]")));
        await using var transport = await scenario.Open();
        var reply = await transport!.CompleteAsync(scenario.Request([]), Token);
        reply.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        reply.Message.Should().BeNull();
        fixture.Network.Sends.Should().Be(1);
        scenario.ReturnedResults.Should().Be(0);
    }

    private const string ResponseAnswer =
        """{"type":"message","role":"assistant","status":"completed","content":[{"type":"output_text","text":"bounded-answer"}]}""";

    private static string CompletedResponse(string output) =>
        "event: response.completed\ndata: {\"type\":\"response.completed\",\"response\":{\"status\":\"completed\",\"output\":" + output + "}}\n\n";

    private static HttpResponseMessage StreamResponse(string body) =>
        new(System.Net.HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "text/event-stream") };

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task CompleteResponsesStreamHasAnIndependentInclusiveWireLimit(int extra)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 0, "responses-sse");
        var terminal = CompletedResponse($"[{ResponseAnswer}]");
        var padding = 262_144 + extra - Encoding.UTF8.GetByteCount(terminal) - 3;
        fixture.Network.Respond = (_, _) => Task.FromResult(StreamResponse(":" + new string('x', padding) + "\n\n" + terminal));
        var send = fixture.Client.Send;
        fixture.Client.Send = async token =>
        {
            try { return await send(token); }
            catch (HttpRequestException exception) { throw new InvalidOperationException("SDK response failed.", exception); }
        };
        await using var transport = await scenario.Open();
        var reply = await transport!.CompleteAsync(scenario.Request([]), Token);
        reply.Outcome.Should().Be(extra == 0 ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Unknown);
        Handler(fixture).FirstResponseStage.Should().Be(extra == 0
            ? CopilotFinalRequestHandler.ResponseStage.Accepted : CopilotFinalRequestHandler.ResponseStage.Buffering);
        fixture.Network.Sends.Should().Be(1);
    }

    [Fact]
    public async Task FailedFirstPostCannotBeReplayedByTheSdkOrLoseItsHttpStatus()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        using var timings = new ModelDispatchMeasurements();
        var scenario = new ToolScenario(fixture, 0, "responses-sse");
        fixture.Network.Respond = (_, _) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests));
        var send = fixture.Client.Send;
        fixture.Client.Send = async token =>
        {
            await send(token);
            try { return await send(token); }
            catch (CopilotEgressDeniedException exception) { throw new InvalidOperationException("SDK send failed.", exception); }
        };
        await using var transport = await scenario.Open();
        var reply = await transport!.CompleteAsync(scenario.Request([]), Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Unknown);
        reply.Message.Should().BeNull();
        scenario.Reviews.Should().Be(1);
        fixture.Network.Sends.Should().Be(1);
        var handler = Handler(fixture);
        handler.FirstRefusal.Should().Be(CopilotFinalRequestHandler.Refusal.Review);
        handler.FirstStatusCode.Should().Be(429);
        handler.FirstResponseStage.Should().Be(CopilotFinalRequestHandler.ResponseStage.HttpError);
        timings.Read(fixture.Request).Select(item => item.Stage).Should()
            .Equal("CopilotSdkStartupInclusive", "CopilotSdkSendToHandlerEntry", "CopilotHandlerEntryToReview");
    }

    [Fact]
    public async Task FailedPostReportsOnlyTheClosedStageAndStatusThroughTheEvidencePolicy()
    {
        var sink = new ExchangeEvidence();
        using var provider = new EvidenceLoggerProvider([sink], sink);
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var logger = factory.CreateLogger<CopilotSdkTurnRuntime>();
        var fixture = new Fixture(logger: logger);
        using var root = fixture.Root();
        using var scope = logger.BeginScope(new Dictionary<string, object?>(StringComparer.Ordinal)
            { ["ResponseText"] = "private-reply", ["AccessToken"] = "private-account" });
        var scenario = new ToolScenario(fixture, 0, "responses-sse");
        fixture.Network.Respond = (_, _) => Task.FromResult(StreamResponse("data: {\"type\":\"error\"}\n\n"));
        await using (var transport = await scenario.Open())
        {
            var reply = await transport!.CompleteAsync(scenario.Request([]), Token);
            reply.Message.Should().BeNull();
        }
        var entry = sink.Entries.Single(item => item.EventId == 10);
        entry.Host.Should().BeSameAs(fixture.Request);
        entry.Properties.Keys.Should().BeEquivalentTo("Stage", "StatusCode");
        entry.Properties["Stage"].CanonicalValue.Should().Be("Validating");
        entry.Properties["StatusCode"].CanonicalValue.Should().Be("200");
        entry.Scopes.Single()["ResponseText"].CanonicalValue.Should().Be("[redacted]");
        entry.Scopes.Single()["AccessToken"].CanonicalValue.Should().Be("[redacted]");
    }

    [Theory]
    [InlineData("error", "StreamFailure")]
    [InlineData("truncated", "MissingCompletion")]
    [InlineData("unsupported", "Projection")]
    [InlineData("over-budget", "NativeOutputLimit")]
    [InlineData("exact-budget", null)]
    public async Task ValidationEvidencePrecedesAndSurvivesBlockedSdkResubmission(string scenarioName, string? reason)
    {
        var sink = new ExchangeEvidence();
        using var provider = new EvidenceLoggerProvider([sink], sink);
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var fixture = new Fixture(logger: factory.CreateLogger<CopilotSdkTurnRuntime>());
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 0, "responses-sse");
        var request = scenario.Request([]);
        var output = $"[{ResponseAnswer}]";
        var padding = request.Budget.OutputUtf8Bytes - Encoding.UTF8.GetByteCount(output);
        var body = scenarioName switch
        {
            "error" => "data: {\"type\":\"error\",\"message\":\"private-error\"}\n\n",
            "truncated" => "data: [DONE]\n\n",
            "unsupported" => CompletedResponse("[{\"type\":\"private-item\"}]"),
            "over-budget" => CompletedResponse(output.Insert(1, new string(' ', padding + 1))),
            "exact-budget" => CompletedResponse(output.Insert(1, new string(' ', padding))),
            _ => throw new ArgumentOutOfRangeException(nameof(scenarioName)),
        };
        fixture.Network.Respond = (_, _) => Task.FromResult(StreamResponse(body));
        var send = fixture.Client.Send;
        fixture.Client.Send = async token =>
        {
            using var other = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
                HostActivityLayer.Windows, HostOperation.Runtime);
            if (reason is null) { return await send(token); }
            await Assert.ThrowsAsync<InvalidDataException>(() => send(token));
            sink.Entries.Single(item => item.EventId == 11).Properties["Reason"].CanonicalValue.Should().Be(reason);
            await Assert.ThrowsAsync<CopilotEgressDeniedException>(() => send(token));
            sink.Entries.Should().ContainSingle(item => item.EventId == 12);
            throw new InvalidOperationException("private-sdk-failure", new RemoteRpcException("private-rpc", -32603, null, null));
        };

        await using (var transport = await scenario.Open())
        {
            var reply = await transport!.CompleteAsync(request, Token);
            if (reason is null)
            {
                reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                reply.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("bounded-answer");
                reply.Usage!.OutputUtf8Bytes.Should().Be(request.Budget.OutputUtf8Bytes);
            }
            else
            {
                reply.Outcome.Should().Be(ModelTurnOutcome.Unknown);
                reply.Message.Should().BeNull();
            }
        }
        fixture.Network.Sends.Should().Be(1);
        scenario.Reviews.Should().Be(1);
        scenario.ReturnedResults.Should().Be(0);
        fixture.Runtime.IsQuiescent.Should().BeTrue();
        if (reason is null)
        {
            sink.Entries.Should().NotContain(item => item.EventId == 11 || item.EventId == 12);
            return;
        }
        var validation = sink.Entries.Single(item => item.EventId == 11);
        var duplicate = sink.Entries.Single(item => item.EventId == 12);
        validation.Properties.Keys.Should().Equal("Reason");
        validation.Properties["Reason"].CanonicalValue.Should().Be(reason);
        duplicate.Properties.Should().BeEmpty();
        foreach (var entry in new[] { validation, duplicate })
        {
            entry.Host.Should().BeSameAs(fixture.Request);
            entry.Trace.Should().NotBeNull();
            entry.ExceptionType.Should().BeNull();
            entry.ExceptionReport.Should().BeNull();
            entry.MessageTemplate.Should().NotContain("private-");
        }
        var first = sink.Entries.Single(item => item.EventId == 10);
        first.Properties["StatusCode"].CanonicalValue.Should().Be("200");
        first.Properties["Stage"].CanonicalValue.Should().Be("Validating");
        var blocked = sink.Entries.Single(item => item.EventId == 9);
        blocked.Properties["Refusal"].CanonicalValue.Should().Be("Review");
        blocked.Properties["ModelCalls"].CanonicalValue.Should().Be("1");
        sink.Entries.Single(item => item.EventId == 7).Properties["ErrorCode"].CanonicalValue.Should().Be("-32603");
    }

    private sealed class ExchangeEvidence : IEvidenceSink, IEvidenceGapReporter
    {
        public string Name => "copilot-exchange";
        internal List<DiagnosticEnvelope> Entries { get; } = [];
        public void WriteDiagnostic(DiagnosticEnvelope envelope) => Entries.Add(envelope);
        public void WriteActivity(CompletedActivityEnvelope envelope) { }
        public void WriteAudit(AuditEnvelope envelope) => throw new InvalidOperationException("Unexpected audit.");
        public void Report(EvidenceGap gap) => throw new InvalidOperationException("Unexpected diagnostic gap.");
    }

    [Fact]
    public async Task ToolTransportDisposalJoinsHeldCallbacksAndStopBeforeQuiescence()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 2, "json");
        var releaseStop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Client.Stop = () => releaseStop.Task;
        var transport = await scenario.Open();
        (await transport!.CompleteAsync(scenario.Request([]), Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var closing = transport.DisposeAsync().AsTask();
        await fixture.Client.Stopping.Task.WaitAsync(Token);
        closing.IsCompleted.Should().BeFalse();
        fixture.Runtime.IsQuiescent.Should().BeFalse();
        releaseStop.SetResult();
        await closing;
        fixture.Runtime.IsQuiescent.Should().BeTrue();
        scenario.ReturnedResults.Should().Be(0);
        fixture.Client.Stops.Should().Be(1);
        fixture.Client.Disposals.Should().Be(1);
    }

    [Fact]
    public async Task ToolTransportCancellationCannotReleaseAnIgnoringSdkSend()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var scenario = new ToolScenario(fixture, 1, "json");
        var sendCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSend = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var originalSend = fixture.Client.Send;
        fixture.Client.Send = async token =>
        {
            try { return await originalSend(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                sendCancelled.SetResult();
                await releaseSend.Task;
                return "late-ignored-answer";
            }
        };
        var transport = await scenario.Open(cancellation.Token);
        (await transport!.CompleteAsync(scenario.Request([]), Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        await cancellation.CancelAsync();
        await sendCancelled.Task.WaitAsync(Token);
        var closing = transport.DisposeAsync().AsTask();
        closing.IsCompleted.Should().BeFalse();
        fixture.Runtime.IsQuiescent.Should().BeFalse();
        releaseSend.SetResult();
        await closing;
        fixture.Runtime.IsQuiescent.Should().BeTrue();
        scenario.ReturnedResults.Should().Be(0);
    }

    [Fact]
    public async Task ToolRpcFaultAfterSubmissionNeverReturnsAnAnswerOrAllowsAnotherExchange()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 1, "json") { Fault = "rpc-after-send" };
        var transport = await scenario.Open();
        var reply = await transport!.CompleteAsync(scenario.Request([]), Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Unknown);
        reply.Message.Should().BeNull();
        fixture.Client.Sent.Should().BeTrue();
        fixture.Network.Sends.Should().Be(1);
        scenario.Reviews.Should().Be(1);
        (await transport.CompleteAsync(scenario.Request([]), Token)).Outcome.Should().Be(ModelTurnOutcome.Denied);
        await transport.DisposeAsync();
        fixture.Client.Stops.Should().Be(1);
        fixture.Client.Disposals.Should().Be(1);
        fixture.Runtime.IsQuiescent.Should().BeTrue();
        scenario.ReturnedResults.Should().Be(0);
    }

    [Fact]
    public async Task ToolTransportRetainsFailedStopAndRuntimeDisposalRetriesTheSameOwnedClient()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 1, "json");
        var transport = await scenario.Open();
        (await transport!.CompleteAsync(scenario.Request([]), Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        fixture.Client.Stop = () => throw new IOException("synthetic-stop-failure");
        await Assert.ThrowsAsync<IOException>(() => transport.DisposeAsync().AsTask());
        fixture.Runtime.IsQuiescent.Should().BeFalse();
        fixture.Client.Stop = () => Task.CompletedTask;
        await fixture.Runtime.DisposeAsync();
        fixture.Runtime.IsQuiescent.Should().BeTrue();
        fixture.Client.Stops.Should().Be(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ToolTransportClarificationRequiresAnExactIsolatedAdmittedQuestion(bool allowed)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 1, "json") { Question = true, ClarificationAllowed = allowed };
        await using var transport = await scenario.Open();
        var first = await transport!.CompleteAsync(scenario.Request([]), Token);
        if (!allowed)
        {
            first.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
            scenario.ReturnedResults.Should().Be(0);
            return;
        }
        var question = first.Message.Should().BeOfType<ModelClarificationQuestion>().Which;
        var answer = new ModelQuestionAnswerMessage(question, new(["option-1"]), RequestOrigin.LocalUi);
        scenario.ExpectedAnswer = answer;
        var reply = await transport.CompleteAsync(scenario.Request([question, answer], first.Usage), Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        scenario.ReturnedResults.Should().Be(1);
        scenario.Reviews.Should().Be(2);
    }

    [Fact]
    public async Task ToolTransportDoesNotReturnCapturedFinalContentBeforeTheSdkSendTerminates()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, 1, "json");
        var captured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var originalSend = fixture.Client.Send;
        fixture.Client.Send = async token =>
        {
            var answer = await originalSend(token);
            captured.SetResult();
            await release.Task.WaitAsync(token);
            return answer;
        };
        await using var transport = await scenario.Open();
        var first = await transport!.CompleteAsync(scenario.Request([]), Token);
        var calls = first.Message.Should().BeOfType<ModelAssistantToolCalls>().Which;
        var result = ModelToolProtocol.CreateToolResult(calls.Calls[0], new(CapabilityOutcome.Succeeded,
            "observed", Version: new("1.0", "synthetic-version")));
        scenario.ExpectedResults = [result];
        var completing = transport.CompleteAsync(scenario.Request([calls, result], first.Usage), Token);
        await captured.Task.WaitAsync(Token);
        completing.IsCompleted.Should().BeFalse();
        release.SetResult();
        (await completing).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
    }

#pragma warning disable MCPSDK001 // Deterministic invocation of the pinned SDK callbacks and final-request boundary.
    internal static void UseResponsesSession(Fixture fixture, bool failAfterSend)
    {
        _ = new ToolScenario(fixture, 0, "responses-sse") { Host = "api.enterprise.githubcopilot.com" };
        var send = fixture.Client.Send;
        fixture.Client.Send = async token =>
        {
            // A model advertising ws:/responses defaults to a transport Kora cannot admit.
            if (fixture.Client.Configuration!.GitHub.Capi?.EnableWebSocketResponses != false)
            { throw SessionError(); }
            var answer = await send(token);
            if (failAfterSend) { throw SessionError(); }
            return answer;
        };

        static InvalidOperationException SessionError() => new("private SDK text",
            new RemoteRpcException("private SDK text", -32603, JsonSerializer.SerializeToElement(new { completionEventId = "test" }), null));
    }

    private sealed class ToolScenario
    {
        private static readonly JsonSerializerOptions WireOptions = new()
        { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        private readonly Fixture fixture;
        private readonly int count;
        private readonly string framing;
        private readonly ModelContextEnvelope envelope;
        private readonly ModelToolContext context;
        private readonly bool capture;
        internal string Host { get; init; } = "api.githubcopilot.com";
        internal string? Fault { get; init; }
        private int returnedResults;
        internal int ReturnedResults => Volatile.Read(ref returnedResults);
        internal int Reviews { get; private set; }
        internal int LastBodyBytes { get; private set; }
        internal ModelToolResultMessage[] ExpectedResults { get; set; } = [];
        internal ModelQuestionAnswerMessage? ExpectedAnswer { get; set; }
        internal bool Question { get; init; }
        internal bool ClarificationAllowed { get; init; }
        private string ToolName => Question ? ModelToolProtocol.AskUserToolName
            : capture ? "kora_context_capture_screen" : "kora_application_get_version";
        private string Input => Question ? """{"prompt":"Which?","options":["One","Two"],"minimum":1,"maximum":1}""" : "{}";

        internal ToolScenario(Fixture fixture, int count, string framing, bool capture = false, bool requestTitle = false)
        {
            this.fixture = fixture;
            this.count = count;
            this.framing = framing;
            this.capture = capture;
            envelope = new(fixture.Request, "policy", "request", [], DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.InteractiveConversation);
            if (requestTitle) { envelope = ConversationTitleProposal.Request(envelope); }
            context = ModelToolProtocol.ReadContext(envelope.Serialize(), fixture.Provenance);
            fixture.Client.BeforeSend = _ => Task.CompletedTask;
            fixture.Client.Send = Send;
        }

        internal Task<IModelToolTransport?> Open(CancellationToken? token = null) => fixture.Runtime.OpenToolTurnAsync(fixture.Provenance,
            fixture.Profile, envelope, (_, _) =>
            {
                Reviews++;
                if (Fault is "account-on-review") { fixture.AccountAvailable = false; }
                return ValueTask.FromResult(Fault is not "denied-send" && (Fault is not "denied-second-send" || Reviews != 2));
            }, fixture.Current, token ?? Token);

        internal ModelToolRequest Request(ModelToolMessage[] messages, ModelToolUsage? prior = null) =>
            ModelToolProtocol.CreateRequest(fixture.Provenance, fixture.Profile, context, messages,
                messages.Length == 0 ? 1 : 2,
                prior is null ? null : new(ModelToolProtocol.CopilotConversationInputUtf8Bytes - prior.InputUtf8Bytes,
                    ModelToolProtocol.MaximumOutputUtf8Bytes - prior.OutputUtf8Bytes), ClarificationAllowed);

        private async Task<string?> Send(CancellationToken token)
        {
            var calls = Enumerable.Range(1, count).Select(index => new
            {
                id = "call-" + index, type = "function",
                function = new { name = ToolName, arguments = JsonSerializer.Serialize(new { input = Input }) },
            }).ToArray();
            if (count == 0)
            {
                await Final(calls, true, token);
                return "bounded-answer";
            }
            await Final(calls, false, token);
            if (Fault is "rpc-after-send") { throw new RemoteRpcException("private error", -32603, null, null); }
            if (Fault is "unexpected-send") { await Final(calls, false, token); }
            var function = fixture.Client.Configuration!.Tools.Definitions!.Single(item =>
                string.Equals(item.Name, ToolName, StringComparison.Ordinal))
                .Should().BeAssignableTo<AIFunction>().Which;
            await Task.WhenAll(calls.Select(async call =>
            {
                var arguments = new AIFunctionArguments(StringComparer.Ordinal)
                {
                    ["input"] = Input,
                    Context = new Dictionary<object, object?>
                    {
                        [typeof(ToolInvocation)] = new ToolInvocation
                        {
                            SessionId = Fault is "foreign-session" ? "foreign" : fixture.Client.SessionId,
                            AgentId = Fault is "foreign-agent" ? "agent" : null,
                            ToolName = Fault is "foreign-name" ? "native" : function.Name,
                            ToolCallId = Fault is "unknown-call" ? "unknown" : call.id,
                        },
                    },
                };
                var result = await function.InvokeAsync(arguments, token);
                var canonical = ExpectedAnswer is { } answer
                    ? Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(answer))
                    : Encoding.UTF8.GetString(ExpectedResults.Single(expected =>
                        string.Equals(expected.CallId, call.id, StringComparison.Ordinal)).Result.AsSpan());
                var images = ExpectedResults.SingleOrDefault(expected =>
                    string.Equals(expected.CallId, call.id, StringComparison.Ordinal))?.Images ?? [];
                if (images.IsEmpty) { result.Should().BeOfType<JsonElement>().Which.GetString().Should().Be(canonical); }
                else
                {
                    var structured = result.Should().BeOfType<ToolResultAIContent>().Which.Result;
                    structured.TextResultForLlm.Should().Be(canonical);
                    var binaries = structured.BinaryResultsForLlm ?? throw new InvalidOperationException("Missing canonical images.");
                    binaries.Select(binary => binary.Data).Should().Equal(images.Select(ScreenImageFixture.Base64));
                    binaries.Select(binary => binary.Description).Should().Equal(images.Select(image => image.Label));
                    binaries.Should().OnlyContain(binary => binary.Type == ToolBinaryResultType.Image
                        && binary.MimeType == ScreenImageBounds.MediaType);
                }
                Interlocked.Increment(ref returnedResults);
            }));
            await Final(calls, true, token);
            return "bounded-answer";
        }

        private async Task Final<T>(T[] calls, bool answer, CancellationToken token)
        {
            var responses = framing.StartsWith("responses", StringComparison.Ordinal);
            var path = responses ? "/responses" : "/chat/completions";
            var body = responses
                ? answer ? JsonSerializer.Serialize(new { status = "completed", output = new[] { new { type = "message",
                    role = "assistant", status = "completed", content = new[] { new { type = "output_text", text = "bounded-answer" } } } } })
                    : JsonSerializer.Serialize(new { status = "completed", output = Enumerable.Range(1, count).Select(index =>
                        new { type = "function_call", call_id = "call-" + index, name = ToolName,
                            arguments = """{"input":"{}"}""" }) })
                : JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = answer ? "stop" : "tool_calls",
                    message = new { role = "assistant", content = answer ? "bounded-answer" : null,
                        tool_calls = answer ? null : calls } } } });
            fixture.Network.Body = body;
            if (string.Equals(framing, "responses-sse", StringComparison.Ordinal))
            {
                fixture.Network.Body = "event: response.completed\ndata: {\"type\":\"response.completed\",\"response\":" + body + "}\n\n";
                fixture.Network.MediaType = "text/event-stream";
            }
            if (Fault is "duplicate-response-field")
            { fixture.Network.Body = body.Replace("\"finish_reason\":", "\"finish_reason\":\"stop\",\"finish_reason\":", StringComparison.Ordinal); }
            if (string.Equals(framing, "sse", StringComparison.Ordinal) || Fault is "truncated-stream")
            {
                var delta = answer ? JsonSerializer.Serialize(new { content = "bounded-answer" })
                    : JsonSerializer.Serialize(new { tool_calls = Enumerable.Range(1, count).Select(index =>
                        new { index = index - 1, id = "call-" + index, type = "function",
                            function = new { name = "kora_application_get_version", arguments = """{"input":"{}"}""" } }) });
                fixture.Network.Body = "data: {\"choices\":[{\"index\":0,\"delta\":" + delta
                    + ",\"finish_reason\":\"" + (answer ? "stop" : "tool_calls") + "\"}]}\n\ndata: [DONE]\n\n";
                fixture.Network.MediaType = "text/event-stream";
                if (Fault is "truncated-stream")
                { fixture.Network.Body = fixture.Network.Body.Replace("data: [DONE]\n\n", string.Empty, StringComparison.Ordinal); }
            }
            var results = ExpectedResults.Select(result => new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [responses ? "type" : "role"] = responses ? "function_call_output" : "tool",
                [responses ? "call_id" : "tool_call_id"] = result.CallId,
                [responses ? "output" : "content"] = Fault is "changed-result" ? "foreign-result"
                    : Encoding.UTF8.GetString(result.Result.AsSpan()),
            }).ToList();
            if (ExpectedAnswer is { } expectedAnswer)
            {
                results.Add(new(StringComparer.Ordinal)
                {
                    [responses ? "type" : "role"] = responses ? "function_call_output" : "tool",
                    [responses ? "call_id" : "tool_call_id"] = expectedAnswer.Question.CallId!,
                    [responses ? "output" : "content"] = Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(expectedAnswer)),
                });
            }
            var messages = results.Cast<object>().ToList();
            var images = ExpectedResults.SelectMany(result => result.Images).ToArray();
            if (Fault is "reordered-images") { Array.Reverse(images); }
            if (Fault is "duplicate-image" && images.Length != 0) { images = [.. images, images[0]]; }
            if (Fault is "omitted-image") { images = []; }
            if (Fault is "altered-image" && images.Length != 0) { images[0] = ScreenImageFixture.Image(10); }
            if (images.Length != 0)
            {
                messages.Add(new { role = "user", content = images.Select(image => responses
                    ? (object)new { type = "input_image", image_url = "data:image/png;base64," + ScreenImageFixture.Base64(image) }
                    : new { type = "image_url", image_url = new { url = "data:image/png;base64," + ScreenImageFixture.Base64(image) } }) });
            }
            var payload = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["model"] = fixture.Profile.Model.Value,
                ["original"] = fixture.Client.Prompt!,
                [responses ? "input" : "messages"] = messages,
                ["padding"] = Fault is "budget" && answer ? new string('x', 8192) : string.Empty,
            };
            var json = JsonSerializer.Serialize(payload, WireOptions);
            LastBodyBytes = Encoding.UTF8.GetByteCount(json);
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://" + Host + path)
            {
                Headers = { Authorization = new("Bearer", "synthetic-credential") },
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            var handler = fixture.Options!.Models.RequestHandler.Should().BeOfType<CopilotFinalRequestHandler>().Which;
            using var response = await handler.SendFinalAsync(request, fixture.Client.SessionId, null,
                request.RequestUri!.AbsoluteUri, token);
        }
    }
#pragma warning restore MCPSDK001
}
