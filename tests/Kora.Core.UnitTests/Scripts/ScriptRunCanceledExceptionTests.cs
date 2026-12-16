using AwesomeAssertions;

using Kora.Core.Scripts;

namespace Kora.Core.UnitTests.Scripts;

public sealed class ScriptRunCanceledExceptionTests
{
    [Fact]
    public void Partial_output_remains_user_content_not_exception_diagnostics()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var result = new ScriptRunResult(ScriptRunOutcome.Cancelled, "private partial output", truncated: true);
        var exception = new ScriptRunCanceledException(result, cancellation.Token);
        exception.Result.Should().BeSameAs(result);
        exception.CancellationToken.Should().Be(cancellation.Token);
        exception.ToString().Should().NotContain(result.Output);
        FluentActions.Invoking(() => new ScriptRunCanceledException(null!, cancellation.Token))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new ScriptRunCanceledException(new(ScriptRunOutcome.Completed), cancellation.Token))
            .Should().Throw<ArgumentException>();
    }
}
