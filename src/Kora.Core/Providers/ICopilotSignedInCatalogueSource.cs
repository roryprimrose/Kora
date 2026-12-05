namespace Kora.Core.Providers;

/// <summary>Read-only access to an already established signed-in Copilot catalogue.</summary>
public interface ICopilotSignedInCatalogueSource
{
    /// <summary>Reads the exact current cached catalogue, or <c>null</c> when none is available.</summary>
    /// <returns>The current signed-in catalogue without acquiring or renewing authority.</returns>
    /// <remarks>
    /// This synchronous read must not access saved credentials, authenticate, refresh, start provider work,
    /// create host activities or enable a profile.
    /// </remarks>
    ProviderCapabilityCatalogue? ReadCurrent();
}
