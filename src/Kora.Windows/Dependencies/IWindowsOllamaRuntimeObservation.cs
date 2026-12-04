using Kora.Core.Providers;

namespace Kora.Windows.Dependencies;

/// <summary>Read-only checks of the installed, running Ollama runtime. Never starts, installs or downloads anything.</summary>
public interface IWindowsOllamaRuntimeObservation
{
    /// <summary>The current Windows account the on-device catalogue belongs to.</summary>
    ProviderAccountId ObserveAccount();

    /// <summary>Finds the one running runtime started from the installed executable, or returns null.</summary>
    Task<WindowsOllamaRuntimeIdentity?> FindAsync(CancellationToken cancellationToken);

    /// <summary>Checks that the same runtime process is still the one serving the local endpoint.</summary>
    Task<bool> IsCurrentAsync(WindowsOllamaRuntimeIdentity runtime, CancellationToken cancellationToken);

    /// <summary>Reads the runtime version and installed models, or returns null when they can't be read.</summary>
    Task<WindowsOllamaRuntimeMetadata?> ReadAsync(WindowsOllamaRuntimeIdentity runtime, CancellationToken cancellationToken);
}
