namespace Kora.Windows.Storage;

internal sealed class EvidenceValidationInterruptedException(IOException cause)
    : IOException("Read-only evidence validation was interrupted before completion.", cause);
