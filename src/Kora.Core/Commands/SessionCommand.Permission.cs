using System.Text;

using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;

namespace Kora.Core.Commands;

public sealed partial record SessionCommand
{
    public const string PermissionSyntax =
        "session permission status <session-id> | session permission review <session-id> review-all|model-review|approve-all | "
        + "session permission confirm <session-id> | session permission cancel <session-id>. "
        + "session permission status|confirm|cancel selected | session permission review review-all|model-review|approve-all selected. "
        + "session permission default status | session permission default review review-all|model-review|approve-all | "
        + "session permission default confirm | session permission default cancel. "
        + "Use an exact canonical lowercase D GUID. Review expires after 60 seconds; confirm once through the same original channel. "
        + "Voice requires the current assistant-name prefix and is unavailable during protected calls. "
        + "No grants, execution, provider enablement or model permission control.";

    public SessionPermissionLevel? PermissionLevel { get; init; }
    public bool PermissionDefault { get; init; }
    public bool IsPermissionCommand => Operation is SessionCommandOperation.PermissionStatus
        or SessionCommandOperation.PermissionReview or SessionCommandOperation.PermissionConfirm or SessionCommandOperation.PermissionCancel;

    private static SessionCommand? ParsePermission(string text, string input)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !parts[0].Equals("session", StringComparison.OrdinalIgnoreCase)
            || !parts[1].Equals("permission", StringComparison.OrdinalIgnoreCase))
        { return null; }
        static SessionCommand Invalid() => new(SessionCommandOperation.Invalid, Error: PermissionSyntax);
        if (Encoding.UTF8.GetByteCount(input) > MaximumInputBytes || input.Any(char.IsControl)) { return Invalid(); }
        if (parts.Length == 3 && parts[2].Equals("help", StringComparison.OrdinalIgnoreCase))
        { return new(SessionCommandOperation.Help) { HelpText = "Choose a conversation in Sessions and use session permission status selected to check its approval rules." }; }
        if (parts.Length is not (4 or 5)) { return Invalid(); }
        try
        {
            var isDefault = parts[2].Equals("default", StringComparison.OrdinalIgnoreCase);
            var selected = !isDefault && parts[^1].Equals("selected", StringComparison.OrdinalIgnoreCase);
            var session = isDefault || selected ? null : OptionalCanonicalGuid.Parse(parts[3]);
            var operation = isDefault ? parts[3] : parts[2];
            if (parts.Length == 4)
            {
                return operation.ToLowerInvariant() switch
                {
                    "status" => new(SessionCommandOperation.PermissionStatus, session) { PermissionDefault = isDefault, UseSelectedTarget = selected },
                    "confirm" => new(SessionCommandOperation.PermissionConfirm, session) { PermissionDefault = isDefault, UseSelectedTarget = selected },
                    "cancel" => new(SessionCommandOperation.PermissionCancel, session) { PermissionDefault = isDefault, UseSelectedTarget = selected },
                    _ => Invalid(),
                };
            }
            if (!operation.Equals("review", StringComparison.OrdinalIgnoreCase)) { return Invalid(); }
            var level = parts[selected ? 3 : 4].ToLowerInvariant() switch
            {
                "review-all" => SessionPermissionLevel.ReviewAll,
                "model-review" => SessionPermissionLevel.ModelReview,
                "approve-all" => SessionPermissionLevel.ApproveAll,
                _ => (SessionPermissionLevel?)null,
            };
            return level is null ? Invalid() : new(SessionCommandOperation.PermissionReview, session)
                { PermissionLevel = level, PermissionDefault = isDefault, UseSelectedTarget = selected };
        }
        catch (InvalidDataException) { return Invalid(); }
    }
}
