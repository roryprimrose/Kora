using Kora.Application.Skills;
using Kora.Definitions.Skills;
using Kora.Core.Hosting;

namespace Kora;

/// <summary>
/// Opens the built-in skills on the Customizations Skills type, the shared skill sources, or the built-in skills'
/// PowerShell setup in Settings > Readiness. The PowerShell registration is shared by every built-in skill, so a named
/// package only has to be one of them. Opening only navigates; setup keeps its own in-place review and confirmation.
/// </summary>
internal sealed class CustomizationSkillReviewNavigation(CustomizationWindowController customizations,
    SharedSkillSourcesWindowController sharedSources, Func<Func<bool>, bool> openRuntimeSetup) : ISkillReviewNavigation
{
    public bool TryOpen(SkillReviewSurface surface, Func<bool> eligible) => TryOpen(surface, eligible, null);

    public bool TryOpen(SkillReviewSurface surface, Func<bool> eligible, string? packageId) => surface switch
    {
        SkillReviewSurface.RuntimeSetup => (packageId is null || IsBuiltIn(packageId)) && openRuntimeSetup(eligible),
        _ when packageId is not null => false,
        SkillReviewSurface.BundledPackages => customizations.ShowSkills(eligible),
        SkillReviewSurface.SharedSources => sharedSources.TryOpen(eligible),
        _ => false,
    };

    private static bool IsBuiltIn(string packageId) => EmbeddedSkillCatalogue.Load().Packages
        .Any(package => string.Equals(package.Manifest.Id, packageId, StringComparison.Ordinal));

    public Func<bool> CaptureSharedSourcesEligibility() => sharedSources.CaptureInputEligibility();

    public Task<string> ExecuteSharedSourcesAsync(SkillReviewCommand command, RequestOrigin origin, Func<bool> eligible,
        Func<bool> reviewEligible, Func<string, Func<bool>, CancellationToken, Task> speak) =>
        sharedSources.ExecuteCommandAsync(command, origin, eligible, reviewEligible, speak);
}
