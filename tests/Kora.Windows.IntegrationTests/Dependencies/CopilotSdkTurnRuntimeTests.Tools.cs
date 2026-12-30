using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;
using Microsoft.Copilot;
using Microsoft.Extensions.AI;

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
        var second = await transport.CompleteAsync(scenario.Request([calls, result], first.Usage), Token);
        second.Outcome.Should().Be(fault is null ? ModelTurnOutcome.Succeeded
            : fault is "image-size" or "image-count" ? ModelTurnOutcome.Denied : ModelTurnOutcome.DeniedEgress);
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
        var fixture = new Fixture();
        using var root = fixture.Root();
        var scenario = new ToolScenario(fixture, count, framing);
        await using var transport = await scenario.Open();
        transport.Should().NotBeNull();
        fixture.Client.Sent.Should().BeFalse();
        fixture.Runtime.IsQuiescent.Should().BeFalse();
        var first = await transport!.CompleteAsync(scenario.Request([]), Token);
        first.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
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
        second.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("bounded-answer");
        scenario.ReturnedResults.Should().Be(count);
        scenario.Reviews.Should().Be(2);
        fixture.Network.Sends.Should().Be(2);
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
        internal ModelToolResultMessage[] ExpectedResults { get; set; } = [];
        internal ModelQuestionAnswerMessage? ExpectedAnswer { get; set; }
        internal bool Question { get; init; }
        internal bool ClarificationAllowed { get; init; }
        private string ToolName => Question ? ModelToolProtocol.AskUserToolName
            : capture ? "kora_context_capture_screen" : "kora_application_get_version";
        private string Input => Question ? """{"prompt":"Which?","options":["One","Two"],"minimum":1,"maximum":1}""" : "{}";

        internal ToolScenario(Fixture fixture, int count, string framing, bool capture = false)
        {
            this.fixture = fixture;
            this.count = count;
            this.framing = framing;
            this.capture = capture;
            envelope = new(fixture.Request, "policy", "request", [], DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.InteractiveConversation);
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
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://" + Host + path)
            {
                Headers = { Authorization = new("Bearer", "synthetic-credential") },
                Content = new StringContent(JsonSerializer.Serialize(payload, WireOptions), Encoding.UTF8, "application/json"),
            };
            var handler = fixture.Options!.Models.RequestHandler.Should().BeOfType<CopilotFinalRequestHandler>().Which;
            using var response = await handler.SendFinalAsync(request, fixture.Client.SessionId, null,
                request.RequestUri!.AbsoluteUri, token);
        }
    }
#pragma warning restore MCPSDK001
}
