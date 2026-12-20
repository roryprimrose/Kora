using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kora.Core.Providers;

namespace Kora.Core.Storage;

/// <summary>One atomic desired-model and chat-processing update. Issuance remains host-owned.</summary>
public sealed record SessionProviderProfileUpdate(
    SessionProviderOverrides Desired, SessionHostedProcessingAuthorization HostedProcessing,
    SessionProviderBaseline? Baseline = null)
{
    public const int MaximumUtf8Bytes = 16384;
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
        if (Baseline is null)
        { return JsonSerializer.Serialize(new Format(3, desired.RootElement, HostedProcessing), Options); }
        using var baseline = JsonDocument.Parse(Baseline.Payload);
        return JsonSerializer.Serialize(new ResetFormat(4, desired.RootElement, HostedProcessing, baseline.RootElement), Options);
    }

    public static SessionProviderProfileUpdate Parse(string text)
    {
        try
        {
            if (Encoding.UTF8.GetByteCount(text) > MaximumUtf8Bytes)
            { throw new InvalidDataException("Session provider profile exceeds its byte bound."); }
            using var document = JsonDocument.Parse(text);
            if (!document.RootElement.TryGetProperty("Schema", out var schema) || !schema.TryGetInt32(out var version))
            { throw new InvalidDataException("Unknown session provider profile format."); }
            if (version is 1 or 2)
            { return new(SessionProviderOverrides.Parse(text), SessionHostedProcessingAuthorization.ExistingSessionMode); }
            SessionProviderProfileUpdate update;
            if (version == 3)
            {
                var value = document.RootElement.Deserialize<Format>(Options);
                update = new(SessionProviderOverrides.Parse(value.Desired.GetRawText()), value.HostedProcessing);
            }
            else if (version == 4)
            {
                var reset = document.RootElement.Deserialize<ResetFormat>(Options);
                update = new(SessionProviderOverrides.Parse(reset.Desired.GetRawText()),
                    reset.HostedProcessing, SessionProviderBaseline.Parse(reset.Baseline.GetRawText()));
            }
            else { throw new InvalidDataException("Unknown session provider profile format."); }
            if (!string.Equals(update.Serialize(), text, StringComparison.Ordinal))
            { throw new InvalidDataException("Noncanonical session provider profile."); }
            return update;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        { throw new InvalidDataException("Malformed session provider profile.", exception); }
    }

    private readonly record struct Format([property: JsonRequired] int Schema,
        [property: JsonRequired] JsonElement Desired,
        [property: JsonRequired] SessionHostedProcessingAuthorization HostedProcessing);

    private readonly record struct ResetFormat([property: JsonRequired] int Schema,
        [property: JsonRequired] JsonElement Desired,
        [property: JsonRequired] SessionHostedProcessingAuthorization HostedProcessing,
        [property: JsonRequired] JsonElement Baseline);
}
