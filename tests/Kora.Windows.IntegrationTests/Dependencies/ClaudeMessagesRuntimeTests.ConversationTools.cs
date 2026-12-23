using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class ClaudeMessagesRuntimeTests
{
    private static void AssertSystemInstruction(JsonElement body, string policy)
    {
        var system = body.GetProperty("system");
        var text = system.ValueKind == JsonValueKind.String ? system.GetString()
            : system.EnumerateArray().Single().GetProperty("text").GetString();
        text.Should().Be(policy + "\n\n" + SensitiveDataInstruction.File.Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Settings_routed_history_runs_the_conversation_tool_loop_with_its_exact_measured_first_round(bool vision)
    {
        var f = new ClaudeAccountBrokerTests.Fixture();
        if (vision)
        {
            f.ModelsJson = ClaudeAccountBrokerTests.Fixture.Page([ClaudeAccountBrokerTests.Fixture.Model().Replace(
                "\"effort\":{\"supported\":false}", "\"effort\":{\"supported\":false},\"image_input\":{\"supported\":true}",
                StringComparison.Ordinal)]);
        }
        await using var broker = f.Create();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
        var catalogue = await broker.ObserveAsync(Token);
        var profile = f.Profile(catalogue);
        var original = new HostRequest(new(Guid.NewGuid()), request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var prior = new ModelTurnProvenance(new(Guid.NewGuid()), original, catalogue.Models[0].Selection);
        var message = new ConversationMessage(original, new(1), 1, 3, f.Time.GetUtcNow(), "earlier whole user",
            ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome)
        {
            Version = 2, Execution = prior, ExecutionMetadataRevision = 0,
            AssistantResponse = new(prior, "earlier retained assistant"),
        };
        var history = new HostedConversationHistoryContext(request, "what is on my screen", f.Time.GetUtcNow(),
            f.Time.GetUtcNow().AddMinutes(1), ModelToolMode.InteractiveConversation);
        history.Include(new(message, ConversationHistoryRole.Assistant)).Should().BeTrue();
        var context = history.Context;
        context.ToolMode.Should().Be(ModelToolMode.InteractiveConversation);
        f.Respond = post => ClaudeAccountBrokerTests.Fixture.Json(
            post.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal) ? "{\"input_tokens\":25}" : Answer);
        await using var runtime = new ClaudeMessagesRuntime(broker, f.Time, NullLogger<ClaudeMessagesRuntime>.Instance, f.CreateHttp);
        var measured = await runtime.MeasureHistoryInputAsync(catalogue.Models[0].Selection, profile, context, Token);
        f.Requests.Should().NotContain(post => string.Equals(post.Method, "POST", StringComparison.Ordinal));
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, catalogue.Models[0].Selection);
        await using var transport = (await runtime.OpenToolTurnAsync(provenance, profile, context,
            (_, _) => ValueTask.FromResult(true), _ => ValueTask.FromResult(true), Token))!;
        var capability = transport.Should().BeAssignableTo<IModelVisionCapability>().Which;
        (await capability.SupportsVisionAsync(provenance, profile, Token)).Should().Be(vision);
        (await capability.SupportsVisionAsync(prior, profile, Token)).Should().BeFalse();

        // The ordinary first round advertises ask_user, exactly as the measured preparation does.
        var reply = await transport.CompleteAsync(ChatRequest(provenance, profile,
            ModelToolProtocol.ReadContext(context.Serialize(), provenance), [], 1, clarificationAllowed: true), Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var posts = f.Requests.Where(post => post.Method is "POST").ToArray();
        posts.Should().HaveCount(2);
        posts.Sum(post => post.Body.Length).Should().Be(measured);
        using var wire = JsonDocument.Parse(posts[1].Body);
        var user = wire.RootElement.GetProperty("messages")[0];
        user.GetProperty("role").GetString().Should().Be("user");
        var blocks = user.GetProperty("content").EnumerateArray().Select(block => block.GetProperty("text").GetString()).ToArray();
        // History and the original request share the versioned native frame of the ordinary Claude conversation.
        blocks.Should().Equal(HostedConversationHistoryContext.NativeInput(context));
        blocks[0].Should().Contain("earlier retained assistant").And.Contain("what is on my screen");
        AssertSystemInstruction(wire.RootElement, HostedConversationHistoryContext.ToolPolicy);
        wire.RootElement.GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString())
            .Should().Contain([ClaudeToolMessages.Name(ScreenTools.Capture), ClaudeToolMessages.Name(SettingsNavigationTool.Id)]);
    }

    [Fact]
    public async Task A_complete_history_envelope_fits_the_measured_first_round_and_the_larger_tool_loop_budget()
    {
        var f = new ClaudeAccountBrokerTests.Fixture();
        await using var broker = f.Create();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Windows, HostOperation.Request);
        await broker.SignInAsync(ClaudeAccountBrokerTests.Fixture.Credential, () => true, Token);
        var catalogue = await broker.ObserveAsync(Token);
        var profile = f.Profile(catalogue);
        var now = f.Time.GetUtcNow();
        var history = new HostedConversationHistoryContext(request, "what is on my screen", now, now.AddMinutes(1), ModelToolMode.InteractiveConversation);
        var body = string.Concat(Enumerable.Repeat("plain words ", 130));
        for (var sequence = 8; sequence >= 1; sequence--)
        {
            var original = new HostRequest(new(Guid.NewGuid()), request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            var prior = new ModelTurnProvenance(new(Guid.NewGuid()), original, catalogue.Models[0].Selection);
            var message = new ConversationMessage(original, new(1), sequence, 3, now, body,
                ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome)
            { Version = 2, Execution = prior, ExecutionMetadataRevision = 0, AssistantResponse = new(prior, body) };
            history.Include(new(message, ConversationHistoryRole.Assistant));
            history.Include(new(message, ConversationHistoryRole.User));
        }
        var context = history.Context;
        context.Serialize().Length.Should().BeGreaterThan(ModelContextEnvelope.MaximumInputUtf8Bytes * 9 / 10,
            "the history envelope is nearly complete");
        f.Respond = post => ClaudeAccountBrokerTests.Fixture.Json(
            post.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal) ? "{\"input_tokens\":25}" : Answer);
        await using var runtime = new ClaudeMessagesRuntime(broker, f.Time, NullLogger<ClaudeMessagesRuntime>.Instance, f.CreateHttp);
        var measured = await runtime.MeasureHistoryInputAsync(catalogue.Models[0].Selection, profile, context, Token);
        measured.Should().BeGreaterThan(ModelContextEnvelope.MaximumInputUtf8Bytes)
            .And.BeLessThanOrEqualTo(ModelToolProtocol.ClaudeConversationHistoryRoundUtf8Bytes);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, catalogue.Models[0].Selection);
        await using var transport = (await runtime.OpenToolTurnAsync(provenance, profile, context,
            (_, _) => ValueTask.FromResult(true), _ => ValueTask.FromResult(true), Token))!;
        var toolRequest = ChatRequest(provenance, profile, ModelToolProtocol.ReadContext(context.Serialize(), provenance), [], 1,
            clarificationAllowed: true);
        toolRequest.Budget.InputUtf8Bytes.Should().Be(ModelToolProtocol.ClaudeConversationInputUtf8Bytes);

        var reply = await transport.CompleteAsync(toolRequest, Token);

        reply.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        reply.Usage!.InputUtf8Bytes.Should().Be(measured, "the charged round is exactly the measured physical input");
        var posts = f.Requests.Where(post => post.Method is "POST").ToArray();
        posts.Should().HaveCount(2);
        posts.Should().OnlyContain(post => post.Body.Length <= CopilotTransmission.MaximumTextBodyBytes);
    }
}
