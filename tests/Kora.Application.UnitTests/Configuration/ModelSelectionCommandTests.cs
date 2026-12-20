using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Configuration;

public sealed class ModelSelectionCommandTests
{
    [Theory]
    [InlineData("which")]
    [InlineData("what")]
    public void SessionInspectionAliasesKeepLegacyCommandMeaning(string prefix)
    {
        ModelSelectionCommand.Parse(prefix + " model is this session using", "Kora").Should()
            .Be(ModelSelectionCommand.Parse(prefix + " model is this chat using", "Kora"));
    }
    [Theory]
    [InlineData("what AI services can I use?", ModelSelectionQuery.Services, null)]
    [InlineData("Kora, what Claude models are available?", ModelSelectionQuery.Models, ProviderService.Claude)]
    [InlineData("Kora which models can I use with GitHub Copilot", ModelSelectionQuery.Models, ProviderService.Copilot)]
    [InlineData("which ollama models are available", ModelSelectionQuery.Models, ProviderService.Local)]
    [InlineData("what models can I use with on device", ModelSelectionQuery.Models, ProviderService.Local)]
    [InlineData("More Copilot models.", ModelSelectionQuery.MoreModels, ProviderService.Copilot)]
    [InlineData("Which model is this chat using?", ModelSelectionQuery.ChatModel, null)]
    [InlineData("what model is   this chat using", ModelSelectionQuery.ChatModel, null)]
    [InlineData("What's my default local model?", ModelSelectionQuery.DefaultModel, ProviderService.Local)]
    [InlineData("what is my default copilot model!", ModelSelectionQuery.DefaultModel, ProviderService.Copilot)]
    public void WholeUtterancesMapToOneReadOnlyQuery(string input, ModelSelectionQuery query, ProviderService? service)
    {
        var command = ModelSelectionCommand.Parse(input, "Kora");

        command.Should().Be(new ModelSelectionCommand(query, service));
    }

    [Theory]
    [InlineData("what Claude models are available and use one")]
    [InlineData("use Claude")]
    [InlineData("what Gemini models are available")]
    [InlineData("More Codex models.")]
    [InlineData("list settings.providers.models for Claude")]
    [InlineData("")]
    public void OtherInputIsLeftForOtherCommands(string input) => ModelSelectionCommand.Parse(input, "Kora").Should().BeNull();

    [Fact]
    public void EveryRecognizerPhraseParsesAndIsDistinct()
    {
        ModelSelectionCommand.FixedPhrases.Should().OnlyHaveUniqueItems();
        ModelSelectionCommand.FixedPhrases.Should().OnlyContain(phrase => ModelSelectionCommand.Parse(phrase, "Kora") != null);
    }
}
