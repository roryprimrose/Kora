using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Commands;
using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.Configuration;

public sealed class PlaybackVolumeCommandTests
{
    [Theory]
    [InlineData("list volume settings", AppearanceCommandOperation.List, null)]
    [InlineData("get settings.speech-audio.output.playback-volume", AppearanceCommandOperation.Get, null)]
    [InlineData("status settings.speech-audio.output.playback-volume", AppearanceCommandOperation.Get, null)]
    [InlineData("RESET settings.speech-audio.output.playback-volume", AppearanceCommandOperation.Reset, null)]
    [InlineData("Nova, set settings.speech-audio.output.playback-volume to 0", AppearanceCommandOperation.Set, "0")]
    [InlineData("Nova set settings.speech-audio.output.playback-volume to 100", AppearanceCommandOperation.Set, "100")]
    public void Exact_current_prefix_and_complete_grammar_have_typed_activated_parity(string text,
        AppearanceCommandOperation operation, string? value)
    {
        var command = PlaybackVolumeCommand.Parse(text, "Nova");
        command!.Operation.Should().Be(operation);
        command.Value.Should().Be(value);
        PlaybackVolumeCommand.FixedPhrases.Should().HaveCount(6);
    }

    [Theory]
    [InlineData("get settings.speech-audio.output.playback-volume extra")]
    [InlineData("status settings.speech-audio.output.playback-volume extra")]
    [InlineData("reset settings.speech-audio.output.playback-volume extra")]
    [InlineData("set settings.speech-audio.output.playback-volume to ")]
    [InlineData("list volume")]
    [InlineData("set settings.speech-audio.output.playback-volume\n to 1")]
    [InlineData("speak louder please")]
    [InlineData("speak quieter by 20")]
    [InlineData("speak louder\n")]
    [InlineData("speak quieter and reset settings.speech-audio.output.playback-volume")]
    public void Partial_or_control_grammar_clarifies_without_execution(string text) =>
        PlaybackVolumeCommand.Parse(text, "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);

    [Fact]
    public void Input_and_result_limits_are_complete_utf8_bounds_and_not_truncation()
    {
        var text = "set settings.speech-audio.output.playback-volume to ";
        PlaybackVolumeCommand.Parse(text + new string('x', 1024 - text.Length), "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Set);
        PlaybackVolumeCommand.Parse(text + new string('x', 1025 - text.Length), "Kora")!.Error.Should().Contain("1024");
        PlaybackVolumeCommand.Parse(text + new string('界', 400), "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
        var state = new PlaybackVolumeState(new(1), new(1), "saved", 2, null);
        var result = PlaybackVolumeState.Serialize(state, 3, "observed");
        result.Should().Contain("\"minimum\":0").And.Contain("\"maximum\":100").And.Contain("\"default\":100")
            .And.Contain("\"allowsSpeech\":true").And.Contain("Kora-owned").And.Contain("next eligible").And.Contain("\"callRevision\":3")
            .And.Contain("\"type\":\"integer-percent\"").And.Contain("\"schema\":1");
        var oversized = () => PlaybackVolumeState.Serialize(state with { Recovery = new string('界', 22000) }, 0, "observed");
        oversized.Should().Throw<InvalidDataException>();
        (state with { Effective = new(0) }).AllowsSpeech.Should().BeFalse();
        (state with { Effective = null }).Available.Should().BeFalse();
    }

    [Theory]
    [InlineData("Aria, get settings.speech-audio.output.playback-volume")]
    [InlineData("ordinary speech")]
    [InlineData("get settings.speech-audio.setup.provider")]
    public void Old_name_and_unrelated_grammars_are_not_volume_aliases(string text) =>
        PlaybackVolumeCommand.Parse(text, "Nova").Should().BeNull();

    [Theory]
    [InlineData("speak louder", AudioPreferenceAdjustment.Increase)]
    [InlineData("Nova, speak quieter", AudioPreferenceAdjustment.Decrease)]
    [InlineData("nova SPEAK LOUDER", AudioPreferenceAdjustment.Increase)]
    public void RelativeAliasesAreExactTypedSteps(string text, AudioPreferenceAdjustment expected)
    {
        var command = PlaybackVolumeCommand.Parse(text, "Nova")!;
        command.Operation.Should().Be(AppearanceCommandOperation.Set);
        command.Adjustment.Should().Be(expected);
        command.Value.Should().BeNull();
        WindowsSpeechRateCommand.Parse(text, "Nova").Should().BeNull();
        SpeechTextCommand.Parse(text, "Nova").Should().BeNull();
        new BuiltInCommandRouter(new BuiltInCommandCatalog()).Match(text, "Nova").IsMatch.Should().BeFalse();
    }

    [Theory]
    [InlineData("Aria, speak louder")]
    [InlineData("NovaX speak quieter")]
    [InlineData("please speak louder")]
    [InlineData("speak faster")]
    [InlineData("speak slower")]
    public void RelativeAliasesDoNotConsumeOtherNamesOrRateCommands(string text) =>
        PlaybackVolumeCommand.Parse(text, "Nova").Should().BeNull();

    [Theory]
    [InlineData("speak louder", AudioPreferenceAdjustment.Increase)]
    [InlineData("speak quieter", AudioPreferenceAdjustment.Decrease)]
    [InlineData("Speak speak louder", AudioPreferenceAdjustment.Increase)]
    [InlineData("Speak, speak quieter", AudioPreferenceAdjustment.Decrease)]
    public void RelativeAliasIsNotConsumedByOverlappingAssistantName(string text, AudioPreferenceAdjustment expected) =>
        PlaybackVolumeCommand.Parse(text, "Speak")!.Adjustment.Should().Be(expected);
}
