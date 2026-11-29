using System.Collections.Immutable;
using System.Text.Json;
using Kora.Core.Dependencies;
using Kora.Core.Screen;
using Kora.Core.Tools;

namespace Kora.Windows.IntegrationTests.Dependencies;

/// <summary>Deterministic host screenshots and canonical capture results for provider transport tests.</summary>
internal static class ScreenImageFixture
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    internal static CapturedScreenImage Image(int seed, int payloadBytes = 48)
    {
        var png = new byte[Signature.Length + payloadBytes];
        Signature.CopyTo(png, 0);
        for (var index = Signature.Length; index < png.Length; index++) { png[index] = (byte)(seed * 31 + index); }
        return new("Display " + (seed + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), 64, 32,
            ImmutableArray.Create(png));
    }

    internal static CapturedScreenImage[] Images(int count, int firstSeed = 0, int payloadBytes = 48) =>
        [.. Enumerable.Range(firstSeed, count).Select(seed => Image(seed, payloadBytes))];

    internal static CapabilityReply Capture(params CapturedScreenImage[] images) =>
        new(CapabilityOutcome.Succeeded, ScreenTools.CaptureReason, Screen: new(Capture: new("all monitors",
            [.. images.Select((image, index) => new ScreenCaptureItem(index, image.Label, image.Width, image.Height, image.Digest))])))
        { Images = [.. images] };

    internal static ModelAssistantToolCalls Calls(params string[] callIds) =>
        (ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(JsonSerializer.SerializeToUtf8Bytes(new
        {
            kind = "toolCalls",
            calls = callIds.Select(callId => new { callId, capabilityId = ScreenTools.Capture, input = new { } }),
        }));

    internal static ModelToolResultMessage Result(ModelToolCall call, params CapturedScreenImage[] images) =>
        ModelToolProtocol.CreateToolResult(call, Capture(images));

    internal static string Base64(CapturedScreenImage image) => Convert.ToBase64String(image.Png.AsSpan());
}
