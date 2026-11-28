using System.Collections.Immutable;
using Kora.Core.Providers;

namespace Kora.Core.Dependencies;

/// <summary>The final HTTP payload, not the earlier context envelope. Credentials are never review content.</summary>
public sealed class CopilotTransmission
{
    /// <summary>Bound for every final body excluding exact host screenshot payloads.</summary>
    public const int MaximumTextBodyBytes = 131072;

    /// <summary>Provider block framing admitted around one exact base64 screenshot.</summary>
    public const int ImageFramingBytes = 1024;

    /// <summary>Separate allowance for at most one capture's exact screenshots; transports admit only the images they sent.</summary>
    public const int MaximumImageBodyBytes = Screen.ScreenImageBounds.MaximumImagesPerCapture
        * ((Screen.ScreenImageBounds.MaximumPngBytes + 2) / 3 * 4 + ImageFramingBytes);

    public const int MaximumBodyBytes = MaximumTextBodyBytes + MaximumImageBodyBytes;

    public CopilotTransmission(ModelTurnProvenance provenance, ProviderProfileTuple profile,
        Uri destination, ReadOnlyMemory<byte> body, IEnumerable<KeyValuePair<string, string>>? headers = null)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.IsAbsoluteUri || !string.Equals(destination.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
            || destination.UserInfo.Length != 0 || destination.Fragment.Length != 0
            || body.Length is 0 or > MaximumBodyBytes)
        {
            throw new InvalidDataException("A hosted transmission requires a bounded body and an exact HTTPS destination.");
        }
        Provenance = provenance;
        Profile = profile;
        Destination = destination;
        Body = ImmutableArray.Create(body.ToArray());
        Headers = (headers ?? []).ToImmutableDictionary(StringComparer.OrdinalIgnoreCase);
    }

    public ModelTurnProvenance Provenance { get; }
    public ProviderProfileTuple Profile { get; }
    public Uri Destination { get; }
    public ImmutableArray<byte> Body { get; }
    public ImmutableDictionary<string, string> Headers { get; }
}
