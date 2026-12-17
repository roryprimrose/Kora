using AwesomeAssertions;

using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed partial class WorkspaceSurfaceCommandTests
{
    [Theory]
    [InlineData("conversation choice 1", 1)]
    [InlineData("Nova, conversation choice 25", 25)]
    [InlineData(" CONVERSATION CHOICE cancel ", null)]
    public void ConversationChoicesUseOnlyTheDisplayedNumberOrCancel(string text, int? number)
    {
        var parsed = WorkspaceSurfaceCommand.Parse(text, "Nova")!;
        parsed.Target.Should().Be(WorkspaceSurfaceTarget.NamedConversationChoice);
        parsed.ChoiceNumber.Should().Be(number);
        parsed.ConversationName.Should().BeNull();
    }

    [Theory]
    [InlineData("conversation choice")]
    [InlineData("conversation choice 0")]
    [InlineData("conversation choice 26")]
    [InlineData("conversation choice 01")]
    [InlineData("conversation choice +1")]
    [InlineData("conversation choice 1.0")]
    [InlineData("conversation choice 1 extra")]
    [InlineData("conversation choice cancel!")]
    [InlineData("conversation choice 1\n")]
    public void InvalidConversationChoiceCannotBecomeAnOrdinaryRequest(string text) =>
        WorkspaceSurfaceCommand.Parse(text, "Nova")!.Target.Should().Be(WorkspaceSurfaceTarget.Invalid);

    [Theory]
    [InlineData("open conversation \"Planning\"")]
    [InlineData("read conversation \"Planning\"")]
    [InlineData("Nova, OPEN CONVERSATION \"Planning\"")]
    public void LiteralNamedOpeningPreservesCaseAndDoesNotInferAnIdentity(string input)
    {
        var parsed = WorkspaceSurfaceCommand.Parse(input, "Nova")!;
        parsed.Target.Should().Be(WorkspaceSurfaceTarget.OpenNamedConversation);
        parsed.ConversationName!.Value.Should().Be("Planning");
        parsed.SessionPosition.Should().BeNull();
    }

    [Theory]
    [InlineData("open conversation")]
    [InlineData("read conversation ")]
    [InlineData("open conversation Planning")]
    [InlineData("open conversation \"\"")]
    [InlineData("open conversation \" Planning\"")]
    [InlineData("open conversation \"Planning\" extra")]
    [InlineData("open conversationX\"Planning\"")]
    [InlineData("open conversation \"a\"b\"")]
    [InlineData("open conversation \"e\u0301\"")]
    [InlineData("open conversation \"Planning\"\n")]
    public void ReservedNamedOpeningCannotFallThroughOrRepairInvalidNames(string input) =>
        WorkspaceSurfaceCommand.Parse(input, "Nova")!.Target.Should().Be(WorkspaceSurfaceTarget.Invalid);

    [Fact]
    public void NamedOpeningRejectsOversizeBeforeDomainValidation()
    {
        WorkspaceSurfaceCommand.Parse("open conversation \"" + new string('x', 500) + "\"", "Nova")!
            .Target.Should().Be(WorkspaceSurfaceTarget.Invalid);
        WorkspaceSurfaceCommand.Parse("open conversation \"" + new string('x', 121) + "\"", "Nova")!
            .Target.Should().Be(WorkspaceSurfaceTarget.Invalid);
    }

    [Theory]
    [InlineData("open all work", WorkspaceSurfaceTarget.AllWork)]
    [InlineData("open next request", WorkspaceSurfaceTarget.NextPendingRequest)]
    [InlineData("open compact conversation", WorkspaceSurfaceTarget.CompactConversation)]
    [InlineData("collapse conversation", WorkspaceSurfaceTarget.CompactConversation)]
    [InlineData("open sessions", WorkspaceSurfaceTarget.Sessions)]
    [InlineData("show sessions", WorkspaceSurfaceTarget.Sessions)]
    [InlineData("show me the current sessions", WorkspaceSurfaceTarget.Sessions)]
    [InlineData("expand conversation", WorkspaceSurfaceTarget.Sessions)]
    [InlineData("show me the detailed results", WorkspaceSurfaceTarget.Details)]
    [InlineData("show detailed results", WorkspaceSurfaceTarget.Details)]
    [InlineData("show details", WorkspaceSurfaceTarget.Details)]
    [InlineData("show answer context", WorkspaceSurfaceTarget.AnswerContext)]
    [InlineData("hide details", WorkspaceSurfaceTarget.HideDetails)]
    [InlineData("show session logs", WorkspaceSurfaceTarget.SessionLogs)]
    [InlineData("show session audit", WorkspaceSurfaceTarget.SessionAudit)]
    [InlineData("show me the audit history", WorkspaceSurfaceTarget.AuditHistory)]
    [InlineData("show audit history", WorkspaceSurfaceTarget.AuditHistory)]
    [InlineData("open audit", WorkspaceSurfaceTarget.AuditHistory)]
    [InlineData("show audit", WorkspaceSurfaceTarget.AuditHistory)]
    [InlineData("open logs", WorkspaceSurfaceTarget.LogsHistory)]
    [InlineData("show logs", WorkspaceSurfaceTarget.LogsHistory)]
    [InlineData("open activity history", WorkspaceSurfaceTarget.ActivityHistory)]
    [InlineData("show activity history", WorkspaceSurfaceTarget.ActivityHistory)]
    [InlineData("show today's denied actions", WorkspaceSurfaceTarget.TodaysDeniedActions)]
    [InlineData("show todays denied actions", WorkspaceSurfaceTarget.TodaysDeniedActions)]
    [InlineData("show denied actions today", WorkspaceSurfaceTarget.TodaysDeniedActions)]
    [InlineData("show recent diagnostics", WorkspaceSurfaceTarget.RecentDiagnostics)]
    [InlineData("show me the conversation history for this session", WorkspaceSurfaceTarget.ConversationHistory)]
    [InlineData("show conversation history for this session", WorkspaceSurfaceTarget.ConversationHistory)]
    [InlineData("show me the settings for the Kora presence", WorkspaceSurfaceTarget.PresenceSettings)]
    [InlineData("show presence settings", WorkspaceSurfaceTarget.PresenceSettings)]
    [InlineData("show me the MCP servers", WorkspaceSurfaceTarget.McpServers)]
    [InlineData("show MCP servers", WorkspaceSurfaceTarget.McpServers)]
    [InlineData("Is there an MCP server for WorkIQ?", WorkspaceSurfaceTarget.WorkIqMcp)]
    [InlineData("Is there an MCP server for WorkIQ", WorkspaceSurfaceTarget.WorkIqMcp)]
    public void ExactRoutesAreTypedAndCurrentNameQualified(string phrase, WorkspaceSurfaceTarget target)
    {
        WorkspaceSurfaceCommand.Parse(phrase, "Nova Prime")!.Target.Should().Be(target);
        WorkspaceSurfaceCommand.Parse(" Nova Prime, " + phrase.ToUpperInvariant() + " ", "Nova Prime")!.Target.Should().Be(target);
        WorkspaceSurfaceCommand.Parse("Kora, " + phrase, "Nova Prime")!.Target.Should().Be(target);
        WorkspaceSurfaceCommand.Parse("Aria, " + phrase, "Nova Prime").Should().BeNull();
        WorkspaceSurfaceCommand.Parse(phrase, "Open")!.Target.Should().Be(target);
        new BuiltInCommandRouter(new()).Match(phrase, "Nova Prime").IsMatch.Should().BeFalse();
        WorkspaceSurfaceCommand.FixedPhrases.Should().Contain(phrase);
    }

    [Theory]
    [InlineData("open all work selected")]
    [InlineData("show recent diagnostics for everyone")]
    [InlineData("show today's denied actions and approve them")]
    [InlineData("open all work!")]
    [InlineData("open all-work")]
    [InlineData("open\tall work")]
    [InlineData("open all work\n")]
    [InlineData("open saved conversation")]
    [InlineData("open saved conversation drafts")]
    [InlineData("open saved conversation drafts search \"private body\"")]
    [InlineData("open saved conversation drafts\0")]
    [InlineData("open compact")]
    [InlineData("open compact conversation selected")]
    [InlineData("open compact conversation; resume")]
    [InlineData("select the session")]
    [InlineData("select the third session and approve")]
    [InlineData("select the twenty-sixth session")]
    [InlineData("select the first session\n")]
    [InlineData("show sessions!")]
    [InlineData("open sessions extra")]
    [InlineData("show me the current sessions extra")]
    [InlineData("expand conversation extra")]
    [InlineData("collapse conversation extra")]
    [InlineData("show details extra")]
    [InlineData("show answer context extra")]
    [InlineData("show answer context!")]
    [InlineData("show answer context\n")]
    [InlineData("show detailed results!")]
    [InlineData("show me the detailed results extra")]
    [InlineData("hide details extra")]
    [InlineData("show session logs extra")]
    [InlineData("show session audit extra")]
    [InlineData("show me the audit history extra")]
    [InlineData("show audit history extra")]
    [InlineData("show me the conversation history for this session extra")]
    [InlineData("show conversation history for this session extra")]
    [InlineData("show me the settings for the Kora presence extra")]
    [InlineData("show presence settings extra")]
    [InlineData("show me the MCP servers extra")]
    [InlineData("show MCP servers extra")]
    [InlineData("Is there an MCP server for WorkIQ? extra")]
    [InlineData("Is there an MCP server for WorkIQ extra")]
    public void ReservedMalformedInputIsNotFreeForm(string phrase)
    {
        WorkspaceSurfaceCommand.Parse("Nova, " + phrase, "Nova")!.Target.Should().Be(WorkspaceSurfaceTarget.Invalid);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Nova")]
    [InlineData("open new request")]
    [InlineData("please open all work")]
    [InlineData("select the file")]
    public void UnownedInputRemainsOutsideNavigation(string input) =>
        WorkspaceSurfaceCommand.Parse(input, "Nova").Should().BeNull();

    [Fact]
    public void EveryOrdinalSelectsTheSameOneBasedPresentedPosition()
    {
        var phrases = WorkspaceSurfaceCommand.FixedPhrases
            .Where(phrase => phrase.StartsWith("select the ", StringComparison.Ordinal)).ToArray();
        phrases.Should().HaveCount(27);
        for (var index = 0; index < 25; index++)
        {
            var result = WorkspaceSurfaceCommand.Parse("Nova, " + phrases[index].ToUpperInvariant(), "Nova")!;
            result.Target.Should().Be(WorkspaceSurfaceTarget.SelectSession);
            result.SessionPosition.Should().Be(index + 1);
        }
        WorkspaceSurfaceCommand.Parse("select the top session", "Nova")!.SessionPosition.Should().Be(1);
        WorkspaceSurfaceCommand.Parse("select the last session", "Nova")!.SessionPosition
            .Should().Be(WorkspaceSurfaceCommand.LastSessionPosition);
        WorkspaceSurfaceCommand.Parse("select the last session\0", "Nova")!.Target.Should().Be(WorkspaceSurfaceTarget.Invalid);
        WorkspaceSurfaceCommand.Parse("select the\tthird session", "Nova")!.Target.Should().Be(WorkspaceSurfaceTarget.Invalid);
    }

    [Theory]
    [InlineData("All Work")]
    [InlineData("Compact Conversation")]
    public void AssistantNamesCannotStealNavigation(string name)
    {
        var action = () => new BuiltInCommandCatalog().GetCommands(name);
        action.Should().Throw<ArgumentException>().WithMessage("*conflicts*navigation*");
    }
}
