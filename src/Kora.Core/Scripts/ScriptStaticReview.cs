using System.Collections.Immutable;

namespace Kora.Core.Scripts;

/// <summary>
/// What the host could find in the script text before it ran. This is best effort: anything the script
/// builds while it runs is asked about when it is used.
/// </summary>
public sealed record ScriptStaticReview
{
    public const int MaximumResources = 200;

    public ScriptStaticReview(IEnumerable<ScriptAccessRequest> resources, IEnumerable<ScriptProblem> problems)
    {
        Resources = [.. resources.Distinct()];
        Problems = [.. problems];
        if (Resources.Length > MaximumResources || Resources.Any(item => item is null)
            || Problems.Length > 20 || Problems.Any(item => item is null))
        { throw new InvalidDataException("The script review is outside its bounds."); }
    }

    public ImmutableArray<ScriptAccessRequest> Resources { get; }
    public ImmutableArray<ScriptProblem> Problems { get; }
}
