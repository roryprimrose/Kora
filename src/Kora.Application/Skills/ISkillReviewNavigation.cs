namespace Kora.Application.Skills;

/// <summary>Opens an existing native skill inspector without invoking or enabling definitions.</summary>
public interface ISkillReviewNavigation
{
    /// <summary>Opens or activates <paramref name="surface"/> only while <paramref name="eligible"/> remains current.</summary>
    /// <returns>Whether the requested native inspector was opened or activated.</returns>
    bool TryOpen(SkillReviewSurface surface, Func<bool> eligible);

    /// <summary>Opens <paramref name="surface"/> for an optional exact <paramref name="packageId"/> while
    /// <paramref name="eligible"/> remains current. Implementers without package selection refuse named targets.</summary>
    /// <returns>Whether the requested inspector was opened or activated.</returns>
    bool TryOpen(SkillReviewSurface surface, Func<bool> eligible, string? packageId) =>
        packageId is null && TryOpen(surface, eligible);
}
