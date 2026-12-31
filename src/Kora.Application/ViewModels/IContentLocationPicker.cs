namespace Kora.Application.ViewModels;

/// <summary>
/// The native pickers for additional definition folders and MCP configuration files. The current location, when a
/// row is being changed, is only where the picker starts; the chosen path is still validated by the configuration.
/// </summary>
public interface IContentLocationPicker
{
    /// <summary>Selects one existing folder, starting at <paramref name="current"/> when it's given.</summary>
    Task<string?> SelectFolderAsync(string? current, CancellationToken cancellationToken);

    /// <summary>Selects one existing MCP configuration file, starting beside <paramref name="current"/> when it's given.</summary>
    Task<string?> SelectFileAsync(string? current, CancellationToken cancellationToken);
}
