using System.Net;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class WindowsOllamaToolTransportTests
{
    [Theory]
    [InlineData("truncate", false)]
    [InlineData("truncate", true)]
    [InlineData("shift", false)]
    [InlineData("shift", true)]
    public async Task Native_context_overflow_never_returns_an_answer_from_incomplete_context(
        string option, bool streaming)
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        var evidence = new ModelContextEvidence(new(Guid.NewGuid()), fixture.RequestIdentity, new(1),
            "The exact reviewed source must remain in context.", ModelEvidenceDisclosure.LocalOnly);
        fixture.Chat = (message, _) =>
        {
            using var body = JsonDocument.Parse(fixture.Bodies.Single());
            var refusesContextLoss = body.RootElement.TryGetProperty(option, out var value)
                && value.ValueKind == JsonValueKind.False;
            return Task.FromResult(refusesContextLoss
                ? Json(message, """{"error":"context capacity exceeded"}""", HttpStatusCode.BadRequest)
                : Json(message, streaming ? AnswerChunk("Answer from incomplete context") + "\n" + AnswerTerminal
                    : Final));
        };
        var request = fixture.Request(evidence: [evidence], toolMode: ModelToolMode.None);
        var updates = new List<ModelAnswerUpdate>();
        var reply = streaming
            ? await fixture.Transport.CompleteWithAnswerAsync(request, (update, _) =>
            {
                updates.Add(update);
                return ValueTask.CompletedTask;
            }, Token)
            : await fixture.Transport.CompleteAsync(request, Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        reply.Provenance.Should().BeSameAs(request.Provenance);
        reply.Message.Should().BeNull();
        reply.Usage.Should().BeNull();
        updates.Should().BeEmpty();
        fixture.Bodies.Should().ContainSingle();
        Encoding.UTF8.GetString(fixture.Bodies[0]).Should().Contain(evidence.Content);
        (await fixture.Transport.CompleteAsync(request, Token)).Outcome.Should().Be(ModelTurnOutcome.Denied);
        fixture.Bodies.Should().ContainSingle();
    }

    [Theory]
    [InlineData(ModelToolMode.ReadOnly, 0, ModelTurnOutcome.Succeeded, ModelOutputFormat.Text)]
    [InlineData(ModelToolMode.ReadOnly, -1, ModelTurnOutcome.Denied, ModelOutputFormat.Text)]
    [InlineData(ModelToolMode.None, 0, ModelTurnOutcome.Succeeded, ModelOutputFormat.Text)]
    [InlineData(ModelToolMode.None, -1, ModelTurnOutcome.Denied, ModelOutputFormat.Text)]
    [InlineData(ModelToolMode.None, 0, ModelTurnOutcome.Succeeded, ModelOutputFormat.OwnedAgentProposal)]
    [InlineData(ModelToolMode.None, -1, ModelTurnOutcome.Denied, ModelOutputFormat.OwnedAgentProposal)]
    public async Task Remaining_native_input_budget_is_enforced_at_the_exact_complete_frame_boundary_before_HTTP(
        ModelToolMode mode, int adjustment, ModelTurnOutcome expected, ModelOutputFormat outputFormat)
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        var initial = fixture.Request(toolMode: mode, outputFormat: outputFormat);
        var canonicalBytes = ModelToolProtocol.SerializeRequest(initial).Length;
        var originalNativeBytes = await MeasureAsync(Model);
        fixture.BoundModel = Model + new string('m', Math.Max(1, canonicalBytes - originalNativeBytes + 1));
        var nativeBytes = await MeasureAsync(fixture.BoundModel);
        nativeBytes.Should().BeGreaterThan(canonicalBytes);
        var answer = NativeAnswer(fixture.BoundModel);
        Encoding.UTF8.GetByteCount(answer).Should().BeLessThan(ModelToolProtocol.MaximumOutputUtf8Bytes);
        fixture.Chat = (message, _) => Task.FromResult(Json(message, answer));
        var request = fixture.Request(budget: new(nativeBytes + adjustment, ModelToolProtocol.MaximumOutputUtf8Bytes),
            toolMode: mode, outputFormat: outputFormat);
        var reply = await fixture.Transport.CompleteAsync(request, Token);
        reply.Outcome.Should().Be(expected);
        reply.Provenance.Should().BeSameAs(request.Provenance);
        if (expected == ModelTurnOutcome.Succeeded)
        {
            fixture.Bodies.Should().ContainSingle().Which.Length.Should().Be(nativeBytes);
            using var body = JsonDocument.Parse(fixture.Bodies.Single());
            body.RootElement.TryGetProperty("tools", out _).Should().Be(mode == ModelToolMode.ReadOnly);
            reply.Usage.Should().Be(new ModelToolUsage(nativeBytes,
                Math.Max(Encoding.UTF8.GetByteCount(answer), ModelToolProtocol.SerializeMessage(reply.Message!).Length)));
        }
        else
        {
            fixture.Paths.Should().BeEmpty();
            reply.Message.Should().BeNull();
            reply.Usage.Should().BeNull();
        }

        async Task<int> MeasureAsync(string model)
        {
            await using var baseline = new Fixture { BoundModel = model };
            using var baselineRoot = baseline.Root();
            baseline.Chat = (message, _) => Task.FromResult(Json(message, NativeAnswer(model)));
            (await baseline.Transport.CompleteAsync(baseline.Request(toolMode: mode, outputFormat: outputFormat), Token))
                .Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            return baseline.Bodies.Single().Length;
        }
    }

    [Fact]
    public async Task Canonical_input_larger_than_native_is_charged_without_disclosing_host_evidence_identity()
    {
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        // A full set carries host-only provenance for each observation, while native messages include only its content.
        var evidence = Enumerable.Range(1, ModelContextEnvelope.MaximumEvidenceItems)
            .Select(index => new ModelContextEvidence(new(Guid.NewGuid()), fixture.RequestIdentity, new(index),
                FormattableString.Invariant($"Recorded read-only observation {index}."), ModelEvidenceDisclosure.LocalOnly))
            .ToArray();
        var request = fixture.Request(evidence: evidence);
        var reply = await fixture.Transport.CompleteAsync(request, Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        reply.Provenance.Should().BeSameAs(request.Provenance);
        var canonicalBytes = ModelToolProtocol.SerializeRequest(request).Length;
        canonicalBytes.Should().BeGreaterThan(fixture.Bodies.Single().Length);
        reply.Usage.Should().NotBeNull();
        var usage = reply.Usage!;
        usage.InputUtf8Bytes.Should().Be(canonicalBytes);
        usage.OutputUtf8Bytes.Should().Be(Math.Max(Encoding.UTF8.GetByteCount(Final),
            ModelToolProtocol.SerializeMessage(reply.Message!).Length));
        using var body = JsonDocument.Parse(fixture.Bodies.Single());
        AssertSystemInstruction(body.RootElement, request.Context.SystemPolicy);
        var sent = Encoding.UTF8.GetString(fixture.Bodies.Single());
        foreach (var item in evidence)
        {
            sent.Should().Contain(item.Content).And.NotContain(item.Id.Value.ToString("D"));
        }
        sent.Should().NotContain(fixture.RequestIdentity.SessionId.Value.ToString("D"));
    }

    [Theory]
    [InlineData(0, ModelTurnOutcome.Succeeded, ModelOutputFormat.Text)]
    [InlineData(1, ModelTurnOutcome.Denied, ModelOutputFormat.Text)]
    [InlineData(0, ModelTurnOutcome.Succeeded, ModelOutputFormat.OwnedAgentProposal)]
    [InlineData(1, ModelTurnOutcome.Denied, ModelOutputFormat.OwnedAgentProposal)]
    public async Task Remaining_output_budget_bounds_the_complete_raw_response_not_the_global_maximum(
        int extra, ModelTurnOutcome expected, ModelOutputFormat outputFormat)
    {
        const int remaining = 512;
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        var text = Final.PadRight(remaining + extra, ' ');
        Encoding.UTF8.GetByteCount(text).Should().Be(remaining + extra);
        fixture.Chat = (message, _) => Task.FromResult(Json(message, text));
        var reply = await fixture.Transport.CompleteAsync(
            fixture.Request(budget: new(ModelToolProtocol.MaximumInputUtf8Bytes, remaining),
                toolMode: outputFormat == ModelOutputFormat.OwnedAgentProposal ? ModelToolMode.None : ModelToolMode.ReadOnly,
                outputFormat: outputFormat), Token);
        reply.Outcome.Should().Be(expected);
        if (expected == ModelTurnOutcome.Succeeded)
        {
            reply.Usage.Should().NotBeNull();
            reply.Usage!.OutputUtf8Bytes.Should().Be(remaining);
        }
        else
        {
            reply.Message.Should().BeNull();
            reply.Usage.Should().BeNull();
        }
        fixture.Bodies.Should().ContainSingle();
    }

    [Fact]
    public async Task Unknown_length_stream_is_bounded_by_remaining_output_plus_one_and_disposed_without_success()
    {
        const int remaining = 512;
        await using var fixture = new Fixture();
        using var root = fixture.Root();
        var stream = new ControlledStream(Encoding.UTF8.GetBytes(new string(' ', remaining + 20)));
        stream.Release.TrySetResult();
        fixture.Chat = (message, _) => Task.FromResult(Streaming(message, stream));
        var reply = await fixture.Transport.CompleteAsync(
            fixture.Request(budget: new(ModelToolProtocol.MaximumInputUtf8Bytes, remaining)), Token);
        reply.Outcome.Should().Be(ModelTurnOutcome.Denied);
        reply.Message.Should().BeNull();
        reply.Usage.Should().BeNull();
        stream.ReadBytes.Should().Be(remaining + 1);
        stream.Disposed.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, ModelTurnOutcome.Succeeded)]
    [InlineData(-1, ModelTurnOutcome.Denied)]
    public async Task Canonical_output_charge_cannot_be_understated_by_shorter_native_tool_calls(
        int adjustment, ModelTurnOutcome expected)
    {
        await using var fixture = new Fixture { BoundModel = "m" };
        using var root = fixture.Root();
        var text = JsonSerializer.Serialize(new
        {
            model = fixture.BoundModel,
            message = new
            {
                role = "assistant",
                content = "",
                tool_calls = Enumerable.Range(0, ModelToolProtocol.MaximumCalls)
                    .Select(_ => new { function = new { name = ReadOnlyCapabilityCatalog.Version, arguments = new Dictionary<string, string>(StringComparer.Ordinal) } }),
            },
            done = true,
        });
        var bytes = Encoding.UTF8.GetBytes(text);
        var canonical = OllamaToolWire.ReadReply(bytes, fixture.BoundModel, 1).Message;
        var canonicalBytes = ModelToolProtocol.SerializeMessage(canonical).Length;
        canonicalBytes.Should().BeGreaterThan(bytes.Length);
        fixture.Chat = (message, _) => Task.FromResult(Json(message, text));
        var reply = await fixture.Transport.CompleteAsync(
            fixture.Request(budget: new(ModelToolProtocol.MaximumInputUtf8Bytes, canonicalBytes + adjustment)), Token);
        reply.Outcome.Should().Be(expected);
        if (expected == ModelTurnOutcome.Succeeded)
        {
            reply.Message.Should().BeOfType<ModelAssistantToolCalls>().Which.Calls
                .Should().HaveCount(ModelToolProtocol.MaximumCalls);
            reply.Usage!.OutputUtf8Bytes.Should().Be(canonicalBytes);
        }
        else
        {
            reply.Message.Should().BeNull();
            reply.Usage.Should().BeNull();
        }
        fixture.Bodies.Should().ContainSingle();
    }

    private static string NativeAnswer(string model) => JsonSerializer.Serialize(new
    {
        model,
        message = new { role = "assistant", content = "Genuine answer" },
        done = true,
        done_reason = "stop",
    });
}
