namespace Kora.Core.Artifacts;

internal enum ArtifactValidationFailureKind
{
    UnsupportedMetadata,
    UnsupportedSubstitution,
    ReservedControl,
    BuiltInCommand,
    InvalidUnicode,
    DuplicateMetadata,
}
