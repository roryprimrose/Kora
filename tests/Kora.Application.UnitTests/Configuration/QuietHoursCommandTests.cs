using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.Configuration;

public sealed class QuietHoursCommandTests
{
    [Theory]
    [InlineData("get settings.speech-audio.quiet-hours.quiet-hours", AppearanceCommandOperation.Get)]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to Off", AppearanceCommandOperation.Set)]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon,Fri 22:00 06:00 UTC", AppearanceCommandOperation.Set)]
    [InlineData("reset settings.speech-audio.quiet-hours.quiet-hours", AppearanceCommandOperation.Reset)]
    [InlineData("Nova, get settings.speech-audio.quiet-hours.quiet-hours", AppearanceCommandOperation.Get)]
    public void ExactCommandsAndCurrentNameShareTypedValidation(string text, AppearanceCommandOperation operation)
    {
        var command = QuietHoursCommand.Parse(text, "Nova")!;
        command.Operation.Should().Be(operation);
        command.Error.Should().BeNull();
        command.ReviewDecision.Should().BeNull();
        if (operation == AppearanceCommandOperation.Set) { command.Value.Should().NotBeNull(); }
    }

    [Theory]
    [InlineData("confirm settings.speech-audio.quiet-hours.quiet-hours", true)]
    [InlineData("cancel settings.speech-audio.quiet-hours.quiet-hours", false)]
    public void ConfirmationIsSeparateAndExact(string text, bool decision)
    {
        QuietHoursCommand.Parse(text, "Kora")!.ReviewDecision.Should().Be(decision);
        QuietHoursCommand.FixedPhrases.Should().Contain(text);
        QuietHoursCommand.Syntax.Should().Contain(text);
    }

    [Theory]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to Off and enable listening")]
    [InlineData("get settings.speech-audio.quiet-hours.quiet-hours now")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekdays nine to five")]
    [InlineData("set settings.speech-audio.quiet-hours.quiet-hours to weekly Mon 09:00 10:00 missing-zone")]
    [InlineData("confirm settings.speech-audio.quiet-hours.quiet-hours and approve")]
    [InlineData("get settings.speech-audio.quiet-hours.quiet-hours\n")]
    public void InvalidTargetedInputClarifiesWithoutSettingAnything(string text)
    {
        var command = QuietHoursCommand.Parse(text, "Kora")!;
        command.Operation.Should().Be(AppearanceCommandOperation.Clarify);
        command.Value.Should().BeNull();
        command.Error.Should().Be(QuietHoursCommand.Syntax);
    }

    [Theory]
    [InlineData("get settings.speech-audio.quiet-hours.quiet-hours-other")]
    [InlineData("Aria, confirm settings.speech-audio.quiet-hours.quiet-hours")]
    [InlineData("tell me the time")]
    public void OtherNamesAndOtherCommandsAreNotScheduleAuthority(string text)
    {
        QuietHoursCommand.Parse(text, "Nova").Should().BeNull();
    }

    [Fact]
    public void OversizeAndControlCharactersCannotReachASetter()
    {
        QuietHoursCommand.Parse("set settings.speech-audio.quiet-hours.quiet-hours to " + new string('x', 40_000), "Kora")!.Operation
            .Should().Be(AppearanceCommandOperation.Clarify);
        QuietHoursCommand.Parse("get settings.speech-audio.quiet-hours.quiet-hours\t", "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
        QuietHoursCommand.Parse("set settings.speech-audio.quiet-hours.quiet-hours to Off", "Kora")!.Value.Should().Be(QuietHoursSchedule.Off);
    }
}
