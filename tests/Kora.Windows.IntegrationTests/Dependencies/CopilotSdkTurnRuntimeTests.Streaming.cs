using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Tools;
using Microsoft.Copilot;
using Microsoft.Extensions.AI;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class CopilotSdkTurnRuntimeTests
{
    [Fact]
    public async Task Tool_free_sdk_streams_only_after_reviewed_transmission_and_preserves_final_answer()
    {
        var fixture = new Fixture { ToolMode = ModelToolMode.None };
        var answers = new List<string>();
        fixture.Client.Stream = async (publish, token) =>
        {
            fixture.Network.Sends.Should().Be(1);
            await publish(0, "genuine", token);
            await publish(0, "genuine answer", token);
            return "genuine answer";
        };
        using var root = fixture.Root();
        var reply = await fixture.Runtime.RunWithAnswerAsync(fixture.Provenance, fixture.Profile, fixture.Context,
            fixture.Current, fixture.Tool, (_, _) => ValueTask.FromResult(true), (update, _) =>
            {
                update.Provenance.Should().BeSameAs(fixture.Provenance);
                answers.Add(update.Answer);
                return ValueTask.CompletedTask;
            }, Token);
        reply.Should().Be(new CopilotTurnReply(ModelTurnOutcome.Succeeded, "genuine answer"));
        answers.Should().Equal("genuine", "genuine answer");
        fixture.Client.Configuration!.Events.Streaming.Should().BeTrue();
        AssertSystemInstruction(fixture.Client.Configuration);
        fixture.Client.Configuration.Tools.Definitions.Should().BeEmpty();
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("no-transmission")]
    [InlineData("revoked-account")]
    [InlineData("invalid-content")]
    [InlineData("nonmonotonic")]
    [InlineData("different-final")]
    [InlineData("segment-regression")]
    [InlineData("pre-tool-final")]
    public async Task Invalid_or_revoked_stream_never_publishes_an_unadmitted_prefix_or_returns_success(string fault)
    {
        var fixture = new Fixture { ToolMode = ModelToolMode.None, BypassTransmission = fault is "no-transmission" };
        var answers = new List<string>();
        fixture.Client.Stream = async (publish, token) =>
        {
            if (fault is "revoked-account") { fixture.AccountAvailable = false; }
            await publish(fault is "segment-regression" ? 1 : 0, fault is "invalid-content" ? "answer\0" : "answer", token);
            if (fault is "nonmonotonic") { await publish(0, "replacement", token); }
            if (fault is "segment-regression") { await publish(0, "answer continued", token); }
            if (fault is "pre-tool-final") { await publish(1, "after tool", token); }
            return fault is "different-final" ? "other final" : "answer";
        };
        using var root = fixture.Root();
        var reply = await fixture.Runtime.RunWithAnswerAsync(fixture.Provenance, fixture.Profile, fixture.Context,
            fixture.Current, fixture.Tool, (_, _) => ValueTask.FromResult(true), (update, _) =>
            {
                answers.Add(update.Answer);
                return ValueTask.CompletedTask;
            }, Token);
        reply.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        reply.Answer.Should().BeNull();
        answers.Should().Equal(fault is "nonmonotonic" or "different-final" or "segment-regression" ? ["answer"]
            : fault is "pre-tool-final" ? ["answer", "after tool"] : []);
        fixture.Client.Stops.Should().Be(1);
        fixture.Client.Disposals.Should().Be(1);
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

#pragma warning disable MCPSDK001 // Supplies actual SDK callback context to the deterministic client boundary.
    [Fact]
    public async Task Conversation_tools_stream_and_a_later_segment_replaces_the_pre_tool_provisional_text()
    {
        var fixture = new Fixture { ToolMode = ModelToolMode.InteractiveConversation };
        var calls = 0;
        fixture.Tool = (id, _, _) =>
        {
            calls++;
            id.Should().Be(ReadOnlyCapabilityCatalog.Version);
            return ValueTask.FromResult(new CapabilityReply(CapabilityOutcome.Succeeded, "synthetic-version"));
        };
        var answers = new List<(int Segment, string Answer)>();
        fixture.Client.Stream = async (publish, token) =>
        {
            await publish(0, "Let me check", token);
            var function = fixture.Client.Configuration!.Tools.Definitions!.OfType<AIFunction>()
                .Single(item => string.Equals(item.Name, "kora_application_get_version", StringComparison.Ordinal));
            await function.InvokeAsync(new AIFunctionArguments(StringComparer.Ordinal)
            {
                ["input"] = "{}",
                Context = new Dictionary<object, object?>
                {
                    [typeof(ToolInvocation)] = new ToolInvocation { SessionId = fixture.Client.SessionId, ToolName = function.Name },
                },
            }, token);
            await publish(1, "Version", token);
            await publish(1, "Version 1", token);
            return "Version 1";
        };
        using var root = fixture.Root();
        var reply = await fixture.Runtime.RunWithAnswerAsync(fixture.Provenance, fixture.Profile, fixture.Context,
            fixture.Current, fixture.Tool, (_, _) => ValueTask.FromResult(true), (update, _) =>
            {
                answers.Add((update.Segment, update.Answer));
                return ValueTask.CompletedTask;
            }, Token);
        reply.Should().Be(new CopilotTurnReply(ModelTurnOutcome.Succeeded, "Version 1"));
        answers.Should().Equal((0, "Let me check"), (1, "Version"), (1, "Version 1"));
        calls.Should().Be(1);
        fixture.Client.Configuration!.Events.Streaming.Should().BeTrue();
        fixture.Client.Configuration.Tools.Definitions.Should().NotBeEmpty();
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }
#pragma warning restore MCPSDK001

    [Fact]
    public async Task Streaming_cannot_enable_tools_or_construct_a_client_for_a_tool_bearing_turn()
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        var result = await fixture.Runtime.RunWithAnswerAsync(fixture.Provenance, fixture.Profile, fixture.Context,
            fixture.Current, fixture.Tool, (_, _) => ValueTask.FromResult(true),
            (_, _) => throw new InvalidOperationException("No provisional answer is admitted"), Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Denied);
        fixture.Options.Should().BeNull();
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }
}
