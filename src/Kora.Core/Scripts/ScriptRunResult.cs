using System.Collections.Immutable;

namespace Kora.Core.Scripts;

/// <summary>Bounded readable output of one joined run. Output is user content: never log or audit it.</summary>
public sealed record ScriptRunResult
{
    public const int MaximumOutputLength = 65_536;

    public ScriptRunResult(ScriptRunOutcome outcome, string output = "", bool truncated = false,
        IEnumerable<ScriptProblem>? problems = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!Enum.IsDefined(outcome) || output.Length > MaximumOutputLength)
        { throw new InvalidDataException("A script result needs a known outcome and bounded output."); }
        Outcome = outcome;
        Output = output;
        Truncated = truncated;
        Problems = problems is null ? [] : [.. problems];
    }

    public ScriptRunOutcome Outcome { get; }
    public string Output { get; }
    public bool Truncated { get; }
    public ImmutableArray<ScriptProblem> Problems { get; }
}
