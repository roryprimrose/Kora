namespace Kora.Core.Artifacts;

public interface IArtifactUsePolicy
{
    event EventHandler? Changed;
    long Revision { get; }
    bool IsDisabled(string identity);

    /// <summary>
    /// Whether the user's saved switch turns the item off. Unlike <see cref="IsDisabled"/>, unreadable saved state is not
    /// treated as off, so protective guidance stays in use until the user's choice can be confirmed.
    /// </summary>
    bool IsTurnedOffByUser(string identity) => IsDisabled(identity);
}
