using System.Text;
using System.Globalization;

using Kora.Core.Artifacts;
using Kora.Core.Commands;

namespace Kora.Application.Skills;

public sealed record SkillReviewCommand(SkillReviewSurface? Surface, SkillReviewCommand.RuntimeOperation? RuntimeAction = null,
    string? PackageId = null, SkillReviewCommand.SharedSourceOperation? SharedSourceAction = null, int? Number = null)
{
    public enum RuntimeOperation { Inspect, Prepare, Verify, Forget, Confirm, Cancel }
    public enum SharedSourceOperation { Refresh, Discover, Verify, ReviewUnregister, ConfirmUnregister, CancelUnregister }
    public const string Syntax = "open skill packages | show skill package review | open shared skill sources | show shared skill sources | refresh shared skill sources | discover shared skill source <number> | verify shared skill package <number> | review shared skill source unregister <number> | confirm shared skill source unregister | cancel shared skill source unregister | open skill runtime setup [for lock|shutdown|restart] | inspect skill runtime | review skill runtime prepare|verify|forget | confirm skill runtime setup | cancel skill runtime setup";
    public static IReadOnlyList<string> FixedPhrases { get; } = Array.AsReadOnly(new[]
    {
        "open skill packages", "show skill package review", "open shared skill sources", "show shared skill sources",
        "inspect skill runtime", "review skill runtime prepare", "review skill runtime verify",
        "review skill runtime forget", "confirm skill runtime setup", "cancel skill runtime setup",
        "open skill runtime setup", "open skill runtime setup for lock",
        "open skill runtime setup for shutdown", "open skill runtime setup for restart",
        "refresh shared skill sources", "confirm shared skill source unregister", "cancel shared skill source unregister",
    });
    public static IReadOnlyList<string> DiscoveryPhrases { get; } = Array.AsReadOnly(new[]
    {
        "discover shared skill source 1", "verify shared skill package 1", "review shared skill source unregister 1",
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
            && !text.StartsWith("cancel skill runtime", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("refresh shared skill", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("discover shared skill", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("verify shared skill", StringComparison.OrdinalIgnoreCase)
            && !IsSharedSourceUnregisterReview(text)
            && !text.StartsWith("confirm shared skill", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("cancel shared skill", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (Encoding.UTF8.GetByteCount(input) > SessionCommand.MaximumInputBytes || input.Any(char.IsControl))
        { return new(Surface: null); }
        foreach (var (prefix, operation) in new[]
        {
            ("discover shared skill source ", SharedSourceOperation.Discover),
            ("verify shared skill package ", SharedSourceOperation.Verify),
            ("review shared skill source unregister ", SharedSourceOperation.ReviewUnregister),
        })
        {
            if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { continue; }
            var value = text[prefix.Length..];
            return value.All(char.IsAsciiDigit)
                && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
                && string.Equals(number.ToString(CultureInfo.InvariantCulture), value, StringComparison.Ordinal)
                ? new(null, SharedSourceAction: operation, Number: number) : new(Surface: null);
        }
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
            "refresh shared skill sources" => new(null, SharedSourceAction: SharedSourceOperation.Refresh),
            "confirm shared skill source unregister" => new(null, SharedSourceAction: SharedSourceOperation.ConfirmUnregister),
            "cancel shared skill source unregister" => new(null, SharedSourceAction: SharedSourceOperation.CancelUnregister),
            _ => new(Surface: null),
        };
    }

    internal static bool IsSharedSourceUnregisterReview(string text) =>
        string.Equals(text, "review shared skill source unregister", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("review shared skill source unregister ", StringComparison.OrdinalIgnoreCase);
}
