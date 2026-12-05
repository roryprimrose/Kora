using Kora.Core.Authorization;

namespace Kora.Core.Storage;

/// <summary>Finds the record-keeping session Kora created for one control area, so later runs reuse it.</summary>
public interface IControlSessionLookup
{
    /// <summary>
    /// The newest Active session created by <paramref name="creationAction"/> that has never held a question or grant,
    /// reserved for this run, or null when Kora must create a new one.
    /// </summary>
    ValueTask<WorkSessionAuthorization?> FindControlSessionAsync(string creationAction, CancellationToken token);
}
