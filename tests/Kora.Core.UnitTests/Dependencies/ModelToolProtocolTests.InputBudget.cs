using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    private static ModelTurnProvenance Hosted(ModelProviderIdentity provider) =>
        Provenance() with { Selection = ModelProviderSelection.OllamaCandidate with { Provider = provider } };

    private static ModelToolContext ConversationContext(ModelTurnProvenance provenance, ModelTurnConstraints? constraints = null) =>
        ModelToolProtocol.ReadContext(new ModelContextEnvelope(provenance.Request, "policy", "what is on my screen", [],
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), ModelToolMode.InteractiveConversation,
            constraints).Serialize(), provenance);

    [Fact]
    public void Only_hosted_and_local_interactive_conversations_receive_larger_tool_loop_input_budgets()
    {
        // 7 rounds × 80 KiB first round + 21 re-sent exchanges × 24 KiB.
        ModelToolProtocol.ClaudeConversationInputUtf8Bytes.Should().Be(1_089_536);
        var restriction = new ModelTurnConstraints(2, [ScreenTools.Capture], 1, 2, 16000, 2000, 1000);
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Claude, restriction)
            .Should().Be(ModelToolProtocol.ClaudeConversationInputUtf8Bytes, "a tool restriction narrows tools, not the budget");
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Copilot, null)
            .Should().Be(ModelToolProtocol.CopilotConversationInputUtf8Bytes);
        ModelToolProtocol.LocalConversationInputUtf8Bytes.Should().Be(65_536);
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Ollama, restriction)
            .Should().Be(ModelToolProtocol.LocalConversationInputUtf8Bytes, "a tool restriction narrows tools, not the budget");
        ModelToolProtocol.InputBudget(ModelToolMode.ReadOnly, ModelProviderIdentity.Ollama, restriction)
            .Should().Be(16000);
        ModelToolProtocol.InputBudget(ModelToolMode.None, ModelProviderIdentity.Ollama, null)
            .Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
        ModelToolProtocol.InputBudget(ModelToolMode.ReadOnly, ModelProviderIdentity.Claude,
            ClaudeObservationTools.Constrain([ReadOnlyCapabilityCatalog.Version])).Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
        ModelToolProtocol.InputBudget(ModelToolMode.HostedClarification, ModelProviderIdentity.Claude, null)
            .Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
        ModelToolProtocol.InputBudget(ModelToolMode.None, ModelProviderIdentity.Copilot, null)
            .Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
        ModelToolProtocol.InputBudget(ModelToolMode.ReadOnly, ModelProviderIdentity.Copilot, restriction)
            .Should().Be(16000);
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Codex, null)
            .Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Codex, restriction)
            .Should().Be(16000);
    }

    [Fact]
    public void Exchange_allowance_covers_every_conversation_tool_input_and_result_bound()
    {
        var tools = ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation);
        var exchange = tools.Max(tool => tool.Limits.MaximumInputUtf8Bytes) + tools.Max(tool => tool.Limits.MaximumOutputUtf8Bytes);
        // Two physical copies (Messages and count_tokens), each allowing doubled JSON re-escaping.
        (2 * 2 * exchange).Should().BeLessThanOrEqualTo(ModelToolProtocol.ClaudeConversationToolExchangeUtf8Bytes);
    }

    [Theory]
    [InlineData(ModelProviderIdentity.Claude, 1_089_536)]
    [InlineData(ModelProviderIdentity.Copilot, 716_800)]
    [InlineData(ModelProviderIdentity.Ollama, 65_536)]
    public void Requests_are_held_to_their_exact_provider_and_mode_input_budget(ModelProviderIdentity provider, int budget)
    {
        var provenance = Hosted(provider);
        var context = ConversationContext(provenance);
        ModelToolProtocol.CreateRequest(provenance, null, context, [], 1).Budget.InputUtf8Bytes.Should().Be(budget);
        var exact = () => ModelToolProtocol.CreateRequest(provenance, null, context, [], 1,
            new(budget, ModelToolProtocol.MaximumOutputUtf8Bytes));
        exact.Should().NotThrow();
        var beyond = () => ModelToolProtocol.CreateRequest(provenance, null, context, [], 1,
            new(budget + 1, ModelToolProtocol.MaximumOutputUtf8Bytes));
        // The hosted Claude budget is also the shared transport ceiling, so one more byte fails as an invalid budget.
        beyond.Should().Throw<InvalidDataException>().WithMessage(provider == ModelProviderIdentity.Claude
            ? "*shared host limits*" : "*exact turn constraints*");
        var restricted = ConversationContext(provenance, new(2, [ScreenTools.Capture], 1, 2, 16000, 2000, 1000));
        ModelToolProtocol.CreateRequest(provenance, null, restricted, [], 1).Budget.InputUtf8Bytes
            .Should().Be(budget);
    }

    [Fact]
    public void Only_the_local_conversation_holds_each_request_below_its_cumulative_budget()
    {
        ModelToolProtocol.RequestInputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Ollama, null)
            .Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
        ModelToolProtocol.RequestInputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Claude, null)
            .Should().Be(ModelToolProtocol.ClaudeConversationInputUtf8Bytes);
        ModelToolProtocol.RequestInputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Copilot, null)
            .Should().Be(ModelToolProtocol.CopilotConversationInputUtf8Bytes);
        var restriction = new ModelTurnConstraints(2, [ReadOnlyCapabilityCatalog.Version], 1, 2, 16000, 2000, 1000);
        ModelToolProtocol.RequestInputBudget(ModelToolMode.ReadOnly, ModelProviderIdentity.Ollama, restriction).Should().Be(16000);
    }

    [Fact]
    public void Budget_ceiling_is_the_largest_exact_context_budget()
    {
        new ModelToolBudget(ModelToolProtocol.ClaudeConversationInputUtf8Bytes, 1).InputUtf8Bytes
            .Should().Be(ModelToolProtocol.ClaudeConversationInputUtf8Bytes);
        var beyond = () => new ModelToolBudget(ModelToolProtocol.ClaudeConversationInputUtf8Bytes + 1, 1);
        beyond.Should().Throw<InvalidDataException>();
    }
}
