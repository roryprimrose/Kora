using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Configuration;

public sealed class ModelChangeCommandTests
{
    [Theory]
    [InlineData("Use Sonnet from Copilot for this request only", ProviderService.Copilot, "sonnet", null, null)]
    [InlineData("Kora, use Qwen with model default effort for this request only.", null, "qwen", "model default", null)]
    [InlineData("use Qwen from on-device with off effort and managed context for this request only", ProviderService.Local, "qwen", "off", "managed")]
    [InlineData("use Qwen with high for this request only", null, "qwen", "high", null)]
    [InlineData("use Qwen with high effort and large for this request only", null, "qwen", "high effort and large", null)]
    [InlineData("use Qwen from unknown for this request only", null, "qwen from unknown", null, null)]
    public void RequestOnlyPhrasesNeverBecomePersistentChanges(string text, ProviderService? service, string name, string? effort, string? context)
    {
        ModelChangeCommand.Parse(text, "Kora").Should().Be(
            new ModelChangeCommand(ModelChangeKind.RequestOnly, service, name, effort) { RequestContext = context });
    }

    [Theory]
    [InlineData("confirm request model", ModelChangeKind.RequestConfirm)]
    [InlineData("Kora, cancel request model", ModelChangeKind.RequestCancel)]
    public void RequestOnlyDecisionsAreSeparateFromModelSettingChanges(string text, ModelChangeKind kind) =>
        ModelChangeCommand.Parse(text, "Kora")!.Kind.Should().Be(kind);

    [Theory]
    [InlineData("use on-device for this session", "use on-device for this chat")]
    [InlineData("switch this session to claude", "switch this chat to claude")]
    [InlineData("use app defaults for this session", "use app defaults for this chat")]
    [InlineData("use the app default for this session", "use the app default for this chat")]
    [InlineData("use high effort for this session", "use high effort for this chat")]
    [InlineData("use the large context for this session", "use the large context for this chat")]
    [InlineData("use sonnet with high effort for this session", "use sonnet with high effort for this chat")]
    public void SessionAliasesKeepLegacyCommandMeaning(string current, string legacy)
    {
        var command = ModelChangeCommand.Parse(current, "Kora");
        command.Should().NotBeNull();
        command.Should().Be(ModelChangeCommand.Parse(legacy, "Kora"));
    }
    [Theory]
    [InlineData("Kora, use Copilot", ModelChangeKind.SessionService, ProviderService.Copilot, null, null)]
    [InlineData("use claude for this chat.", ModelChangeKind.SessionService, ProviderService.Claude, null, null)]
    [InlineData("switch this chat to on-device", ModelChangeKind.SessionService, ProviderService.Local, null, null)]
    [InlineData("Use Sonnet 5.5 for this chat", ModelChangeKind.SessionModel, null, "sonnet 5.5", null)]
    [InlineData("use sonnet 5.5 with high effort", ModelChangeKind.SessionModel, null, "sonnet 5.5", "high")]
    [InlineData("use gpt 5 with extra high effort for this chat", ModelChangeKind.SessionModel, null, "gpt 5", "extra high")]
    [InlineData("use high effort for this chat", ModelChangeKind.SessionEffort, null, null, "high")]
    [InlineData("use the 1m context for this chat", ModelChangeKind.SessionContext, null, null, "1m")]
    [InlineData("use the app default for this chat", ModelChangeKind.SessionReset, null, null, null)]
    [InlineData("Use app defaults for this chat", ModelChangeKind.SessionReset, null, null, null)]
    [InlineData("use Claude by default", ModelChangeKind.AppService, ProviderService.Claude, null, null)]
    [InlineData("make sonnet my default for claude", ModelChangeKind.AppModel, ProviderService.Claude, "sonnet", null)]
    [InlineData("confirm model change", ModelChangeKind.Confirm, null, null, null)]
    [InlineData("Kora, cancel model change", ModelChangeKind.Cancel, null, null, null)]
    [InlineData("Kora, review model suggestion", ModelChangeKind.ReviewSuggestion, null, null, null)]
    public void PhrasesMapToOneReviewedChange(string input, ModelChangeKind kind, ProviderService? service, string? name, string? option) =>
        ModelChangeCommand.Parse(input, "Kora").Should().Be(new ModelChangeCommand(kind, service, name, option));

    [Theory]
    [InlineData("Kora, number two", 2)]
    [InlineData("number 2", 2)]
    [InlineData("option six.", 6)]
    [InlineData("Option 12", 12)]
    public void NumberAnswersNameOneListedEntry(string input, int number) =>
        ModelChangeCommand.Parse(input, "Kora").Should().Be(new ModelChangeCommand(ModelChangeKind.ChooseListed, Number: number));

    [Theory]
    [InlineData("number 0")]
    [InlineData("number 100")]
    [InlineData("number two three")]
    [InlineData("option x")]
    [InlineData("numbers 2")]
    public void OtherNumberPhrasesAreNotListAnswers(string input) => ModelChangeCommand.Parse(input, "Kora").Should().BeNull();

    [Theory]
    [InlineData("use visual responses only")]
    [InlineData("use the clipboard")]
    [InlineData("use high effort")]
    [InlineData("use the 1m context")]
    [InlineData("make that my default")]
    [InlineData("make sonnet my default for gemini")]
    [InlineData("use gemini by default")]
    [InlineData("switch this chat to sonnet")]
    [InlineData("what Claude models are available")]
    [InlineData("use ")]
    public void OtherInputIsLeftForOtherCommands(string input) => ModelChangeCommand.Parse(input, "Kora").Should().BeNull();

    [Fact]
    public void OversizedOrControlInputIsNotAPhrase()
    {
        ModelChangeCommand.Parse("use " + new string('a', 300) + " for this chat", "Kora").Should().BeNull();
        ModelChangeCommand.Parse("use claude\u0007", "Kora").Should().BeNull();
    }

    [Fact]
    public void EveryRecognizerPhraseParsesAndIsDistinct()
    {
        ModelChangeCommand.FixedPhrases.Should().OnlyHaveUniqueItems();
        ModelChangeCommand.FixedPhrases.Should().OnlyContain(phrase => ModelChangeCommand.Parse(phrase, "Kora") != null);
    }
}
