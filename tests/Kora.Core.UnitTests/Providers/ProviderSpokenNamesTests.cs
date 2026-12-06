using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Testing;

namespace Kora.Core.UnitTests.Providers;

public sealed class ProviderSpokenNamesTests
{
    private static ProviderCatalogueModel Model(string id, string label) =>
        new(new(id), label, ModelProviderSelection.OllamaCandidate, [new(new("fixed"), "Fixed", true)], [new(new("fixed"), "Fixed", true)],
            TestModelBindings.For(id));

    private static readonly ProviderCatalogueModel[] Models =
    [
        Model("claude-sonnet-5-5", "Claude Sonnet 5.5"), Model("claude-sonnet-5", "Claude Sonnet 5"),
        Model("claude-opus-5", "Claude Opus 5"), Model("gpt-5", "GPT-5"), Model("gpt-5-mini", "GPT-5 mini"),
    ];

    [Theory]
    [InlineData("Sonnet five point five", "claude-sonnet-5-5")]
    [InlineData("claude sonnet 5.5", "claude-sonnet-5-5")]
    [InlineData("SONNET 5 DOT 5", "claude-sonnet-5-5")]
    [InlineData("opus", "claude-opus-5")]
    [InlineData("gpt five", "gpt-5")]
    [InlineData("claude-opus-5", "claude-opus-5")]
    public void ExactOrUniquePrefixMatchesNameOneModel(string spoken, string expected) =>
        ProviderSpokenNames.MatchModels(spoken, Models).Should().ContainSingle().Which.Id.Value.Should().Be(expected);

    [Theory]
    [InlineData("sonnet", 2)]
    [InlineData("gpt", 2)]
    [InlineData("claude", 3)]
    [InlineData("gemini", 0)]
    [InlineData("  ...  ", 0)]
    public void AmbiguousAndUnknownNamesAreNeverGuessed(string spoken, int count) =>
        ProviderSpokenNames.MatchModels(spoken, Models).Should().HaveCount(count);

    [Fact]
    public void OptionsMatchLabelsOrIds()
    {
        ProviderProfileOption[] options = [new(new("low"), "Low", false), new(new("xhigh"), "Extra high", false), new(new("high"), "High", false)];

        ProviderSpokenNames.MatchOptions("high", options).Should().ContainSingle().Which.Id.Value.Should().Be("high");
        ProviderSpokenNames.MatchOptions("extra high", options).Should().ContainSingle().Which.Id.Value.Should().Be("xhigh");
        ProviderSpokenNames.MatchOptions("medium", options).Should().BeEmpty();
    }

    [Theory]
    [InlineData("long", "long_context")]
    [InlineData("1M", "long_context")]
    [InlineData("default", "default")]
    [InlineData("272K", "default")]
    public void ContextTiersMatchTheirSizeLabelOrTierName(string spoken, string expected)
    {
        ProviderProfileOption[] tiers = [new(new("default"), "272K", false, 272_000), new(new("long_context"), "1M", false, 1_000_000)];

        ProviderSpokenNames.MatchOptions(spoken, tiers).Should().ContainSingle().Which.Id.Value.Should().Be(expected);
    }

    [Fact]
    public void ANameMadeOnlyOfVendorWordsStillMatchesExactly() =>
        ProviderSpokenNames.MatchModels("Codex", [Model("codex", "Codex")]).Should().ContainSingle();

    [Theory]
    [InlineData("point five", "point 5")]
    [InlineData("five point", "5 point")]
    [InlineData("sonnet point five", "sonnet point 5")]
    [InlineData("five point x", "5 point x")]
    [InlineData("twenty one", "20 1")]
    public void SpokenNumbersBecomeDigitsOnlyBetweenDigits(string spoken, string expected) =>
        string.Join(' ', ProviderSpokenNames.Tokens(spoken)).Should().Be(expected);
}
