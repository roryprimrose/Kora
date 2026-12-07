using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Commands;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.Configuration;

public sealed class SpeechTextCommandTests
{
    [Fact]
    public void Every_recognizer_phrase_is_an_exact_command_with_current_name_parity()
    {
        foreach (var phrase in SpeechTextCommand.FixedPhrases)
        {
            var command = SpeechTextCommand.Parse(phrase, "Nova");
            command.Should().NotBeNull();
            command!.Operation.Should().NotBe(AppearanceCommandOperation.Clarify);
            SpeechTextCommand.Parse("Nova, " + phrase, "Nova").Should().Be(command);
        }
    }

    [Theory]
    [InlineData("list speech text settings", AppearanceCommandOperation.List, null)]
    [InlineData("get settings.responses.presentation.speech-text", AppearanceCommandOperation.Get, null)]
    [InlineData("status settings.responses.presentation.speech-text", AppearanceCommandOperation.Get, null)]
    [InlineData("reset settings.responses.presentation.speech-text", AppearanceCommandOperation.Reset, null)]
    [InlineData("set settings.responses.presentation.speech-text to Off", AppearanceCommandOperation.Set, SpeechTextMode.Off)]
    [InlineData("set settings.responses.presentation.speech-text to CurrentUtterance", AppearanceCommandOperation.Set, SpeechTextMode.CurrentUtterance)]
    [InlineData("set settings.responses.presentation.speech-text to CurrentSentence", AppearanceCommandOperation.Set, SpeechTextMode.CurrentSentence)]
    public void Exact_current_name_and_bare_commands_share_one_contract(string input, AppearanceCommandOperation operation, SpeechTextMode? value)
    {
        foreach (var text in new[] { input, "Nova, " + input, "nova " + input.ToUpperInvariant() })
        {
            SpeechTextCommand.Parse(text, "Nova").Should().Be(new SpeechTextCommand(operation, value));
        }
        SpeechTextCommand.Parse("Kora, " + input, "Nova").Should().Be(new SpeechTextCommand(operation, value));
        SpeechTextCommand.Parse("Aria, " + input, "Nova").Should().BeNull();
        SpeechTextCommand.FixedPhrases.Should().Contain(input);
    }

    [Theory]
    [InlineData("set settings.responses.presentation.speech-text to current sentence")]
    [InlineData("set settings.responses.presentation.speech-text to 1")]
    [InlineData("set settings.responses.presentation.speech-text to Off trailing")]
    [InlineData("list speech text")]
    [InlineData("get settings.responses.presentation.speech-text.extra")]
    [InlineData("reset settings.responses.presentation.speech-text\n")]
    public void Unsupported_or_malformed_commands_clarify_without_widening(string input)
    {
        SpeechTextCommand.Parse(input, "Nova")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
    }

    [Fact]
    public void Limits_and_unrelated_commands_are_not_reinterpreted()
    {
        SpeechTextCommand.Parse("get settings.responses.presentation.speech-text " + new string('a', 1024), "Nova")!.Error.Should().Contain("byte limit");
        SpeechTextCommand.Parse("Kora", "Kora").Should().BeNull();
        SpeechTextCommand.Parse("Korax, get settings.responses.presentation.speech-text", "Kora").Should().BeNull();
        SpeechTextCommand.Parse("show speech text", "Kora")!.Value.Should().Be(SpeechTextMode.CurrentUtterance);
        SpeechTextCommand.Parse("list speech text settings", "Kora")!.Error.Should().BeNull();
    }
}
