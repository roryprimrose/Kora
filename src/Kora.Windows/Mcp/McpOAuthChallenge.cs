using System.Text;
using Kora.Core.Mcp;

namespace Kora.Windows.Mcp;

/// <summary>The RFC 6750/9728 parameters of one Bearer <c>WWW-Authenticate</c> challenge.</summary>
internal sealed record McpOAuthChallenge(Uri? ResourceMetadata, string? Scope)
{
    private const string Scheme = "Bearer";
    private const int MaximumLength = 4096;

    internal static McpOAuthChallenge Parse(string? value, McpEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (value is null) { return new(null, null); }
        var parameters = ReadParameters(value);
        Uri? metadata = null;
        if (parameters.TryGetValue("resource_metadata", out var location))
        {
            metadata = McpOAuthValidation.HttpsAddress(location);
            if (!McpOAuthValidation.SameOrigin(metadata, endpoint.Address))
            { throw new InvalidDataException("The MCP server pointed to sign-in details on a different site."); }
        }
        parameters.TryGetValue("scope", out var scope);
        return new(metadata, McpOAuthValidation.Scope(scope));
    }

    private static Dictionary<string, string> ReadParameters(string value)
    {
        if (value.Length > MaximumLength) { throw Invalid(); }
        var text = value.Trim();
        if (!text.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)
            || text.Length > Scheme.Length && text[Scheme.Length] is not (' ' or '\t'))
        { throw Invalid(); }
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var index = Scheme.Length;
        while (true)
        {
            while (index < text.Length && text[index] is ' ' or '\t' or ',') { index++; }
            if (index >= text.Length) { return parameters; }
            var start = index;
            while (index < text.Length && IsTokenCharacter(text[index])) { index++; }
            if (index == start) { throw Invalid(); }
            var name = text[start..index];
            index = SkipWhitespace(text, index);
            if (index >= text.Length || text[index] != '=') { throw Invalid(); }
            index = SkipWhitespace(text, index + 1);
            string parsed;
            if (index < text.Length && text[index] == '"') { (parsed, index) = ReadQuoted(text, index + 1); }
            else
            {
                start = index;
                while (index < text.Length && IsTokenCharacter(text[index])) { index++; }
                if (index == start) { throw Invalid(); }
                parsed = text[start..index];
            }
            if (!parameters.TryAdd(name, parsed)) { throw Invalid(); }
            index = SkipWhitespace(text, index);
            if (index < text.Length && text[index] != ',') { throw Invalid(); }
        }
    }

    private static (string Value, int Next) ReadQuoted(string text, int index)
    {
        var builder = new StringBuilder();
        while (index < text.Length)
        {
            var character = text[index++];
            if (character == '"') { return (builder.ToString(), index); }
            if (character == '\\')
            {
                if (index >= text.Length) { break; }
                character = text[index++];
            }
            if (character is < ' ' and not '\t' or '\x7f') { break; }
            builder.Append(character);
        }
        throw Invalid();
    }

    private static int SkipWhitespace(string text, int index)
    {
        while (index < text.Length && text[index] is ' ' or '\t') { index++; }
        return index;
    }

    private static bool IsTokenCharacter(char character) => char.IsAsciiLetterOrDigit(character)
        || character is '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';

    private static InvalidDataException Invalid() =>
        new("The MCP server's sign-in challenge isn't in a format Kora supports.");
}
