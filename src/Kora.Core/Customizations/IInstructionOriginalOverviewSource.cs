namespace Kora.Core.Customizations;

/// <summary>Reads only the exact pending personal instruction proposal for a local overview.</summary>
public interface IInstructionOriginalOverviewSource
{
    /// <summary>Reads the bounded source without registering, enabling or writing it.</summary>
    /// <param name="proposal">The current host-issued registration proposal.</param>
    /// <param name="eligible">The original operation's current authority.</param>
    /// <param name="token">Cancellation for the bounded read.</param>
    /// <returns>The exact source snapshot bound to this proposal.</returns>
    Task<CustomizationSnapshot> ReadInstructionOverview(InstructionOriginalRegistration proposal,
        Func<bool> eligible, CancellationToken token);
}
