using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Commands;
using Kora.Core.Context;
using System.Reflection;

namespace Kora.Application.UnitTests.Configuration;

public sealed class AttachmentCataloguePreparationCommandTests
{
    private const string Id = "12345678-abcd-1234-abcd-123456789abc";

    [Theory]
    [InlineData("Nova, prepare attachment catalogue selected", true)]
    [InlineData("prepare attachment catalogue SELECTED", true)]
    [InlineData("prepare attachment catalogue selected extra", false)]
    public void SelectedPreparationCarriesNoInventedId(string text, bool selected)
    {
        var result = AttachmentCataloguePreparationCommand.Parse(text, "Nova")!;
        result.UseSelectedTarget.Should().Be(selected);
        result.SessionId.Should().BeNull();
        result.IsSearch.Should().BeFalse();
    }

    [Theory]
    [InlineData("search attachment catalogue", "search", false)]
    [InlineData("Kora, SEARCH ATTACHMENT CATALOGUE", "Kora", true)]
    [InlineData("search attachment catalogue, search attachment catalogue", "search attachment catalogue", true)]
    public void SearchIsExactAndCarriesNoSessionOrFilter(string phrase, string name, bool activated)
    {
        var result = AttachmentCataloguePreparationCommand.Parse(phrase, name)!;
        result.IsSearch.Should().BeTrue();
        result.IsActivated.Should().Be(activated);
        result.SessionId.Should().BeNull();
        result.IsHelp.Should().BeFalse();
    }

    [Theory]
    [InlineData("search attachment catalogue extra")]
    [InlineData("search attachment catalogue\n")]
    [InlineData("search  attachment catalogue")]
    [InlineData("search\tattachment catalogue")]
    [InlineData("search attachment catalogue\u202e")]
    public void MalformedSearchIsReservedButNeverRuns(string phrase)
    {
        var result = AttachmentCataloguePreparationCommand.Parse(phrase, "Kora")!;
        result.IsSearch.Should().BeFalse();
        result.SessionId.Should().BeNull();
        result.IsHelp.Should().BeFalse();
    }

