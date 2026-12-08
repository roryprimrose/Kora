using AwesomeAssertions;

using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class SessionDispositionReviewCommandTests
{
    private const string Id = "12345678-1234-1234-abcd-123456789012";
    private const string Valid = "review session disposition " + Id + " 1 0";

    [Theory]
    [InlineData("review session disposition selected", false, false, false)]
    [InlineData("confirm session disposition selected", true, false, false)]
    [InlineData("review session stop-and-delete selected", false, true, false)]
    [InlineData("confirm session stop-and-delete selected", true, true, false)]
    [InlineData("review session retention-apply selected", false, false, true)]
    [InlineData("Nova, CONFIRM SESSION RETENTION-APPLY SELECTED", true, false, true)]
    public void SelectedFormsDeferIdentityResolutionWithoutAcceptingNamesOrRevisions(
        string input, bool confirm, bool stop, bool retention)
    {
        SessionDispositionReviewCommand.Parse(input, "Nova").Should().Be(
            new SessionDispositionReviewCommand(Guid.Empty, 0, 0)
            {
                UseSelectedTarget = true, Confirm = confirm, StopRunningWork = stop, ApplyRetention = retention,
            });
        SessionDispositionReviewCommand.Parse(input + " 1 0", "Nova")!.Error.Should().NotBeNull();
        SessionDispositionReviewCommand.Parse(input.Replace("selected", "\"a name\"", StringComparison.OrdinalIgnoreCase), "Nova")!
            .Error.Should().NotBeNull();
    }

    [Theory]
    [InlineData("review", false)]
    [InlineData("confirm", true)]
    public void RetentionApplyBindsExactIdentityWithoutClaimingHoldOrDisposition(string verb, bool confirm)
    {
        var input = verb + " session retention-apply " + Id + " 2 3";
        SessionDispositionReviewCommand.Parse("Nova, " + input, "Nova").Should()
            .Be(new SessionDispositionReviewCommand(Guid.Parse(Id), 2, 3) { ApplyRetention = true, Confirm = confirm });
        SessionDispositionReviewCommand.Parse(input.Replace(Id, "selected", StringComparison.Ordinal), "Nova")!
            .Error.Should().Contain(SessionDispositionReviewCommand.RetentionApplySyntax);
        SessionDispositionReviewCommand.Parse(verb + " session retention-apply", "Nova")!.Error.Should().NotBeNull();
        SessionDispositionReviewCommand.Parse(input.Replace("retention-apply", "retention-applyX", StringComparison.Ordinal), "Nova")
            .Should().BeNull();
    }

    [Theory]
    [InlineData("review session stop-and-delete " + Id + " 1 0", "Kora")]
    [InlineData("Nova, review session stop-and-delete " + Id + " 1 0", "Nova")]
    public void ParseCompoundReviewPreservesExplicitIdentityAndSeparateConfirmation(string input, string name)
    {
        var parsed = SessionDispositionReviewCommand.Parse(input, name)!;
        parsed.StopRunningWork.Should().BeTrue();
        parsed.SessionId.Should().Be(Guid.Parse(Id));
        parsed.Error.Should().BeNull();
        var confirm = SessionDispositionReviewCommand.Parse("confirm session stop-and-delete " + Id + " 1 0", name)!;
        confirm.Error.Should().BeNull();
        confirm.Confirm.Should().BeTrue();
        confirm.StopRunningWork.Should().BeTrue();
        confirm.SessionId.Should().Be(parsed.SessionId);
    }

    [Theory]
    [InlineData(Valid, "Kora", 1, 0)]
    [InlineData("Nova, " + Valid, "Nova", 1, 0)]
    [InlineData("nova " + Valid, "Nova", 1, 0)]
    [InlineData("  REVIEW  SESSION DISPOSITION " + Id + " 9223372036854775807 9223372036854775807 ", "Kora", long.MaxValue, long.MaxValue)]
    public void ParseBindsOnlyTheExplicitCanonicalIdentityAndObservedRevisions(string input, string name, long generation, long revision)
    {
        SessionDispositionReviewCommand.Parse(input, name).Should()
            .Be(new SessionDispositionReviewCommand(Guid.Parse(Id), generation, revision));
    }

    [Theory]
    [InlineData("")]
    [InlineData("review")]
    [InlineData("Kora")]
    [InlineData("KoraX, " + Valid)]
    [InlineData("Kora:" + Valid)]
    [InlineData("Aria, " + Valid)]
    [InlineData("session delete selected")]
    [InlineData("review session retention")]
    [InlineData("confirm session retention")]
    [InlineData("review other disposition")]
    [InlineData("open session disposition")]
    [InlineData("review session dispositionX")]
    public void ParseDoesNotClaimUnrelatedNamespacesOrAnOldAssistantName(string input)
    {
        SessionDispositionReviewCommand.Parse(input, "Nova").Should().BeNull();
    }

    [Theory]
    [InlineData("review session")]
    [InlineData("review session disposition")]
    [InlineData("review session disposition selected 1 0")]
    [InlineData("review session disposition current 1 0")]
    [InlineData("review session disposition \"a name\" 1 0")]
    [InlineData("review session disposition 00000000-0000-0000-0000-000000000000 1 0")]
    [InlineData("review session disposition 1234567812341234abcd123456789012 1 0")]
    [InlineData("review session disposition {12345678-1234-1234-abcd-123456789012} 1 0")]
    [InlineData("review session disposition 12345678-1234-1234-ABCD-123456789012 1 0")]
    [InlineData("review session disposition " + Id + " 0 0")]
    [InlineData("review session disposition " + Id + " -1 0")]
    [InlineData("review session disposition " + Id + " +1 0")]
    [InlineData("review session disposition " + Id + " 9223372036854775808 0")]
    [InlineData("review session disposition " + Id + " 1 -1")]
    [InlineData("review session disposition " + Id + " 1 +0")]
    [InlineData("review session disposition " + Id + " 1 9223372036854775808")]
    [InlineData("review session disposition " + Id + " 1 0 \"confirm\"")]
    [InlineData("review session disposition " + Id + " 1 0;confirm")]
    [InlineData("review session disposition " + Id + " 1 0\n")]
    [InlineData("review\tsession disposition " + Id + " 1 0")]
    [InlineData("confirm session disposition")]
    public void ParseReservesMalformedReviewAndConfirmationInput(string input)
    {
        var result = SessionDispositionReviewCommand.Parse(input, "Kora");
        result.Should().NotBeNull();
        result!.Error.Should().Contain(SessionDispositionReviewCommand.Syntax).And.Contain("matching the open preview");
        result.SessionId.Should().BeEmpty();
    }

    [Theory]
    [InlineData("confirm session disposition", false)]
    [InlineData("confirm session stop-and-delete", true)]
    public void ConfirmBindsTheExactCanonicalIdentityWithoutImplicitSelection(string prefix, bool stop)
    {
        var command = SessionDispositionReviewCommand.Parse(prefix + " " + Id + " 2 3", "Kora")!;
        command.Should().Be(new SessionDispositionReviewCommand(Guid.Parse(Id), 2, 3) { Confirm = true, StopRunningWork = stop });
        SessionDispositionReviewCommand.Parse(prefix + " selected 2 3", "Kora")!.Error.Should().NotBeNull();
    }

    [Fact]
    public void ParseRejectsTheExactUtf8LimitWithoutTruncatingOrRepairing()
    {
        var padded = Valid.PadRight(SessionCommand.MaximumInputBytes);
        SessionDispositionReviewCommand.Parse(padded, "Kora")!.Error.Should().BeNull();
        SessionDispositionReviewCommand.Parse(padded + " ", "Kora")!.Error.Should().NotBeNull();
        var prefix = Valid + " ";
        var exact = prefix + new string('x', SessionCommand.MaximumInputBytes - prefix.Length);
        SessionDispositionReviewCommand.Parse(exact, "Kora")!.Error.Should().NotBeNull();
        SessionDispositionReviewCommand.Parse(exact + "x", "Kora")!.Error.Should().NotBeNull();
        SessionDispositionReviewCommand.Parse(prefix + new string('\u00e9', 512), "Kora")!.Error.Should().NotBeNull();
    }
}
