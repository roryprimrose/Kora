using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>
/// A syntactically canonical absolute local drive path. Syntax only: the platform broker supplies the
/// final path of an opened handle, so links and short names are resolved before a value is trusted.
/// </summary>
[JsonConverter(typeof(FileAccessPathJsonConverter))]
public sealed class FileAccessPath : IEquatable<FileAccessPath>
{
    public const int MaximumLength = 32_767;
    private const int MaximumComponentLength = 255;
    private static readonly string[] ReservedNames = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"];

    private FileAccessPath(char drive, ImmutableArray<string> components)
    {
        Drive = drive;
        Components = components;
        Value = drive + @":\" + string.Join('\\', components);
    }

    public char Drive { get; }
    public ImmutableArray<string> Components { get; }
    public string Value { get; }
    public bool IsDriveRoot => Components.IsEmpty;
    public FileAccessPath? Parent => IsDriveRoot ? null : new(Drive, Components.RemoveAt(Components.Length - 1));

    public static FileAccessPath Parse(string path) =>
        TryParse(path, out var parsed) ? parsed : throw new InvalidDataException("The path is not a canonical local drive path.");

    /// <summary>Accepts only absolute drive-letter paths; UNC, device, relative and stream syntax is rejected.</summary>
    public static bool TryParse(string? path, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FileAccessPath? parsed)
    {
        parsed = null;
        if (path is null || path.Length is < 3 or > MaximumLength
            || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/'))
        { return false; }
        var remainder = path[3..].Replace('/', '\\');
        if (remainder.StartsWith('\\')) { return false; }
        if (remainder.EndsWith('\\')) { remainder = remainder[..^1]; }
        var builder = ImmutableArray.CreateBuilder<string>();
        if (remainder.Length != 0)
        {
            foreach (var component in remainder.Split('\\'))
            {
                if (!IsValidComponent(component)) { return false; }
                builder.Add(component);
            }
        }
        parsed = new(char.ToUpperInvariant(path[0]), builder.ToImmutable());
        return true;
    }

    public static bool IsValidComponent(string? component)
    {
        if (string.IsNullOrEmpty(component) || component.Length > MaximumComponentLength
            || component[^1] is '.' or ' '
            || component.Any(c => c < 32 || c is '<' or '>' or ':' or '"' or '|' or '?' or '*' or '\\' or '/'))
        { return false; }
        var stem = component.Split('.')[0].TrimEnd(' ');
        return !ReservedNames.Contains(stem, StringComparer.OrdinalIgnoreCase)
            && !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
                || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
                && (char.IsAsciiDigit(stem[3]) || stem[3] is '\u00B9' or '\u00B2' or '\u00B3'));
    }

    public FileAccessPath Append(string component) => IsValidComponent(component)
        ? new(Drive, Components.Add(component))
        : throw new InvalidDataException("The path component is not canonical.");

    /// <summary>Component-wise, ordinal case-insensitive same-or-descendant test that ignores the drive letter.</summary>
    public bool ContainsWithinVolume(FileAccessPath other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Components.Length < Components.Length) { return false; }
        for (var index = 0; index < Components.Length; index++)
        {
            if (!string.Equals(Components[index], other.Components[index], StringComparison.OrdinalIgnoreCase)) { return false; }
        }
        return true;
    }

    public bool IsSameWithinVolume(FileAccessPath other) =>
        ContainsWithinVolume(other) && other.Components.Length == Components.Length;

    public bool Equals(FileAccessPath? other) => other is not null && Drive == other.Drive && IsSameWithinVolume(other);
    public override bool Equals(object? obj) => Equals(obj as FileAccessPath);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Drive);
        foreach (var component in Components) { hash.Add(component, StringComparer.OrdinalIgnoreCase); }
        return hash.ToHashCode();
    }

    public override string ToString() => Value;

    private sealed class FileAccessPathJsonConverter : JsonConverter<FileAccessPath>
    {
        public override FileAccessPath Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            return TryParse(text, out var path) && string.Equals(path.Value, text, StringComparison.Ordinal)
                ? path : throw new JsonException("A persisted file-access path is not canonical.");
        }

        public override void Write(Utf8JsonWriter writer, FileAccessPath value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Value);
    }
}
