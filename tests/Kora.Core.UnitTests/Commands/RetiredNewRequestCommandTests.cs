using AwesomeAssertions;

using Kora.Core.Commands;

namespace Kora.Core.UnitTests.Commands;

public sealed class RetiredNewRequestCommandTests
{
    [Theory]
    [InlineData("open new request", true)]
    [InlineData("open-new-request", true)]
    [InlineData("Nova, open new request; submit private text", true)]
    [InlineData("Nova, open another conversation", false)]
    [InlineData("open conversation", false)]
    [InlineData(" ", false)]
    public void OnlyLegacyCommandInputIsReserved(string input, bool expected) =>
        RetiredNewRequestCommand.Matches(input, "Nova").Should().Be(expected);
}
