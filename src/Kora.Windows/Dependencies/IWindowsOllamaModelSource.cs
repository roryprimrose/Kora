namespace Kora.Windows.Dependencies;

/// <summary>
/// The current healthy on-device catalogue: the models installed in the running runtime. Null means the runtime isn't
/// running or has no usable installed model. A receipt stays the same instance while it remains current and is revoked
/// when the runtime or its installed models change.
/// </summary>
public interface IWindowsOllamaModelSource
{
    Task<WindowsOllamaModelReceipt?> ReadAsync(CancellationToken cancellationToken);
    /// <summary>Reads catalogue metadata without renewing an unexpired execution receipt.</summary>
    Task<WindowsOllamaModelReceipt?> ReadMetadataAsync(CancellationToken cancellationToken) => ReadAsync(cancellationToken);
}
