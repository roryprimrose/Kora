using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using Kora.Core.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class WindowsOllamaToolTransportTests
{
    [Fact]
    public async Task Unknown_native_context_profile_never_reaches_metadata_or_chat()
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Profile = f.Profile with { Context = new("unknown") };
        var reply = await f.Transport.CompleteAsync(f.Request(toolMode: ModelToolMode.InteractiveConversation), Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Denied);
        reply.Message.Should().BeNull();
        f.Paths.Should().BeEmpty();
    }

    [Theory]
    [InlineData("caller")]
    [InlineData("revoked")]
    [InlineData("dispose")]
    public async Task Default_thinking_joins_ignoring_physical_work_without_publishing_a_late_answer(string boundary)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        using var caller = new CancellationTokenSource();
        f.Profile = f.Profile with { Reasoning = new("default") };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Chat = async (message, _) =>
        {
            entered.TrySetResult();
            await release.Task;
            return Json(message, Final.Replace("\"Genuine answer\"", "\"Genuine answer\",\"thinking\":\"private reasoning\"", StringComparison.Ordinal));
        };
        var request = f.Request(toolMode: ModelToolMode.InteractiveConversation);
        var pending = f.Transport.CompleteAsync(request, caller.Token);
        await entered.Task.WaitAsync(Token);
        Task? disposal = null;
        try
        {
            if (boundary is "caller") { await caller.CancelAsync(); }
            else if (boundary is "revoked") { await f.Revoked.CancelAsync(); }
            else { disposal = f.Transport.DisposeAsync().AsTask(); }
            pending.IsCompleted.Should().BeFalse();
            if (disposal is not null) { disposal.IsCompleted.Should().BeFalse(); }
        }
        finally { release.TrySetResult(); }
        var reply = await pending;
        if (disposal is not null) { await disposal; }
        reply.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        reply.Message.Should().BeNull();
        f.Bodies.Should().ContainSingle();
        (await f.Transport.CompleteAsync(request, Token)).Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        f.Bodies.Should().ContainSingle();
    }

    [Theory]
    [InlineData("")]
    [InlineData("private reasoning \u00e9 \U0001F642")]
    public async Task Model_default_omits_think_and_projects_only_the_genuine_final_answer(string thinking)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Profile = f.Profile with { Reasoning = new("default") };
        var wire = JsonSerializer.Serialize(new
        {
            model = Model, message = new { role = "assistant", content = "Genuine answer", thinking },
            done = true, done_reason = "stop", eval_count = 17,
        });
        f.Chat = (message, _) => Task.FromResult(Json(message, wire));
        var reply = await f.Transport.CompleteAsync(f.Request(toolMode: ModelToolMode.InteractiveConversation), Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        reply.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("Genuine answer");
        reply.Usage!.OutputUtf8Bytes.Should().Be(System.Text.Encoding.UTF8.GetByteCount(wire));
        reply.TokenUsage!.OutputTokens.Should().Be(17);
        using var sent = JsonDocument.Parse(f.Bodies.Single());
        sent.RootElement.TryGetProperty("think", out _).Should().BeFalse();
        sent.RootElement.GetProperty("truncate").GetBoolean().Should().BeFalse();
        sent.RootElement.GetProperty("shift").GetBoolean().Should().BeFalse();
        (await f.Transport.CompleteAsync(f.Request(toolMode: ModelToolMode.InteractiveConversation), Token)).Outcome.Should().Be(ModelTurnOutcome.Denied);
    }

    [Theory]
    [InlineData("default", ModelToolMode.None)]
    [InlineData("default", ModelToolMode.ReadOnly)]
    [InlineData("on", ModelToolMode.InteractiveConversation)]
    [InlineData("high", ModelToolMode.InteractiveConversation)]
    public async Task Unimplemented_thinking_operation_never_reaches_metadata_or_chat(string thinking, ModelToolMode mode)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Profile = f.Profile with { Reasoning = new(thinking) };
        var reply = await f.Transport.CompleteAsync(f.Request(toolMode: mode), Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Denied);
        reply.Message.Should().BeNull();
        f.Paths.Should().BeEmpty();
    }

    [Theory]
    [InlineData("thinking-type")]
    [InlineData("duplicate")]
    [InlineData("reasoning-only")]
    [InlineData("length")]
    public async Task Default_thinking_cannot_turn_invalid_or_reasoning_only_output_into_success(string fault)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Profile = f.Profile with { Reasoning = new("default") };
        var wire = fault switch
        {
            "thinking-type" => Final.Replace("\"Genuine answer\"", "\"Genuine answer\",\"thinking\":42", StringComparison.Ordinal),
            "duplicate" => Final.Replace("\"Genuine answer\"", "\"Genuine answer\",\"thinking\":\"one\",\"thinking\":\"two\"", StringComparison.Ordinal),
            "reasoning-only" => Final.Replace("\"Genuine answer\"", "\"\",\"thinking\":\"private reasoning\"", StringComparison.Ordinal),
            _ => Final.Replace("\"stop\"", "\"length\"", StringComparison.Ordinal),
        };
        f.Chat = (message, _) => Task.FromResult(Json(message, wire));
        var reply = await f.Transport.CompleteAsync(f.Request(toolMode: ModelToolMode.InteractiveConversation), Token);
        reply.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        reply.Message.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Default_thinking_replays_only_the_observed_native_tool_or_question_in_its_exact_turn(bool question)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Profile = f.Profile with { Reasoning = new("default") };
        var firstWire = question ? AskUserResponse("""{"prompt":"Which?","options":["One","Two"],"minimum":1,"maximum":1}""") : Call;
        firstWire = firstWire.Replace("\"content\":\"\"", "\"content\":\"\",\"thinking\":\"private reasoning\"", StringComparison.Ordinal);
        f.Chat = (message, _) => Task.FromResult(Json(message, f.Bodies.Count == 1 ? firstWire :
            question ? StructuredResponse("""{"kind":"answer","answer":"Genuine answer"}""") : Final));
        var first = f.Request(toolMode: ModelToolMode.InteractiveConversation, clarificationAllowed: question);
        var reply = await f.Transport.CompleteAsync(first, Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        ModelToolMessage[] history = question
            ? [reply.Message!, new ModelQuestionAnswerMessage((ModelClarificationQuestion)reply.Message!,
                new(["option-0"]), Kora.Core.Hosting.RequestOrigin.LocalUi)]
            : [reply.Message!, ModelToolProtocol.CreateToolResult(((ModelAssistantToolCalls)reply.Message!).Calls[0], VersionReply())];
        var next = ModelToolProtocol.CreateRequest(first.Provenance, first.Profile, first.Context, history, 2, clarificationAllowed: question);
        var final = await f.Transport.CompleteAsync(next, Token);
        final.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        final.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("Genuine answer");
        using var sent = JsonDocument.Parse(f.Bodies[1]);
        sent.RootElement.TryGetProperty("think", out _).Should().BeFalse();
        sent.RootElement.GetProperty("messages")[2].GetProperty("thinking").GetString().Should().Be("private reasoning");
        System.Text.Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(final.Message!)).Should().NotContain("private reasoning");
        final.Usage!.InputUtf8Bytes.Should().BeGreaterThanOrEqualTo(f.Bodies[1].Length);
    }

    [Theory]
    [InlineData(0, ModelTurnOutcome.Succeeded)]
    [InlineData(-1, ModelTurnOutcome.Denied)]
    public async Task Hidden_thinking_consumes_the_exact_inclusive_physical_output_budget(int adjustment, ModelTurnOutcome outcome)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Profile = f.Profile with { Reasoning = new("default") };
        var wire = Final.Replace("\"Genuine answer\"", "\"Genuine answer\",\"thinking\":\"\\u00e9 private reasoning\"", StringComparison.Ordinal);
        f.Chat = (message, _) => Task.FromResult(Json(message, wire));
        var count = System.Text.Encoding.UTF8.GetByteCount(wire);
        var reply = await f.Transport.CompleteAsync(f.Request(toolMode: ModelToolMode.InteractiveConversation,
            budget: new(ModelToolProtocol.MaximumInputUtf8Bytes, count + adjustment)), Token);
        reply.Outcome.Should().Be(outcome);
        if (outcome == ModelTurnOutcome.Succeeded) { reply.Usage!.OutputUtf8Bytes.Should().Be(count); }
        else { reply.Message.Should().BeNull(); }
    }

    private static readonly JsonSerializerOptions NativeSdkJsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    [Theory]
    [InlineData("/api/version", 429)]
    [InlineData("/api/version", 500)]
    [InlineData("/api/tags", 429)]
    [InlineData("/api/tags", 500)]
    public async Task Sdk_metadata_failure_never_retries_or_sends_chat(string path, int status)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Metadata = (message, _) => Task.FromResult(Json(message,
            string.Equals(message.RequestUri!.AbsolutePath, path, StringComparison.Ordinal)
                ? """{"error":"unavailable"}""" : """{"version":"fake-runtime"}""",
            string.Equals(message.RequestUri.AbsolutePath, path, StringComparison.Ordinal) ? (HttpStatusCode)status : HttpStatusCode.OK));
        var request = f.Request();

        var reply = await f.Transport.CompleteAsync(request, Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        reply.Message.Should().BeNull();
        reply.Usage.Should().BeNull();
        f.Paths.Should().Equal(path is "/api/version" ? ["/api/version"] : ["/api/version", "/api/tags"]);
        (await f.Transport.CompleteAsync(request, Token)).Outcome.Should().Be(ModelTurnOutcome.Denied);
        f.Bodies.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"version":123}""")]
    [InlineData("""{"version":"fake-runtime","version":"fake-runtime"}""")]
    public async Task Sdk_metadata_defaults_and_coercion_cannot_admit_an_invalid_runtime(string wire)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Metadata = (message, _) => Task.FromResult(Json(message, wire));

        var reply = await f.Transport.CompleteAsync(f.Request(), Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Denied);
        reply.Message.Should().BeNull();
        f.Paths.Should().Equal("/api/version");
        f.Bodies.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("unconsumed-date")]
    [InlineData("2026-10-19T20:30:00Z")]
    public async Task Sdk_catalogue_preserves_optional_uninterpreted_dates_and_exact_prefixed_digest(string modified)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Metadata = (message, _) => Task.FromResult(Json(message,
            message.RequestUri!.AbsolutePath is "/api/version" ? """{"version":"fake-runtime"}"""
                : JsonSerializer.Serialize(new
                {
                    models = new[]
                    {
                        new { name = Model, model = Model, digest = "sha256:" + Digest.ToUpperInvariant(), modified_at = modified },
                    },
                })));

        var reply = await f.Transport.CompleteAsync(f.Request(), Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        reply.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("Genuine answer");
        f.Paths.Should().Equal("/api/version", "/api/tags", "/api/chat");
    }

    [Theory]
    [InlineData(429, false, false)]
    [InlineData(500, false, false)]
    [InlineData(429, true, false)]
    [InlineData(500, true, false)]
    [InlineData(429, false, true)]
    [InlineData(500, false, true)]
    public async Task Sdk_failure_never_retries_or_reuses_the_failed_conversation(int status, bool streaming, bool tools)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        f.Chat = (message, _) => Task.FromResult(Json(message, """{"error":"unavailable"}""", (HttpStatusCode)status));
        var request = f.Request(toolMode: tools ? ModelToolMode.ReadOnly : ModelToolMode.None);

        var updates = 0;
        var reply = streaming
            ? await f.Transport.CompleteWithAnswerAsync(request, (_, _) =>
            {
                updates++;
                return ValueTask.CompletedTask;
            }, Token)
            : await f.Transport.CompleteAsync(request, Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        reply.Message.Should().BeNull();
        reply.Usage.Should().BeNull();
        updates.Should().Be(0);
        f.Paths.Should().Equal("/api/version", "/api/tags", "/api/chat");
        (await f.Transport.CompleteAsync(request, Token)).Outcome.Should().Be(ModelTurnOutcome.Denied);
        f.Bodies.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sdk_native_tool_history_preserves_batch_order_exact_results_and_only_provider_supplied_ids(bool ids)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        var batch = JsonSerializer.Serialize(new
        {
            model = Model,
            done = true,
            message = new
            {
                role = "assistant",
                content = "",
                tool_calls = Enumerable.Range(0, 2).Select(index => new
                {
                    id = ids ? $"provider_{index}" : null,
                    type = "function",
                    function = new { index, name = "application.get_version", arguments = new Dictionary<string, string>(StringComparer.Ordinal) },
                }),
            },
        }, NativeSdkJsonOptions);
        f.Chat = (message, _) => Task.FromResult(Json(message, f.Bodies.Count == 1 ? batch : Final));
        var first = await f.Transport.CompleteAsync(f.Request(), Token);
        var calls = first.Message.Should().BeOfType<ModelAssistantToolCalls>().Subject;
        calls.Calls.Select(call => call.CallId).Should().Equal(ids
            ? ["provider_0", "provider_1"] : ["ollama_r1_c0", "ollama_r1_c1"]);
        var results = calls.Calls.Select(call => ModelToolProtocol.CreateToolResult(call, VersionReply())).ToArray();

        var final = await f.Transport.CompleteAsync(f.Request([calls, .. results], 2), Token);

        final.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        using var sent = JsonDocument.Parse(f.Bodies[1]);
        var messages = sent.RootElement.GetProperty("messages");
        var nativeCalls = messages[2].GetProperty("tool_calls");
        nativeCalls.GetArrayLength().Should().Be(2);
        for (var index = 0; index < 2; index++)
        {
            nativeCalls[index].GetProperty("function").GetProperty("index").GetInt32().Should().Be(index);
            nativeCalls[index].TryGetProperty("id", out var callId).Should().Be(ids);
            messages[index + 3].TryGetProperty("tool_call_id", out var resultId).Should().Be(ids);
            if (ids)
            {
                callId.GetString().Should().Be($"provider_{index}");
                resultId.GetString().Should().Be($"provider_{index}");
            }
            messages[index + 3].GetProperty("tool_name").GetString().Should().Be("application.get_version");
            messages[index + 3].GetProperty("content").GetString().Should()
                .Be(System.Text.Encoding.UTF8.GetString(results[index].Result.AsSpan()));
        }
        f.Bodies.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("thinking")]
    [InlineData("wrong-model")]
    [InlineData("trailing")]
    [InlineData("unknown")]
    public async Task Buffered_sdk_decoding_cannot_normalize_a_forbidden_native_response(string fault)
    {
        await using var f = new Fixture();
        using var root = f.Root();
        var wire = fault switch
        {
            "duplicate" => Final.Replace("\"Genuine answer\"", "\"Genuine answer\",\"content\":\"second\"", StringComparison.Ordinal),
            "thinking" => Final.Replace("\"Genuine answer\"", "\"Genuine answer\",\"thinking\":\"hidden\"", StringComparison.Ordinal),
            "wrong-model" => Final.Replace(Model, "other-model", StringComparison.Ordinal),
            "trailing" => Final + "\n" + Final,
            "unknown" => Final[..^1] + ",\"authority\":true}",
            _ => throw new ArgumentOutOfRangeException(nameof(fault)),
        };
        f.Chat = (message, _) => Task.FromResult(Json(message, wire));
        var request = f.Request(toolMode: ModelToolMode.None);

        var reply = await f.Transport.CompleteAsync(request, Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Denied);
        reply.Message.Should().BeNull();
        f.Bodies.Should().ContainSingle();
        (await f.Transport.CompleteAsync(request, Token)).Outcome.Should().Be(ModelTurnOutcome.Denied);
        f.Bodies.Should().ContainSingle();
    }

    [Fact]
    public async Task Buffered_sdk_preserves_exact_text_and_optional_usage_without_sending_host_identity()
    {
        await using var f = new Fixture();
        using var root = f.Root();
        const string answer = "Line one.\r\n  \u00e9 and \u03bb.\t";
        f.Chat = (message, _) => Task.FromResult(Json(message, JsonSerializer.Serialize(new
        {
            model = Model,
            message = new { role = "assistant", content = answer },
            done = true,
            prompt_eval_count = 7,
            eval_count = 3,
        })));
        var reply = await f.Transport.CompleteAsync(f.Request(toolMode: ModelToolMode.None), Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        reply.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be(answer);
        reply.TokenUsage.Should().Be(new ModelTokenUsage(7, 3, 7));
        using var sent = JsonDocument.Parse(f.Bodies.Should().ContainSingle().Subject);
        sent.RootElement.EnumerateObject().Select(field => field.Name).Should()
            .BeEquivalentTo("model", "messages", "stream", "think", "truncate", "shift");
        sent.RootElement.GetProperty("messages").EnumerateArray().Select(message => message.GetProperty("content").GetString())
            .Should().Equal("Tools are host-mediated observations.\n\n" + SensitiveDataInstruction.File.Text,
                "Return the actual application version.");
    }
}
