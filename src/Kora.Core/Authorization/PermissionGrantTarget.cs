using System.Text.Json.Serialization;

using Kora.Core.Customizations;

namespace Kora.Core.Authorization;

/// <summary>Host-recorded target metadata for presentation, never independent execution authority.</summary>
public sealed record PermissionGrantTarget
{
    public const int MaximumLabelLength = 2048;

    public PermissionGrantTarget(PermissionGrantArtifactKind kind, CustomizationScope? scope = null, string? label = null)
    {
        if (!Enum.IsDefined(kind) || scope is { } known && !Enum.IsDefined(known)
            || label is not null && (label.Length is 0 or > MaximumLabelLength || label.Any(char.IsControl)))
        {
            throw new InvalidDataException("The permission grant target kind, artefact scope or label is invalid.");
        }
        Kind = kind;
        Scope = scope;
        Label = label;
    }

    public PermissionGrantArtifactKind Kind { get; }
    public CustomizationScope? Scope { get; }
    /// <summary>What the grant is for, such as a folder path or website, shown in the permission list.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Label { get; }
}