    [Fact]
    public void CatalogueSearchIsDisjointFromEveryFixedPhraseSetAndDynamicModelFileAndFindParser()
    {
        const string phrase = "search attachment catalogue";
        var assemblies = new[] { typeof(ModelChangeCommand).Assembly, typeof(AttachmentCataloguePreparationCommand).Assembly };
        var fixedSets = assemblies.SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Static))
            .Where(property => string.Equals(property.Name, "FixedPhrases", StringComparison.Ordinal))
            .Select(property => (IEnumerable<string>)property.GetValue(null)!);
        fixedSets.Should().NotBeEmpty();
        fixedSets.SelectMany(set => set).Should().NotContain(text => string.Equals(text, phrase, StringComparison.OrdinalIgnoreCase));
        foreach (var text in new[] { phrase, "Kora, " + phrase })
        {
            ModelChangeCommand.Parse(text, "Kora").Should().BeNull();
            ModelSelectionCommand.Parse(text, "Kora").Should().BeNull();
            ModelPinCommand.Parse(text, "Kora").Should().BeNull();
            FileAccessSpokenReply.Parse(text, "Kora").Should().BeNull();
            LiteralFindVoiceCommand.Parse(text, "Kora").Should().BeNull();
            SpeechInputCommand.Parse(text, "Kora").Should().BeNull();
        }
        foreach (var text in LiteralFindVoiceCommand.FixedPhrases.Concat(SpeechInputCommand.FixedPhrases)
            .Append("find text needle").Append("review settings.speech-audio.input.components install exact-component"))
        { AttachmentCataloguePreparationCommand.Parse(text, "Kora").Should().BeNull(); }
        foreach (var text in new[] { "Read skill source find text needle", "Cancel reading skill source settings.speech-audio.input.components components" })
        {
            LiteralFindVoiceCommand.Parse(text, "Kora").Should().BeNull();
            SpeechInputCommand.Parse(text, "Kora").Should().BeNull();
        }
    }

    [Theory]
    [InlineData("", "Kora", false)]
    [InlineData("Kora, ", "Kora", true)]
    [InlineData("Nova Prime: ", "Nova Prime", true)]
    [InlineData("界, ", "界", true)]
    [InlineData("", "prepare", false)]
    [InlineData("", "prepare attachment", false)]
    [InlineData("", "attachment", false)]
    public void CanonicalPreparationIsExactAndNeverCarriesAuthority(string prefix, string name, bool activated)
    {
        var result = AttachmentCataloguePreparationCommand.Parse(prefix + "prepare attachment catalogue " + Id, name)!;
        result.SessionId.Should().Be(Guid.Parse(Id));
        result.IsHelp.Should().BeFalse();
        result.IsActivated.Should().Be(activated);
        AttachmentCataloguePreparationCommand.DiscoveryPhrases.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("attachment catalogue help", "attachment")]
    [InlineData("attachment catalogue help", "attachment catalogue")]
    [InlineData("attachment catalogue, attachment catalogue help", "attachment catalogue")]
    [InlineData("Kora, ATTACHMENT CATALOGUE HELP", "Kora")]
    public void HelpContainsNoTarget(string text, string name)
    {
        var result = AttachmentCataloguePreparationCommand.Parse(text, name)!;
        result.IsHelp.Should().BeTrue();
        result.SessionId.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("current")]
    [InlineData("latest")]
    [InlineData("all")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("12345678-ABCD-1234-abcd-123456789abc")]
    [InlineData("{12345678-abcd-1234-abcd-123456789abc}")]
    [InlineData("12345678abcd1234abcd123456789abc")]
    [InlineData("12345678-abcd-1234-abcd-123456789abc extra")]
    [InlineData("12345678-abcd-1234-abcd-123456789abc\n")]
    [InlineData("12345678-abcd-1234-abcd-123456789abc\u202e")]
    [InlineData("１２３４５６７８-abcd-1234-abcd-123456789abc")]
    [InlineData("\"12345678-abcd-1234-abcd-123456789abc\"")]
    public void MalformedTargetIsReservedWithoutRepair(string target)
    {
        var result = AttachmentCataloguePreparationCommand.Parse("prepare attachment catalogue " + target, "Kora")!;
        result.Should().NotBeNull();
        result.SessionId.Should().BeNull();
        result.IsHelp.Should().BeFalse();
    }

    [Theory]
    [InlineData("prepare attachment")]
    [InlineData("prepare attachment catalogue")]
    [InlineData("prepare  attachment catalogue " + Id)]
    [InlineData("prepare\tattachment catalogue " + Id)]
    [InlineData("prepare\0attachment catalogue " + Id)]
    [InlineData("pre\u200bpare attachment catalogue " + Id)]
    [InlineData("prepare-attachment catalogue " + Id)]
    [InlineData("attachment_catalogue help")]
    [InlineData("attachment\u202ecatalogue help")]
    [InlineData("\u00a0prepare attachment catalogue " + Id)]
    [InlineData("prepare attachment catalogue  " + Id)]
    [InlineData("attachment catalogue search text")]
    [InlineData("attachment catalogue help extra")]
    [InlineData("attachment catalogue\nhelp")]
    public void MalformedFamilyDoesNotBecomeAQuestion(string text)
    {
        var result = AttachmentCataloguePreparationCommand.Parse(text, "Kora")!;
        result.SessionId.Should().BeNull();
        result.IsHelp.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("help")]
    [InlineData("prepare file search")]
    [InlineData("open all work")]
    [InlineData("Kora, tell me about attachments")]
    [InlineData("Nova, prepare attachment catalogue " + Id)]
    public void UnrelatedInputIsNotClaimed(string text) =>
        AttachmentCataloguePreparationCommand.Parse(text, "Kora").Should().BeNull();

    [Fact]
    public void EncodedInputIsBoundedBeforeAdmission()
    {
        var result = AttachmentCataloguePreparationCommand.Parse("prepare attachment catalogue " + new string('a', 300), "Kora")!;
        result.SessionId.Should().BeNull();
        result.IsHelp.Should().BeFalse();
    }
}
