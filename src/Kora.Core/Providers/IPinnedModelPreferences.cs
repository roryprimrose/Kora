namespace Kora.Core.Providers;

/// <summary>Device-local storage for the pinned-model display preference; never selection authority.</summary>
public interface IPinnedModelPreferences
{
    /// <summary>Loads saved pins, null when none are saved; malformed saved data throws <see cref="InvalidDataException"/>.</summary>
    PinnedModels? Load();
    /// <summary>Atomically replaces the saved pins.</summary>
    void Save(PinnedModels pins);
    /// <summary>Removes saved pins, including unreadable data.</summary>
    void Reset();
}
