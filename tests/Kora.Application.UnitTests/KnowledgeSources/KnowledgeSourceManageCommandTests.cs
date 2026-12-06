using System.Reflection;
using AwesomeAssertions;
using Kora.Application.KnowledgeSources;
using Kora.Core.Commands;

namespace Kora.Application.UnitTests.KnowledgeSources;

public sealed class KnowledgeSourceManageCommandTests
{
    [Theory]
    [InlineData("source turn off \"Team\"", "disable", "Team")]
    [InlineData("Nova, SOURCE REMOVE \"Team notes\"", "remove", "Team notes")]
    [InlineData("source manage confirm", "confirm", "")]
    [InlineData("Nova: source manage cancel", "cancel", "")]
    public void ExactCommandsPreserveTheNamedTarget(string input, string operation, string name)
    {
        var command = KnowledgeSourceManageCommand.Parse(input, "Nova")!;
        command.Invalid.Should().BeFalse();
        command.Operation.Should().Be(operation);
        command.Name.Should().Be(name);
    }

    [Theory]
    [InlineData("source turn off")]
    [InlineData("source remove")]
    [InlineData("source remove Team")]
    [InlineData("source turn off \"\"")]
    [InlineData("source remove \" \"")]
    [InlineData("source remove \"bad\nname\"")]
    [InlineData("source remove \"Team\" extra")]
    [InlineData("source remove \"Team\" \"Other\"")]
    [InlineData("source manage")]
    [InlineData("source manage yes")]
    [InlineData("source manage confirm extra")]
    [InlineData("source manage cancel\n")]
    [InlineData("source remove \"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\"")]
    public void MalformedManagementIsReservedWithoutRepairOrFallback(string input) =>
        KnowledgeSourceManageCommand.Parse(input, "Kora")!.Invalid.Should().BeTrue();

    [Fact]
    public void ManagementIsDisjointFromTheCompleteCurrentFixedAndDiscoveryInventories()
    {
        var assemblies = new[] { typeof(SessionCommand).Assembly, typeof(KnowledgeSourceManageCommand).Assembly };
        var phrases = assemblies.SelectMany(assembly => assembly.GetTypes())
            .Where(type => type != typeof(KnowledgeSourceManageCommand))
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property.Name is "FixedPhrases" or "DiscoveryPhrases"
                && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property.GetValue(null)!)
            .Concat(["source capture limits", "answer using source", "session source open",
                "session retention policy review archive 30 delete 90", "session retention policy confirm", "session retention policy cancel"])
            .Distinct(StringComparer.Ordinal).ToArray();
        phrases.Should().Contain("search file").And.Contain("search folder").And.Contain("session retention policy confirm")
            .And.Contain("skill confirm invocation").And.Contain("grant history read")
            .And.Contain("review source link").And.Contain("open linked source").And.Contain("find source excerpts");
        foreach (var phrase in phrases)
        {
            KnowledgeSourceManageCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            KnowledgeSourceManageCommand.Parse("Kora, " + phrase, "Kora").Should().BeNull(phrase);
            foreach (var fresh in KnowledgeSourceManageCommand.DiscoveryPhrases)
            {
                phrase.StartsWith(fresh, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                fresh.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
        foreach (var phrase in new[] { "yes", "source link Team", "source unlink", "source open Team" })
        { KnowledgeSourceManageCommand.Parse(phrase, "Kora").Should().BeNull(); }
    }
}
