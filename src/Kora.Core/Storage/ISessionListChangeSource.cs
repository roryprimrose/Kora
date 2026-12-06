namespace Kora.Core.Storage;

/// <summary>Reports, after the change commits, that a session was added, renamed, finished, resumed or removed.</summary>
public interface ISessionListChangeSource
{
    event EventHandler? SessionListChanged;
}
