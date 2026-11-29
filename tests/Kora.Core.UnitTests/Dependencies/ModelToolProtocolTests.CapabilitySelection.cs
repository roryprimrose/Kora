using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Dependencies;

public sealed partial class ModelToolProtocolTests
{
    [Theory]
    [InlineData("unknown", 1)]
    [InlineData("ask_user", 1)]
    [InlineData("settings.get", 0)]
    public void Version_two_constraints_reject_unknown_question_or_uncallable_selections(string id, int calls)
    {
        var create = () => new ModelTurnConstraints(2, [id], calls, 1, 16000, 2000, 1000);
        create.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(ModelToolMode.LocalWebPage)]
    [InlineData(ModelToolMode.McpReadOnly)]
    [InlineData(ModelToolMode.HostedClarification)]
    [InlineData(ModelToolMode.ReadOnly)]
    public void Version_two_constraints_cannot_advertise_settings_in_another_mode(ModelToolMode mode)
    {
        var constraints = new ModelTurnConstraints(2, ["settings.get"], 1, 2, 16000, 2000, 1000);
        var substitute = () => constraints.GetTools(mode);
        substitute.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Explicit_empty_version_two_selection_preserves_the_tool_free_zero_call_contract()
    {
        var empty = new ModelTurnConstraints(2, [], 0, 1, 16000, 2000, 1000);
        empty.GetTools(ModelToolMode.None).Should().BeEmpty();
        empty.GetTools(ModelToolMode.ReadOnly).Should().BeEmpty();
        var calling = new ModelTurnConstraints(2, [], 1, 2, 16000, 2000, 1000);
        var widening = () => calling.GetTools(ModelToolMode.None);
        widening.Should().Throw<InvalidDataException>();
        var scoped = new ModelTurnConstraints(2, [SettingsDiscoveryTools.Get], 1, 2, 16000, 2000, 1000);
        scoped.GetTools(ModelToolMode.SettingsDiscovery).Single().Id.Should().Be(SettingsDiscoveryTools.Get);
    }

    [Fact]
    public void Version_two_constraints_restrict_the_conversation_screen_tools_but_version_one_cannot_name_them()
    {
        var screen = ScreenTools.Descriptors.Select(tool => tool.Id).ToArray();
        var restricted = new ModelTurnConstraints(2, [.. screen], 1, 2, 16000, 2000, 1000);
        restricted.GetTools(ModelToolMode.InteractiveConversation).Select(tool => tool.Id).Should().Equal(screen);
        restricted.Invoking(value => value.GetTools(ModelToolMode.ReadOnly)).Should().Throw<InvalidDataException>();
        var legacy = () => new ModelTurnConstraints(1, [ScreenTools.Capture], 1, 2, 16000, 2000, 1000);
        legacy.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Version_two_selection_admits_every_distinct_kora_tool_except_the_question_tool()
    {
        var selectable = Kora.Core.Mcp.KoraMcpCatalog.ToolIds
            .Where(id => !string.Equals(id, ModelToolProtocol.AskUserToolName, StringComparison.Ordinal)).ToArray();
        new ModelTurnConstraints(2, [.. selectable], 1, 2, 16000, 2000, 1000).ToolIds.Should().Equal(selectable);
        var oversized = () => new ModelTurnConstraints(2, [.. selectable, selectable[0]], 1, 2, 16000, 2000, 1000);
        oversized.Should().Throw<InvalidDataException>();
    }
}
