using System.Text;

using Kora.Core.Artifacts;
using Kora.Core.Commands;

namespace Kora.Application.Skills;

public sealed record SkillReviewCommand(SkillReviewSurface? Surface, SkillReviewCommand.RuntimeOperation? RuntimeAction = null,
    string? PackageId = null)
{
    public enum RuntimeOperation { Inspect, Prepare, Verify, Forget, Confirm, Cancel }
    public const string Syntax = "open skill packages | show skill package review | open shared skill sources | show shared skill sources | open skill runtime setup [for lock|shutdown|restart] | inspect skill runtime | review skill runtime prepare|verify|forget | confirm skill runtime setup | cancel skill runtime setup";
    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(new[]
    {
        "open skill packages", "show skill package review", "open shared skill sources", "show shared skill sources",
        "inspect skill runtime", "review skill runtime prepare", "review skill runtime verify",
        "review skill runtime forget", "confirm skill runtime setup", "cancel skill runtime setup",
        "open skill runtime setup", "open skill runtime setup for lock",
        "open skill runtime setup for shutdown", "open skill runtime setup for restart",
    });

    public static SkillReviewCommand? Parse(string input, string assistantName)
    {
        if (string.IsNullOrWhiteSpace(input)) { return null; }
        var text = ArtifactCommandRouter.RemoveActivationPrefix(input.Trim(), assistantName);
        if (!text.StartsWith("open skill", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("show skill package", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("open shared skill", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("show shared skill", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("inspect skill runtime", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("review skill runtime", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("confirm skill runtime", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("cancel skill runtime", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (Encoding.UTF8.GetByteCount(input) > SessionCommand.MaximumInputBytes || input.Any(char.IsControl))
        { return new(Surface: null); }
        return text.ToLowerInvariant() switch
        {
            "open skill packages" or "show skill package review" => new(SkillReviewSurface.BundledPackages),
            "open shared skill sources" or "show shared skill sources" => new(SkillReviewSurface.SharedSources),
            "open skill runtime setup" => new(SkillReviewSurface.RuntimeSetup),
            "open skill runtime setup for lock" => new(SkillReviewSurface.RuntimeSetup, PackageId: "kora.session.lock"),
            "open skill runtime setup for shutdown" => new(SkillReviewSurface.RuntimeSetup, PackageId: "kora.computer.shutdown"),
            "open skill runtime setup for restart" => new(SkillReviewSurface.RuntimeSetup, PackageId: "kora.computer.restart"),
            "inspect skill runtime" => new(null, RuntimeOperation.Inspect),
            "review skill runtime prepare" => new(null, RuntimeOperation.Prepare),
            "review skill runtime verify" => new(null, RuntimeOperation.Verify),
            "review skill runtime forget" => new(null, RuntimeOperation.Forget),
            "confirm skill runtime setup" => new(null, RuntimeOperation.Confirm),
            "cancel skill runtime setup" => new(null, RuntimeOperation.Cancel),
            _ => new(Surface: null),
        };
    }
}
