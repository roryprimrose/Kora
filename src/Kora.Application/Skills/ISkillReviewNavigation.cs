using Kora.Core.Hosting;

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

    /// <summary>Captures the displayed shared-source list before input is queued.</summary>
    Func<bool> CaptureSharedSourcesEligibility() => static () => true;

    /// <summary>Handles a typed operation against the current shared-source inspector, retaining its original channel.</summary>
    Task<string> ExecuteSharedSourcesAsync(SkillReviewCommand command, RequestOrigin origin, Func<bool> eligible,
        Func<bool> reviewEligible, Func<string, Func<bool>, CancellationToken, Task> speak) =>
        throw new InvalidOperationException("Shared source controls are unavailable in this host.");
}
