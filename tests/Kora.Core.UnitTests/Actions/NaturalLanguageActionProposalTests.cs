using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Actions;

namespace Kora.Core.UnitTests.Actions;

public sealed class NaturalLanguageActionProposalTests
{
    [Theory]
    [InlineData("none", null, null, 0)]
    [InlineData("ambiguous", null, null, 0.8)]
    [InlineData("clear", "presentation.find", "find next match", 1)]
    public void Exact_schema_preserves_data_without_executing_it(string match, string? action, string? alias, double confidence)
    {
        var value = NaturalLanguageActionProposal.Parse(JsonSerializer.Serialize(new { match, action, alias, confidence }));
        value.Match.ToString().Should().BeEquivalentTo(match);
        value.ActionId.Should().Be(action);
        value.Alias.Should().Be(alias);
        value.Confidence.Should().Be(confidence);
    }

    [Theory]
    [InlineData("")]
    [InlineData("```json\n{}\n```")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"match\":\"none\",\"action\":null,\"alias\":null,\"confidence\":0,\"extra\":0}")]
    [InlineData("{\"match\":\"none\",\"action\":null,\"alias\":null,\"confidence\":0,\"match\":\"clear\"}")]
    [InlineData("{\"match\":0,\"action\":null,\"alias\":null,\"confidence\":0}")]
    [InlineData("{\"match\":\"NONE\",\"action\":null,\"alias\":null,\"confidence\":0}")]
    [InlineData("{\"match\":\"none\",\"action\":null,\"alias\":null,\"confidence\":\"1\"}")]
    [InlineData("{\"match\":\"none\",\"action\":null,\"alias\":null,\"confidence\":1e999}")]
    [InlineData("{\"match\":\"none\",\"action\":null,\"alias\":null,\"confidence\":-0.1}")]
    [InlineData("{\"match\":\"none\",\"action\":null,\"alias\":null,\"confidence\":1.1}")]
    [InlineData("{\"match\":\"none\",\"action\":\"id\",\"alias\":null,\"confidence\":0}")]
    [InlineData("{\"match\":\"ambiguous\",\"action\":null,\"alias\":\"command\",\"confidence\":0}")]
    [InlineData("{\"match\":\"clear\",\"action\":null,\"alias\":\"command\",\"confidence\":1}")]
    [InlineData("{\"match\":\"clear\",\"action\":\"id\",\"alias\":null,\"confidence\":1}")]
    [InlineData("{\"match\":\"clear\",\"action\":\" \",\"alias\":\"command\",\"confidence\":1}")]
    [InlineData("{\"match\":\"clear\",\"action\":\"id\",\"alias\":\" \",\"confidence\":1}")]
    [InlineData("{\"match\":\"clear\",\"action\":\"id\\n\",\"alias\":\"command\",\"confidence\":1}")]
    [InlineData("{\"match\":\"clear\",\"action\":\"id\",\"alias\":\"command\\u0000\",\"confidence\":1}")]
    [InlineData("{\"nested\":{\"nested\":{\"nested\":0}}}")]
    public void Untrusted_malformed_output_never_becomes_a_proposal(string text)
    {
        var parse = () => NaturalLanguageActionProposal.Parse(text);
        parse.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Utf8_output_bound_is_not_a_character_limit()
    {
        var parse = () => NaturalLanguageActionProposal.Parse(new string('\u00e9', 2049));
        parse.Should().Throw<InvalidDataException>().WithMessage("*output bound*");
    }
}
