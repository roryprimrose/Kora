namespace Kora.Core.Scripts;

/// <summary>
/// A canonical program or web address that a script asked to use. Program paths are full Windows
/// paths without relative segments, device prefixes or trailing separators; web addresses are a scheme
/// and server only, so a permission never records page paths or query text. Scripts run by the Kora
/// script host have no file or folder access (D12), so there is no file or folder resource.
/// </summary>
public sealed class ScriptResource : IEquatable<ScriptResource>
{
    public const int MaximumLength = 2048;
    private static readonly System.Buffers.SearchValues<char> UnusableCharacters = System.Buffers.SearchValues.Create("/*?\"<>|");

    private ScriptResource(ScriptResourceKind kind, string target)
    {
        Kind = kind;
        Target = target;
    }

    public ScriptResourceKind Kind { get; }
    public string Target { get; }

    public static ScriptResource Create(ScriptResourceKind kind, string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!Enum.IsDefined(kind) || target.Length is 0 or > MaximumLength || target.Any(char.IsControl))
        { throw new InvalidDataException("A script resource needs a known kind and a bounded value."); }
        return new(kind, kind == ScriptResourceKind.WebAddress ? Origin(target) : Path(target));
    }

    public bool Equals(ScriptResource? other) => other is not null && Kind == other.Kind
        && string.Equals(Target, other.Target, Kind == ScriptResourceKind.WebAddress
            ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as ScriptResource);

    public override int GetHashCode() => HashCode.Combine(Kind, Kind == ScriptResourceKind.WebAddress
        ? StringComparer.Ordinal.GetHashCode(Target) : StringComparer.OrdinalIgnoreCase.GetHashCode(Target));

    public override string ToString() => Target;

    private static string Origin(string target)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out var address)
            || address.Scheme is not ("https" or "http") || address.UserInfo.Length != 0)
        { throw new InvalidDataException("A script web address must be a full http or https address."); }
        return address.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped).ToLowerInvariant();
    }

    private static string Path(string target)
    {
        var root = RootLength(target);
        if (root == 0 || target.AsSpan().IndexOfAny(UnusableCharacters) >= 0 || target.IndexOf(':', 2) >= 0
            || target.Length > root && target[^1] == '\\')
        { throw new InvalidDataException("A script path must be a full Windows path."); }
        // A drive root ends with its separator; a UNC root is followed by one.
        var start = target[root - 1] == '\\' ? root : root + 1;
        if (target.Length > root && target[start..].Split('\\').Any(segment =>
            segment.Length == 0 || segment is "." or ".." || segment[^1] is '.' or ' '))
        { throw new InvalidDataException("A script path must not contain empty or relative parts."); }
        return target[1] == ':' ? char.ToUpperInvariant(target[0]) + target[1..] : target;
    }

    // Drive paths keep their "X:\" root; UNC paths keep "\\server\share".
    private static int RootLength(string target)
    {
        if (target.Length >= 3 && char.IsAsciiLetter(target[0]) && target[1] == ':' && target[2] == '\\') { return 3; }
        if (!target.StartsWith(@"\\", StringComparison.Ordinal)) { return 0; }
        var server = target.IndexOf('\\', 2);
        if (server <= 2) { return 0; }
        var share = target.IndexOf('\\', server + 1);
        var length = share < 0 ? target.Length : share;
        return length > server + 1 ? length : 0;
    }
}
