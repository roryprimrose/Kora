using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Configuration;

namespace Kora.Application.UnitTests.Configuration;

public sealed class DiagnosticRetentionCommandTests
{
    [Theory]
    [InlineData("1", true)]
    [InlineData("365", true)]
    [InlineData("0", false)]
    [InlineData("366", false)]
    [InlineData("01", false)]
    [InlineData("+1", false)]
    [InlineData("1.0", false)]
    [InlineData("1 apply now", false)]
    [InlineData("", false)]
    public void PreviewUsesCanonicalBoundedDaysWithoutMutation(string value, bool valid)
    {
        foreach (var prefix in new[] { "", "Nova, " })
        {
            var command = DiagnosticRetentionCommand.Parse(prefix + "preview " + DiagnosticRetentionCommand.OptionId + " " + value, "Nova")!;
            command.Operation.Should().Be(valid ? AppearanceCommandOperation.Get : AppearanceCommandOperation.Clarify);
            command.Value.Should().BeNull();
            if (valid)
            {
                command.Preview.Should().Be(DiagnosticRetentionDays.Parse(value));
                command.ActivationPrefixed.Should().Be(prefix.Length != 0);
            }
            else { command.Preview.Should().BeNull(); }
        }
        DiagnosticRetentionCommand.Parse("preview settings.logging.diagnostics.sqlite-diagnostic-retention-days\n1", "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
        DiagnosticRetentionCommand.Parse("preview settings.logging.diagnostics.sqlite-diagnostic-retention-days " + new string('1', 1024), "Kora")!.Error.Should().Contain("1024");
    }
    [Theory]
    [InlineData("list logging settings", AppearanceCommandOperation.List)]
    [InlineData("get settings.logging.diagnostics.sqlite-diagnostic-retention-days", AppearanceCommandOperation.Get)]
    [InlineData("status settings.logging.diagnostics.sqlite-diagnostic-retention-days", AppearanceCommandOperation.Get)]
    [InlineData("reset settings.logging.diagnostics.sqlite-diagnostic-retention-days", AppearanceCommandOperation.Reset)]
    [InlineData("set settings.logging.diagnostics.sqlite-diagnostic-retention-days to 365", AppearanceCommandOperation.Set)]
    public void Exact_native_typed_activated_grammar_and_discovery_contract(string input, AppearanceCommandOperation operation)
    {
        foreach (var prefix in new[] { "", "Nova ", "Nova, " })
        {
            DiagnosticRetentionCommand.Parse(prefix + input, "Nova")!.Operation.Should().Be(operation);
        }
        var state = new DiagnosticRetentionState(DiagnosticRetentionDays.Default, new(1), "saved", 7, null);
        state.Schema.Should().Be(1);
        state.Id.Should().Be(DiagnosticRetentionCommand.OptionId);
        state.Type.Should().Be("integer-days");
        state.Minimum.Should().Be(1);
        state.Maximum.Should().Be(365);
        state.Default.Should().Be(30);
        state.Scope.Should().Contain("SQLite");
        state.Available.Should().BeTrue();
        state.ApplyNowAvailable.Should().BeFalse();
        state.ApplicationTiming.Should().Contain("newly committed");
        state.Confirmation.Should().Contain("independent diagnostic session");
        state.ResetEffect.Should().Contain("unchanged");
        state.Excluded.Should().Contain("90").And.Contain("grants");
        state.Syntax.Should().Contain("Apply-now unavailable");
        DiagnosticRetentionState.Serialize(state, 9, "observed").Should().Contain("\"revision\":7");
        var oversized = state with { Recovery = new string('x', 65536) };
        var serialize = () => DiagnosticRetentionState.Serialize(oversized, 9, "observed");
        serialize.Should().Throw<InvalidDataException>();
        DiagnosticRetentionCommand.FixedPhrases.Should().HaveCount(4);
    }

    [Theory]
    [InlineData("list logging")]
    [InlineData("set settings.logging.diagnostics.sqlite-diagnostic-retention-days to ")]
    [InlineData("reset settings.logging.diagnostics.sqlite-diagnostic-retention-days now")]
    [InlineData("set settings.logging.security-audit.audit-retention-days to 1")]
    [InlineData("get settings.logging.\n")]
    public void Ambiguous_or_excluded_commands_require_clarification(string input) =>
        DiagnosticRetentionCommand.Parse(input, "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);

    [Fact]
    public void Unrelated_and_oversized_inputs_never_gain_retention_mutation()
    {
        foreach (var input in new[] { "Kora", "Korax, list logging settings", "show history", "Nova, get settings.logging.diagnostics.sqlite-diagnostic-retention-days" })
        {
            DiagnosticRetentionCommand.Parse(input, "Kora").Should().BeNull();
        }
        DiagnosticRetentionCommand.Parse("set settings.logging." + new string('x', 1024), "Kora")!.Error.Should().Contain("1024");
    }
}
