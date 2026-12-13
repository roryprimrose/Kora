using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kora.Core.Providers;

namespace Kora.Core.Storage;

/// <summary>One atomic desired-model and chat-processing update. Issuance remains host-owned.</summary>
public sealed record SessionProviderProfileUpdate(
    SessionProviderOverrides Desired, SessionHostedProcessingAuthorization HostedProcessing)
{
    public const int MaximumUtf8Bytes = 8192;
    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public string Serialize()
    {
        if (!Enum.IsDefined(HostedProcessing))
        { throw new InvalidDataException("Unknown chat processing authorization."); }
        var canonicalDesired = Desired.Serialize();
        _ = SessionProviderOverrides.Parse(canonicalDesired);
        using var desired = JsonDocument.Parse(canonicalDesired);
        // The nested policy is already limited to 4096 bytes; the wrapper adds only fixed fields.
        return JsonSerializer.Serialize(new Format(3, desired.RootElement, HostedProcessing), Options);
    }

    public static SessionProviderProfileUpdate Parse(string text)
    {
        try
        {
            if (Encoding.UTF8.GetByteCount(text) > MaximumUtf8Bytes)
            { throw new InvalidDataException("Session provider profile exceeds its byte bound."); }
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.TryGetProperty("Schema", out var schema)
                && schema.TryGetInt32(out var version) && version is 1 or 2)
            { return new(SessionProviderOverrides.Parse(text), SessionHostedProcessingAuthorization.ExistingSessionMode); }
            var value = JsonSerializer.Deserialize<Format>(text, Options);
            if (value is not { Schema: 3 })
            { throw new InvalidDataException("Unknown session provider profile format."); }
            var update = new SessionProviderProfileUpdate(
                SessionProviderOverrides.Parse(value.Desired.GetRawText()), value.HostedProcessing);
            if (!string.Equals(update.Serialize(), text, StringComparison.Ordinal))
            { throw new InvalidDataException("Noncanonical session provider profile."); }
            return update;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        { throw new InvalidDataException("Malformed session provider profile.", exception); }
    }

    private sealed record Format([property: JsonRequired] int Schema,
        [property: JsonRequired] JsonElement Desired,
        [property: JsonRequired] SessionHostedProcessingAuthorization HostedProcessing);
}
