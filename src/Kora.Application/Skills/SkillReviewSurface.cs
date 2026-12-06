namespace Kora.Application.Skills;

/// <summary>Identifies an existing native, review-only skill surface.</summary>
public enum SkillReviewSurface
{
    /// <summary>The built-in skills, shown on the Skills type in Customizations.</summary>
    BundledPackages,
    /// <summary>The registered shared-source metadata inspector.</summary>
    SharedSources,
    /// <summary>The registration-only runtime setup window for an exact bundled package.</summary>
    RuntimeSetup,
}
