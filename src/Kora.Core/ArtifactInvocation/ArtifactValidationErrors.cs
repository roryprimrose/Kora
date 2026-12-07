namespace Kora.Core.Artifacts;

public static class ArtifactValidationErrors
{
    private static readonly object FailureKey = new();

    internal static InvalidDataException Create(ArtifactValidationFailureKind kind, string message,
        Exception? inner = null)
    {
        var exception = new InvalidDataException(message, inner);
        exception.Data[FailureKey] = kind;
        return exception;
    }

    public static string? Describe(InvalidDataException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Data[FailureKey] switch
        {
            ArtifactValidationFailureKind.UnsupportedMetadata => "Unsupported metadata or file version. Use the supported fields and version before preparing a new save.",
            ArtifactValidationFailureKind.UnsupportedSubstitution => "This prompt uses unsupported substitution syntax. Remove substitutions or use the supported prompt format.",
            ArtifactValidationFailureKind.ReservedControl => "The name conflicts with a reserved control. Choose another name before preparing a new save.",
            ArtifactValidationFailureKind.BuiltInCommand => "The name conflicts with a built-in command. Choose another name before preparing a new save.",
            ArtifactValidationFailureKind.InvalidUnicode => "The draft contains invalid Unicode. Replace the invalid characters before preparing a new save.",
            ArtifactValidationFailureKind.DuplicateMetadata => "Duplicate metadata fields are not supported. Keep one value for each field before preparing a new save.",
            _ => null,
        };
    }
}
