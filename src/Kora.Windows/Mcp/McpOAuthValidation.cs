using System.Text.Json;

namespace Kora.Windows.Mcp;

/// <summary>Shared OAuth wire validation; failures never echo untrusted values.</summary>
internal static class McpOAuthValidation
{
    internal const int MaximumUriLength = 2048;
    internal const int MaximumScopeLength = 1024;
    internal const int MaximumCredentialLength = 8192;
    internal const int MaximumClientIdLength = 512;

    internal static Uri HttpsAddress(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaximumUriLength
            || !Uri.TryCreate(text, UriKind.Absolute, out var address)
            || !string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
            || !string.IsNullOrEmpty(address.UserInfo) || !string.IsNullOrEmpty(address.Query)
            || !string.IsNullOrEmpty(address.Fragment) || address.IsLoopback)
        { throw new InvalidDataException("The sign-in details include an address that isn't a plain HTTPS address."); }
        return address;
    }

    internal static bool SameOrigin(Uri first, Uri second) =>
        string.Equals(first.Scheme, second.Scheme, StringComparison.Ordinal)
        && string.Equals(first.IdnHost, second.IdnHost, StringComparison.OrdinalIgnoreCase)
        && first.Port == second.Port;

    internal static bool SameResource(Uri first, Uri second) =>
        SameOrigin(first, second) && string.Equals(first.AbsolutePath, second.AbsolutePath, StringComparison.Ordinal)
        && string.Equals(first.Query, second.Query, StringComparison.Ordinal);

    /// <summary>RFC 6749 scope: space-separated tokens of %x21 / %x23-5B / %x5D-7E.</summary>
    internal static string? Scope(string? value)
    {
        if (value is null) { return null; }
        if (value.Length is 0 or > MaximumScopeLength || value[0] == ' ' || value[^1] == ' ' || value.Contains("  ", StringComparison.Ordinal)
            || value.Any(character => character != ' ' && (character is < '\x21' or > '\x7e' or '"' or '\\')))
        { throw new InvalidDataException("The requested permissions aren't in a valid format."); }
        return value;
    }

    internal static bool IsVisibleAscii(string value, int maximum) =>
        value.Length > 0 && value.Length <= maximum && value.All(character => character is >= '\x21' and <= '\x7e');

    /// <summary>Matches the bearer credential grammar the MCP HTTP transport accepts.</summary>
    internal static bool IsBearerCredential(string value) =>
        value.Length is > 0 and <= MaximumCredentialLength && value.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_' or '~' or '+' or '/' or '=');

    internal static string RequiredString(JsonElement body, string name) =>
        OptionalString(body, name) ?? throw new InvalidDataException("The sign-in service response is missing required details.");

    internal static string? OptionalString(JsonElement body, string name)
    {
        if (!body.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) { return null; }
        if (value.ValueKind != JsonValueKind.String)
        { throw new InvalidDataException("The sign-in service response has details in an unexpected format."); }
        return value.GetString();
    }

    internal static string[]? OptionalStrings(JsonElement body, string name)
    {
        if (!body.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) { return null; }
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 64
            || value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
        { throw new InvalidDataException("The sign-in service response has a list in an unexpected format."); }
        return [.. value.EnumerateArray().Select(item => item.GetString()!)];
    }

    internal static bool OptionalBoolean(JsonElement body, string name)
    {
        if (!body.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) { return false; }
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("The sign-in service response has a setting in an unexpected format."),
        };
    }
}
