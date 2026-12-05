using Kora.Core.Authorization.FileAccess;

namespace Kora.Application.Interaction.FileAccess;

/// <summary>
/// The typed result of one bridge request. A granted handle stays owned by its run: the bridge may transfer it,
/// and <see cref="ScriptFileAccessService.ReleaseRunAsync"/> closes the host's copy.
/// </summary>
public sealed record FileAccessOutcome(FileAccessOutcomeKind Kind, string ReasonCode, IFileAccessHandle? Handle = null)
{
    public static FileAccessOutcome Denied(string reasonCode) => new(FileAccessOutcomeKind.Denied, reasonCode);
}
