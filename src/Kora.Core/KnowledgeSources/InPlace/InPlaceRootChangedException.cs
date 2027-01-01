namespace Kora.Core.KnowledgeSources.InPlace;

/// <summary>
/// The registered folder no longer has the identity it had at registration. Deliberately not an I/O or data exception,
/// so per-file unavailable or changed handling can never absorb it.
/// </summary>
public sealed class InPlaceRootChangedException : Exception
{
    public InPlaceRootChangedException()
        : base("The registered folder was replaced; register it again to index the new folder.")
    {
    }

    public InPlaceRootChangedException(string message)
        : base(message)
    {
    }

    public InPlaceRootChangedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
