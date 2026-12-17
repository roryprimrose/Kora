namespace Kora.Core.Scripts;

/// <summary>Preserves bounded user output after a cancelled run has joined, without turning cancellation into success.</summary>
public sealed class ScriptRunCanceledException : OperationCanceledException
{
    public ScriptRunCanceledException(ScriptRunResult result, CancellationToken cancellationToken)
        : base("The script run was cancelled.", cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Outcome != ScriptRunOutcome.Cancelled)
        { throw new ArgumentException("A cancelled run requires a cancelled terminal result.", nameof(result)); }
        Result = result;
    }

    public ScriptRunResult Result { get; }
}
