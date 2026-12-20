namespace Kora.Windows.Storage;

internal sealed class StorageLeaseTimeoutException(IOException cause)
    : IOException("The private storage admission lease timed out.", cause);
