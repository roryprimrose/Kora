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
    public void Only_the_hosted_claude_conversation_receives_the_measured_tool_loop_input_budget()
    {
        // 7 rounds × 80 KiB first round + 21 re-sent exchanges × 24 KiB.
        ModelToolProtocol.ClaudeConversationInputUtf8Bytes.Should().Be(1_089_536);
        var restriction = new ModelTurnConstraints(2, [ScreenTools.Capture], 1, 2, 16000, 2000, 1000);
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Claude, restriction)
            .Should().Be(ModelToolProtocol.ClaudeConversationInputUtf8Bytes, "a tool restriction narrows tools, not the budget");
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Copilot, null)
            .Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
        ModelToolProtocol.InputBudget(ModelToolMode.InteractiveConversation, ModelProviderIdentity.Ollama, restriction)
            .Should().Be(16000);
        ModelToolProtocol.InputBudget(ModelToolMode.ReadOnly, ModelProviderIdentity.Claude,
            ClaudeObservationTools.Constrain([ReadOnlyCapabilityCatalog.Version])).Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
        ModelToolProtocol.InputBudget(ModelToolMode.HostedClarification, ModelProviderIdentity.Claude, null)
            .Should().Be(ModelToolProtocol.MaximumInputUtf8Bytes);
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
    [InlineData(ModelProviderIdentity.Claude, true)]
    [InlineData(ModelProviderIdentity.Copilot, false)]
    [InlineData(ModelProviderIdentity.Ollama, false)]
    public void Requests_are_held_to_their_exact_provider_and_mode_input_budget(ModelProviderIdentity provider, bool larger)
    {
        var provenance = Hosted(provider);
        var context = ConversationContext(provenance);
        ModelToolProtocol.CreateRequest(provenance, null, context, [], 1).Budget.InputUtf8Bytes
            .Should().Be(larger ? ModelToolProtocol.ClaudeConversationInputUtf8Bytes : ModelToolProtocol.MaximumInputUtf8Bytes);
        var beyondShared = () => ModelToolProtocol.CreateRequest(provenance, null, context, [], 1,
            new(ModelToolProtocol.MaximumInputUtf8Bytes + 1, ModelToolProtocol.MaximumOutputUtf8Bytes));
        if (larger) { beyondShared.Should().NotThrow(); }
        else { beyondShared.Should().Throw<InvalidDataException>().WithMessage("*exact turn constraints*"); }
        var restricted = ConversationContext(provenance, new(2, [ScreenTools.Capture], 1, 2, 16000, 2000, 1000));
        ModelToolProtocol.CreateRequest(provenance, null, restricted, [], 1).Budget.InputUtf8Bytes
            .Should().Be(larger ? ModelToolProtocol.ClaudeConversationInputUtf8Bytes : 16000);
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
