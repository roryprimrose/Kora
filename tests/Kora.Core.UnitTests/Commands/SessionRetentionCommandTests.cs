using AwesomeAssertions;

using Kora.Core.Commands;
using Kora.Core.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Core.UnitTests.Commands;

public sealed class SessionRetentionCommandTests
{
    private const string Id = "12345678-1234-1234-1234-123456789012";

    [Theory]
    [InlineData("session retention policy review archive 1 delete 365", SessionCommandOperation.RetentionPolicyReview, false)]
    [InlineData("Nova, SESSION RETENTION POLICY REVIEW DEFAULT", SessionCommandOperation.RetentionPolicyReview, true)]
    [InlineData("session retention policy confirm", SessionCommandOperation.RetentionPolicyConfirm, false)]
    [InlineData("session retention policy cancel", SessionCommandOperation.RetentionPolicyCancel, false)]
    public void PolicyGrammarUsesOnePendingReviewNotASessionId(string input, SessionCommandOperation operation, bool reset)
    {
        var command = SessionCommand.Parse(input, "Nova")!;
        command.Operation.Should().Be(operation);
        command.IsRetentionCommand.Should().BeTrue();
        command.RetentionPolicyDefault.Should().Be(reset);
        command.SessionId.Should().BeNull();
        command.RetentionProposal.Should().Be(operation == SessionCommandOperation.RetentionPolicyReview && !reset
            ? new SessionRetentionSettings(1, 365) : null);
    }

    [Theory]
    [InlineData("session retention preview archive 1 delete 365", 1, 365)]
    [InlineData("Nova, SESSION RETENTION PREVIEW ARCHIVE 2 DELETE 30", 2, 30)]
    public void RetentionPreviewUsesCanonicalPolicyBoundsWithoutSessionIdentity(string input, int archive, int delete)
    {
        var command = SessionCommand.Parse(input, "Nova")!;
        command.Operation.Should().Be(SessionCommandOperation.RetentionPreview);
        command.IsRetentionCommand.Should().BeTrue();
        command.RetentionProposal.Should().Be(new SessionRetentionSettings(archive, delete));
        command.SessionId.Should().BeNull();
        command.RetentionReviewId.Should().BeNull();
    }

    [Theory]
    [InlineData("session retention status " + Id, SessionCommandOperation.RetentionStatus, false)]
    [InlineData("Nova, SESSION RETENTION REVIEW " + Id + " KEEP", SessionCommandOperation.RetentionReview, true)]
    [InlineData("session retention review " + Id + " ordinary", SessionCommandOperation.RetentionReview, false)]
    [InlineData("session retention confirm " + Id + " " + Id, SessionCommandOperation.RetentionConfirm, false)]
    [InlineData("session retention cancel " + Id + " " + Id, SessionCommandOperation.RetentionCancel, false)]
    public void ExactRetentionGrammarHasNoNameOrSelectionTarget(string input, SessionCommandOperation operation, bool keep)
    {
        var command = SessionCommand.Parse(input, "Nova")!;
        command.Operation.Should().Be(operation);
        command.SessionId.Should().Be(Guid.Parse(Id));
        command.KeepRetention.Should().Be(keep);
        command.IsRetentionCommand.Should().BeTrue();
        if (operation is SessionCommandOperation.RetentionConfirm or SessionCommandOperation.RetentionCancel)
        { command.RetentionReviewId.Should().Be(Guid.Parse(Id)); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("help extra")]
    [InlineData("status")]
    [InlineData("status selected")]
    [InlineData("status 00000000-0000-0000-0000-000000000000")]
    [InlineData("status {12345678-1234-1234-1234-123456789012}")]
    [InlineData("status ABCDEF12-1234-1234-1234-123456789012")]
    [InlineData("status \u00a0" + Id)]
    [InlineData("status " + Id + " extra")]
    [InlineData("review " + Id)]
    [InlineData("review " + Id + " forever")]
    [InlineData("review " + Id + " ordinary extra")]
    [InlineData("confirm " + Id + " invalid")]
    [InlineData("confirm " + Id + " \u00a0" + Id)]
    [InlineData("cancel " + Id)]
    [InlineData("apply-now " + Id + " " + Id)]
    [InlineData("status\t" + Id)]
    [InlineData("preview archive 0 delete 30")]
    [InlineData("preview archive 30 delete 30")]
    [InlineData("preview archive 31 delete 30")]
    [InlineData("preview archive 1 delete 366")]
    [InlineData("preview archive 01 delete 30")]
    [InlineData("preview archive +1 delete 30")]
    [InlineData("preview archive 1 delete 3.0")]
    [InlineData("preview archive 1 delete 2147483648")]
    [InlineData("preview archive 1 delete 30 extra")]
    [InlineData("preview delete 1 archive 30")]
    [InlineData("preview archive 1 remove 30")]
    [InlineData("preview")]
    [InlineData("policy")]
    [InlineData("policy review")]
    [InlineData("policy review default extra")]
    [InlineData("policy review archive 01 delete 30")]
    [InlineData("policy review archive 1 delete 366")]
    [InlineData("policy review archive 30 delete 30")]
    [InlineData("policy review archive 1 remove 30")]
    [InlineData("policy review delete 30 archive 1")]
    [InlineData("policy confirm extra")]
    [InlineData("policy cancel extra")]
    [InlineData("policy yes")]
    public void InvalidReservedRetentionInputNeverFallsThrough(string arguments) =>
        SessionCommand.Parse("session retention " + arguments, "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);

    [Fact]
    public void HelpBoundsAndRecordedStateComparisonAreExact()
    {
        SessionCommand.Parse("session retention help", "Kora")!.Operation.Should().Be(SessionCommandOperation.Help);
        SessionCommand.Parse("session retention " + new string('x', 1025), "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);
        SessionCommand.Parse("session retention status " + Id + "\0", "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid);
        var observed = new SessionRetentionObservation(new(new(Guid.Parse(Id)), DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch.AddDays(1), DateTimeOffset.UnixEpoch.AddDays(30), false, false), new(1), 0, false);
        observed.MatchesRecordedState(observed with { ObservedAt = DateTimeOffset.UtcNow, WorkHoldObserved = true }).Should().BeTrue();
        observed.MatchesRecordedState(observed with { State = observed.State with { Perpetual = true } }).Should().BeFalse();
        observed.MatchesRecordedState(observed with { Generation = new HostRevision(2) }).Should().BeFalse();
        observed.MatchesRecordedState(observed with { ExemptionAuditSequence = 1 }).Should().BeFalse();
        observed.MatchesRecordedState(observed with { Removed = true }).Should().BeFalse();
        new SessionCommand(SessionCommandOperation.Help).IsRetentionCommand.Should().BeFalse();
        SessionCommand.RetentionSyntax.Should().Contain("native").And.Contain("Model retention control is unavailable");
    }
}
