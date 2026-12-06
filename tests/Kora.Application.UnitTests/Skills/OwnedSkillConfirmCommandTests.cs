using AwesomeAssertions;
using Kora.Application.Skills;

namespace Kora.Application.UnitTests.Skills;

public sealed class OwnedSkillConfirmCommandTests
{
    [Theory]
    [InlineData("review publish example 1.0.0", "review-publish", null)]
    [InlineData("confirm publish example 1.0.0", "confirm-publish", null)]
    [InlineData("review delete example 1.0.0", "review-delete", null)]
    [InlineData("confirm delete example 1.0.0", "confirm-delete", null)]
    [InlineData("review rename example 1.0.0 renamed", "review-rename", "renamed")]
    [InlineData("confirm rename example 1.0.0 renamed", "confirm-rename", "renamed")]
    public void ParsePreservesExactIdentityAndStage(string text, string operation, string? renamed)
    {
        var command = OwnedSkillAuthoringCommand.Parse("Nova, owned skill " + text, "Nova");
        command.Should().Be(new OwnedSkillAuthoringCommand(operation, "example", "1.0.0", renamed));
        command!.IsConfirmation.Should().BeTrue();
    }

    [Theory]
    [InlineData("confirm publish EXAMPLE 1.0.0")]
    [InlineData("confirm publish example invalid")]
    [InlineData("confirm rename example 1.0.0 CON")]
    [InlineData("confirm rename example 1.0.0")]
    [InlineData("confirm publish example 1.0.0 extra")]
    [InlineData("confirm delete example 1.0.0\0")]
    [InlineData("confirm delete example")]
    [InlineData("confirm unknown example 1.0.0")]
    [InlineData("yes")]
    public void ParseRejectsAliasesMalformedIdentitiesAndGenericAssent(string text)
    {
        var command = OwnedSkillAuthoringCommand.Parse("owned skill " + text, "Kora");
        command!.Operation.Should().Be("Invalid");
        command.IsConfirmation.Should().BeFalse();
    }
}
