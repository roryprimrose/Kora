namespace Kora.Windows.Storage;

/// <summary>A bounded attachment metadata read reached its own time limit; the caller didn't stop it.</summary>
/// <remarks>Remains a cancellation so existing cancellation, audit and disclosure paths are unchanged.</remarks>
internal sealed class AttachmentCatalogueTimeoutException(OperationCanceledException cause, CancellationToken token)
    : OperationCanceledException("The bounded attachment metadata read timed out.", cause, token);
