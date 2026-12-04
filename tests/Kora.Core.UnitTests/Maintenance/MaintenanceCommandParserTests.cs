using AwesomeAssertions;
using Kora.Core.Maintenance;

namespace Kora.Core.UnitTests.Maintenance;

public sealed class MaintenanceCommandParserTests
{
    [Theory]
    [InlineData("Kora")]
    [InlineData("Echo")]
    public void Question_commands_cannot_shadow_any_exact_maintenance_phrase(string assistantName)
    {
        MaintenanceCommandParser.FixedPhrases.Should().OnlyHaveUniqueItems();
        foreach (var phrase in MaintenanceCommandParser.FixedPhrases)
        {
            foreach (var text in new[] { phrase, assistantName + ", " + phrase })
            {
                Kora.Core.Commands.QuestionVoiceCommand.Parse(text, assistantName).Should().BeNull();
                MaintenanceCommandParser.Parse(text, assistantName)!.Command.Should().NotBe(MaintenanceCommand.Invalid);
            }
        }
    }

    [Theory]
    [InlineData("maintenance status", MaintenanceCommand.Status)]
    [InlineData("maintenance review", MaintenanceCommand.Review)]
    [InlineData("maintenance snooze", MaintenanceCommand.Snooze)]
    [InlineData("  Kora, maintenance status  ", MaintenanceCommand.Status)]
    [InlineData("Kora maintenance review", MaintenanceCommand.Review)]
    [InlineData("KORA\tmaintenance snooze", MaintenanceCommand.Snooze)]
    [InlineData("maintenance status?", MaintenanceCommand.Invalid)]
    [InlineData("maintenance status now", MaintenanceCommand.Invalid)]
    [InlineData("maintenance review https://example.com", MaintenanceCommand.Invalid)]
    [InlineData("maintenance snooze security approval", MaintenanceCommand.Invalid)]
    [InlineData("maintenance check", MaintenanceCommand.Invalid)]
    [InlineData("maintenance open", MaintenanceCommand.Open)]
    [InlineData("maintenance refresh", MaintenanceCommand.CheckNow)]
    [InlineData("maintenance checks on", MaintenanceCommand.NetworkOn)]
    [InlineData("maintenance checks off", MaintenanceCommand.NetworkOff)]
    [InlineData("maintenance channel production", MaintenanceCommand.Production)]
    [InlineData("maintenance channel preview", MaintenanceCommand.Preview)]
    [InlineData("maintenance confirm", MaintenanceCommand.Confirm)]
    [InlineData("maintenance cancel", MaintenanceCommand.Cancel)]
    [InlineData("maintenance interval 0 hours", MaintenanceCommand.Invalid)]
    [InlineData("maintenance interval 169 hours", MaintenanceCommand.Invalid)]
    [InlineData("maintenance interval 01 hours", MaintenanceCommand.Invalid)]
    [InlineData("maintenance interval x hours", MaintenanceCommand.Invalid)]
    [InlineData("maintenance interval 1 hours extra", MaintenanceCommand.Invalid)]
    [InlineData("maintenancelookalike", MaintenanceCommand.Invalid)]
    public void Complete_exact_grammar_has_no_network_or_external_target(string text, MaintenanceCommand expected) =>
        MaintenanceCommandParser.Parse(text, "Kora")!.Command.Should().Be(expected);

    [Theory]
    [InlineData(1)]
    [InlineData(24)]
    [InlineData(168)]
    public void Interval_targets_one_exact_validated_value(int hours)
    {
        var text = "maintenance interval " + hours.ToString(System.Globalization.CultureInfo.InvariantCulture) + " hours";
        MaintenanceCommandParser.Parse(text, "Kora").Should().Be(new MaintenanceCommandParser.Request(MaintenanceCommand.Interval, hours));
        MaintenanceCommandParser.FixedPhrases.Should().Contain(text);
    }

    [Theory]
    [InlineData("Kora")]
    [InlineData("Korax maintenance status")]
    [InlineData("please maintenance status")]
    [InlineData("answer maintenance status")]
    [InlineData("open maintenance")]
    public void Unrelated_text_is_not_a_maintenance_command(string text) =>
        MaintenanceCommandParser.Parse(text, "Kora").Should().BeNull();

    [Fact]
    public void Original_complete_input_and_output_are_bounded_without_truncation()
    {
        var atLimit = "maintenance status".PadLeft(MaintenanceCommandParser.MaximumLength);
        MaintenanceCommandParser.Parse(atLimit, "Kora")!.Command.Should().Be(MaintenanceCommand.Status);
        MaintenanceCommandParser.Parse(" " + atLimit, "Kora")!.Command.Should().Be(MaintenanceCommand.Invalid);
        MaintenanceCommandParser.Parse("Kora, " + atLimit, "Kora")!.Command.Should().Be(MaintenanceCommand.Invalid);
        MaintenanceCommandParser.Parse("Echo, maintenance review", "Echo")!.Command.Should().Be(MaintenanceCommand.Review);
        MaintenanceCommandParser.FixedPhrases.Should().Contain("maintenance confirm");
        MaintenanceCommandParser.Syntax.Should().Contain("No download or installer approval");
        var output = new string('x', MaintenanceCommandParser.MaximumOutputLength);
        MaintenanceCommandParser.BoundOutput(output).Should().Be(output);
        var oversized = () => MaintenanceCommandParser.BoundOutput(output + "x");
        oversized.Should().Throw<InvalidDataException>();
    }
}
