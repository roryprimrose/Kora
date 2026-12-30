using System.Collections.Immutable;
using System.Text.Encodings.Web;
using System.Text.Json;
using Kora.Core.Dependencies;
using Kora.Core.Screen;

namespace Kora.Windows.Dependencies;

internal sealed class OllamaSdkRequestHandler(string model, bool streaming,
    Func<byte[], int, CancellationToken, Task<HttpResponseMessage>> exchange,
    OllamaChatMessages.NativeRequest? nativeRequest = null, JsonElement? outputSchema = null,
    int maximumInputUtf8Bytes = ModelContextEnvelope.MaximumInputUtf8Bytes, bool modelDefaultThinking = false) : HttpMessageHandler
{
    private int sent;

    // The complete ordinary policy and tools can exceed a 4K runner before the first answer.
    // Add this host-only option after the metadata check, never from untrusted SDK options.
    internal static byte[] WithConversationWindow(byte[] body, int modelLimit)
    {
        const int conversationTokens = 8_192;
        using var document = JsonDocument.Parse(body);
        using var memory = new MemoryStream(body.Length + 32);
        using (var writer = new Utf8JsonWriter(memory, new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            foreach (var field in document.RootElement.EnumerateObject()) { field.WriteTo(writer); }
            writer.WriteStartObject("options");
            writer.WriteNumber("num_ctx", Math.Min(conversationTokens, modelLimit));
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return memory.ToArray();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (Interlocked.Exchange(ref sent, 1) != 0 || request.Method != HttpMethod.Post
            || request.RequestUri != new Uri(WindowsOllamaToolTransport.Endpoint, "api/chat")
            || request.Headers.Any() || request.Content is null)
        { throw new InvalidDataException("Only one explicit SDK chat request is admitted."); }
        var expectedImages = nativeRequest?.ResultImages ?? new Dictionary<int, ImmutableArray<CapturedScreenImage>>();
        var bytes = await WindowsOllamaToolTransport.ReadBoundedAsync(request.Content,
            checked(maximumInputUtf8Bytes * 2 + ModelToolImages.Allowance(expectedImages.Values.SelectMany(item => item))),
            token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        if (root.EnumerateObject().Any(field => field.Name is not
                ("model" or "messages" or "stream" or "think" or "options" or "CustomHeaders")
                && !(nativeRequest is not null && field.Name is "tools" or "format")
                && !(outputSchema is not null && field.Name is "format"))
            || !string.Equals(root.GetProperty("model").GetString(), model, StringComparison.Ordinal)
            || root.GetProperty("stream").ValueKind != (streaming ? JsonValueKind.True : JsonValueKind.False)
            || (modelDefaultThinking ? root.TryGetProperty("think", out _) :
                !root.TryGetProperty("think", out var thinking) || thinking.ValueKind != JsonValueKind.False)
            || root.GetProperty("messages").ValueKind != JsonValueKind.Array
            || root.TryGetProperty("options", out var options)
                && (options.ValueKind != JsonValueKind.Object || options.EnumerateObject().Any())
            || root.TryGetProperty("CustomHeaders", out var headers)
                && (headers.ValueKind != JsonValueKind.Object || headers.EnumerateObject().Any()))
        { throw new InvalidDataException("SDK chat request exceeds its host-selected profile."); }
        if (outputSchema is { } schema && (!root.TryGetProperty("format", out var format)
            || !JsonElement.DeepEquals(format, schema)))
        { throw new InvalidDataException("The SDK did not preserve the exact host-selected proposal schema. No fallback is admitted."); }

        using var memory = new MemoryStream();
        var imageBytes = 0;
        var imageMessages = 0;
        // This is JSON-only protocol data, never HTML or JavaScript.
        using (var writer = new Utf8JsonWriter(memory, new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            foreach (var field in root.EnumerateObject())
            {
                if (field.Name is "messages" && nativeRequest is not null)
                {
                    writer.WriteStartArray("messages");
                    var index = 0;
                    foreach (var message in field.Value.EnumerateArray())
                    {
                        if (message.TryGetProperty("images", out var images) != expectedImages.TryGetValue(index, out var expected)
                            || expected is { IsDefaultOrEmpty: false } && !ExactImages(images, expected))
                        { throw new InvalidDataException("SDK screenshots differ from the exact host tool result images."); }
                        if (!expected.IsDefaultOrEmpty)
                        {
                            imageBytes = checked(imageBytes + images.GetRawText().Length);
                            imageMessages++;
                        }
                        writer.WriteStartObject();
                        foreach (var property in message.EnumerateObject()) { property.WriteTo(writer); }
                        if (nativeRequest.ResultCallIds.TryGetValue(index++, out var callId))
                        {
                            if (message.GetProperty("role").GetString() is not "tool"
                                || message.TryGetProperty("tool_call_id", out _))
                            { throw new InvalidDataException("SDK tool result correlation changed."); }
                            writer.WriteString("tool_call_id", callId);
                        }
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                }
                else if (field.Name is "messages" && field.Value.EnumerateArray().Any(message => message.TryGetProperty("images", out _)))
                { throw new InvalidDataException("Screenshots are admitted only on exact host tool results."); }
                else if (field.Name is not ("CustomHeaders" or "options")) { field.WriteTo(writer); }
            }
            // These required context-integrity controls are not exposed by OllamaSharp.
            writer.WriteBoolean("truncate", false);
            writer.WriteBoolean("shift", false);
            writer.WriteEndObject();
        }
        if (imageMessages != expectedImages.Count)
        { throw new InvalidDataException("SDK omitted exact host tool result images."); }
        var response = await exchange(memory.ToArray(), imageBytes, token).ConfigureAwait(false);
        response.RequestMessage = request;
        return response;
    }

    private static bool ExactImages(JsonElement images, ImmutableArray<CapturedScreenImage> expected) =>
        images.ValueKind == JsonValueKind.Array && images.GetArrayLength() == expected.Length
        && images.EnumerateArray().Select((image, index) => image.ValueKind == JsonValueKind.String
            && string.Equals(image.GetString(), ModelToolImages.Base64(expected[index]), StringComparison.Ordinal)).All(match => match);
}
