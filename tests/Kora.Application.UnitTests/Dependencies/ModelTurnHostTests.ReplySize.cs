using System.Text;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Scripts;
using Kora.Core.Storage;
using Kora.Core.Tools;

using Microsoft.Extensions.Logging.Abstractions;

using ScriptTool = Kora.Core.Scripts.ConversationScriptTool;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData(false, ModelReplySize.Medium, 8_192)]
    [InlineData(false, ModelReplySize.ExtraLarge, 32_768)]
    [InlineData(true, ModelReplySize.Small, 4_096)]
    [InlineData(true, ModelReplySize.ExtraLarge, 65_536)]
    public async Task EachServiceKeepsTheReplySizeItCapturedWhenTheTurnStarted(bool claude, ModelReplySize size, int budget)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var sizes = new LocalModelReplySizePreferences(new ReplySizeStore());
        var service = claude ? ModelProviderIdentity.Claude : ModelProviderIdentity.Ollama;
        sizes.Save(service, size);
        sizes.Save(claude ? ModelProviderIdentity.Ollama : ModelProviderIdentity.Claude, ModelReplySize.Small);
        var harness = new ScriptHarness(f);
        harness.Answers.Enqueue("once");
        harness.Script = async (handler, token) =>
        {
            if (!await handler.ReviewAsync(new([NotesAccess], [], []), token)) { return new(ScriptRunOutcome.Declined); }
            // A change while the turn runs applies only to the next turn.
            sizes.Save(service, size == ModelReplySize.Small ? ModelReplySize.Large : ModelReplySize.Small);
            return new(ScriptRunOutcome.Completed, new string('x', 40_000));
        };
        harness.Bind();

        var (receipt, transport) = await SubmitWithReplySizesAsync(f, harness, sizes, claude, ScriptCall, ScriptAnswer);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        transport.Requests.Should().HaveCount(2).And.AllSatisfy(request =>
        {
            request.Context.Constraints!.OutputUtf8Bytes.Should().Be(budget);
            request.Budget.OutputUtf8Bytes.Should().BeLessThanOrEqualTo(budget);
            request.Context.Tools.Single(tool => string.Equals(tool.Id, ScriptTool.Id, StringComparison.Ordinal))
                .Limits.Should().Be(new CapabilityLimits(budget / 2, 1, budget / 4));
        });
        var result = transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single();
        result.Result.Length.Should().BeInRange(budget / 4 - 1, budget / 4, "the script output returned to the model is a quarter");
        Encoding.UTF8.GetString(result.Result.AsSpan()).Should().Contain("\"truncated\":true");
        harness.Published.Single().Result.Output.Should().HaveLength(40_000, "the whole report is still shown in the conversation");
    }

    [Theory]
    [InlineData(false, 8_192)]
    [InlineData(true, 8_192)]
    public async Task WithoutAnySavedSizeATurnUsesMediumEvenWithoutResourceTools(bool claude, int budget)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f);
        var sizes = new LocalModelReplySizePreferences(new ReplySizeStore());

        var (receipt, transport) = await SubmitWithReplySizesAsync(f, harness, sizes, claude, FinalAnswer);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var constraints = transport.Requests.Single().Context.Constraints!;
        constraints.Version.Should().Be(3);
        constraints.OutputUtf8Bytes.Should().Be(budget);
        constraints.ToolIds.Should().NotContain(ScriptTool.Id);
    }

    [Fact]
    public async Task TheSmallestSizeWithoutResourceToolsKeepsTheUnconstrainedConversationContract()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var sizes = new LocalModelReplySizePreferences(new ReplySizeStore());
        sizes.Save(ModelProviderIdentity.Ollama, ModelReplySize.Small);

        var (receipt, transport) = await SubmitWithReplySizesAsync(f, new ScriptHarness(f), sizes, false, FinalAnswer);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        transport.Requests.Single().Context.Constraints.Should().BeNull();
    }

    [Fact]
    public async Task AMalformedSavedSizeFailsTheTurnClosedBeforeAnythingIsSent()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var store = new ReplySizeStore();
        store.WriteText("model-reply-size-on-device.txt", "huge");
        var sizes = new LocalModelReplySizePreferences(store);

        var submit = () => SubmitWithReplySizesAsync(f, new ScriptHarness(f), sizes, false, FinalAnswer);

        await submit.Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task AnAnswerBeyondTheSmallestSizeIsRetainedWhenTheTurnsSizeAdmitsIt()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var sizes = new LocalModelReplySizePreferences(new ReplySizeStore());
        sizes.Save(ModelProviderIdentity.Ollama, ModelReplySize.Large);
        var answer = new string('a', 12_000);
        var reply = System.Text.Json.JsonSerializer.Serialize(new { kind = "answer", answer });

        var (receipt, _) = await SubmitWithReplySizesAsync(f, new ScriptHarness(f), sizes, false, reply);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse!.Body.Should().Be(answer);
    }

    private static async Task<(ConversationSubmissionReceipt Receipt, ToolTransport Transport)> SubmitWithReplySizesAsync(
        Fixture f, ScriptHarness harness, LocalModelReplySizePreferences sizes, bool claude, params string[] script)
    {
        var transport = new ToolTransport(script);
        await using var loop = claude ? null : CreateLoop(f, transport);
        var runtime = claude ? new ClaudeRuntime(toolTransport: transport) : null;
        var host = claude ? f.ClaudeProfiles(runtime!, new(f, f.Time)) : MetadataHost(f, loop!, null);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationScriptTool: harness.Tool,
            replySizes: sizes);
        var receipt = await service.SubmitAsync(new(f.Session, null), "List my Data folder.", () => true, Token);
        return (receipt, transport);
    }
}
