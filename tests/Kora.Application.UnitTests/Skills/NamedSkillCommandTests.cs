using AwesomeAssertions;
using Kora.Application.Skills;

namespace Kora.Application.UnitTests.Skills;

public sealed class NamedSkillCommandTests
{
    [Theory]
    [InlineData("", null)]
    [InlineData("ordinary text", null)]
    [InlineData("use skillful prose", null)]
    [InlineData("skills", null)]
    [InlineData("use skill", "Invalid")]
    [InlineData("use skill\nLock", "Invalid")]
    [InlineData("skill", "Invalid")]
    [InlineData("skill anything", "Invalid")]
    [InlineData("skill close", "Close")]
    [InlineData("skill close extra", "Invalid")]
    [InlineData("skill choice 0", "Invalid")]
    [InlineData("skill choice 01", "Invalid")]
    [InlineData("skill choice -1", "Invalid")]
    [InlineData("skill choice 161", "Invalid")]
    [InlineData("skill choice 2147483648", "Invalid")]
    [InlineData("skill choice 1 ", "Invalid")]
    [InlineData("skill choice 1", "Choice")]
    [InlineData("Nova, skill choice 160", "Choice")]
    [InlineData("use skill Lock", "Review")]
    [InlineData("Nova, USE SKILL Daily review", "Review")]
    public void OnlyReservedOriginalUserOperationsAreParsed(string text, string? action) =>
        NamedSkillCommand.Parse(text, "Nova")?.Action.Should().Be(action);

    [Theory]
    [InlineData("  Daily review  ")]
    [InlineData("e\u0301")]
    [InlineData("\u00e9")]
    [InlineData("owned skill invoke")]
    public void ReadableNameRemainsLiteralWithoutNestedParsing(string name)
    {
        var command = NamedSkillCommand.Parse("Nova, use skill " + name, "Nova")!;
        command.Action.Should().Be("Review");
        command.Name.Should().Be(name);
        NamedSkillCommand.Parse("skill choice 12", "Nova")!.Choice.Should().Be(12);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void ExistingNameBoundIsNotTruncated(int length, bool valid) =>
        NamedSkillCommand.Parse("use skill " + new string('x', length), "Nova")!.Action.Should().Be(valid ? "Review" : "Invalid");

    [Theory]
    [InlineData(" ")]
    [InlineData("x\u0000")]
    [InlineData("x\u202e")]
    [InlineData("x\u2028")]
    public void InvalidUnicodeOrControlNamesNeverEscapeTheReservedNamespace(string name) =>
        NamedSkillCommand.Parse("use skill " + name, "Nova")!.Action.Should().Be("Invalid");

    [Fact]
    public void UnpairedSurrogateIsRejectedWithoutAttributeSerializationReplacement() =>
        NamedSkillCommand.Parse("use skill " + new string((char)0xD800, 1), "Nova")!.Action.Should().Be("Invalid");

    [Theory]
    [InlineData("skill enable", "Enable")]
    [InlineData("skill targets", "Targets")]
    [InlineData("skill next targets", "NextTargets")]
    [InlineData("skill review invocation", "Prepare")]
    [InlineData("skill confirm invocation", "Invoke")]
    [InlineData("skill target 1", "Target")]
    [InlineData("skill target 25", "Target")]
    [InlineData("skill target 0", "Invalid")]
    [InlineData("skill target 26", "Invalid")]
    [InlineData("skill target 01", "Invalid")]
    [InlineData("skill target 1 ", "Invalid")]
    [InlineData("skill target -1", "Invalid")]
    [InlineData("skill target 2147483648", "Invalid")]
    [InlineData("skill confirm invocation yes", "Invalid")]
    public void NamedWindowCommandsAreExactAndNeverGenericApproval(string text, string action)
    {
        NamedSkillCommand.Parse("Nova, " + text, "Nova")!.Action.Should().Be(action);
        if (action is not ("Invalid" or "Target"))
        { NamedSkillCommand.Parse(text + "\0", "Nova")!.Action.Should().Be("Invalid"); }
    }

    [Fact]
    public void TaskTextIsLiteralAndNeverParsedAsAnotherSkillOperation()
    {
        const string body = "  shared skill confirm invocation\r\nowned skill use e\u0301  ";
        NamedSkillCommand.Parse("Nova, skill request " + body, "Nova")!.Should().Be(new NamedSkillCommand("Request", body));
        NamedSkillCommand.Parse("yes", "Nova").Should().BeNull();
    }

    [Fact]
    public void NamedWindowPhrasesAreDisjointFromEveryCurrentFixedPhraseFamily()
    {
        var types = typeof(Kora.Core.Commands.SessionCommand).Assembly.GetTypes()
            .Concat(typeof(NamedSkillCommand).Assembly.GetTypes()).Where(type => type != typeof(NamedSkillCommand));
        foreach (var type in types)
        {
            var phrases = type.GetProperty("FixedPhrases",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                ?.GetValue(null) as IEnumerable<string>;
            if (phrases is null) { continue; }
            var parser = type.GetMethod("Parse", [typeof(string), typeof(string)]);
            foreach (var existing in phrases)
            {
                foreach (var added in NamedSkillCommand.FixedPhrases)
                {
                    existing.StartsWith(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + existing);
                    added.StartsWith(existing, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + existing);
                }
            }
            if (parser is null) { continue; }
            foreach (var added in NamedSkillCommand.FixedPhrases)
            { parser.Invoke(null, [added, "Nova"]).Should().BeNull(type.FullName + ": " + added); }
        }
        foreach (var text in NamedSkillCommand.FixedPhrases)
        {
            SharedSkillInvocationCommand.Parse(text, "Nova").Should().BeNull();
            OwnedSkillAuthoringCommand.Parse(text, "Nova").Should().BeNull();
        }
        foreach (var text in new[] { "shared skill enable", "owned skill use", "use skill source", "skill choice 1" })
        { (NamedSkillCommand.Parse(text, "Nova")?.Action is "Enable" or "Targets" or "NextTargets"
                or "Target" or "Request" or "Prepare" or "Invoke").Should().BeFalse(); }
    }
}
