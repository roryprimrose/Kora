using System.Text;
using System.Text.Json;
using Kora.Core.Dependencies;

namespace Kora.Windows.Dependencies;

/// <summary>Strict projection of one buffered Copilot physical exchange; this parser grants no execution authority.</summary>
internal static class CopilotToolTransport
{
    internal enum ValidationFailure
    {
        Read, Cancelled, ExchangeState, UnsupportedMedia, Projection, StreamFailure, MissingCompletion,
        TrailingData, NativeOutputLimit, CanonicalOutputLimit, RepeatedQuestion, CallLimit, RepeatedCallId,
    }

    internal static (ModelAssistantMessage Message, int NativeBytes) Parse(
        byte[] bytes, string path, string? mediaType, ModelToolRequest request, ref ValidationFailure failure)
    {
        failure = ValidationFailure.Projection;
        try
        {
            if (path is not "/responses" && bytes.Length > request.Budget.OutputUtf8Bytes)
            {
                failure = ValidationFailure.NativeOutputLimit;
                throw new InvalidDataException("Copilot chat completion exceeds the current exchange.");
            }
            if (string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
            { return ParseStream(bytes, path, request, ref failure); }
            if (!string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase))
            {
                failure = ValidationFailure.UnsupportedMedia;
                throw new InvalidDataException("Copilot requires bounded JSON or SSE.");
            }
            using var document = Read(bytes);
            return path switch
            {
                "/chat/completions" => (ParseChoice(document.RootElement.GetProperty("choices"), request), bytes.Length),
                "/responses" => ParseResponse(document.RootElement, request, ref failure),
                _ => throw new InvalidDataException("Copilot response endpoint is not admitted."),
            };
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException
            or ArgumentException or DecoderFallbackException)
        { throw new InvalidDataException("Copilot response cannot be projected as one complete host message.", exception); }
    }

    private static ModelAssistantMessage ParseChoice(JsonElement choices, ModelToolRequest request)
    {
        if (choices.GetArrayLength() != 1) { throw new InvalidDataException("Copilot requires one complete choice."); }
        var choice = choices[0];
        var message = choice.GetProperty("message");
        if (message.GetProperty("role").GetString() is not "assistant")
        { throw new InvalidDataException("Copilot returned a foreign message role."); }
        if (choice.GetProperty("finish_reason").GetString() is "tool_calls")
        {
            var calls = message.GetProperty("tool_calls").EnumerateArray().Select(call =>
            {
                if (call.GetProperty("type").GetString() is not "function")
                { throw new InvalidDataException("Copilot returned a native tool."); }
                var function = call.GetProperty("function");
                return (call.GetProperty("id").GetString()!, function.GetProperty("name").GetString()!,
                    function.GetProperty("arguments").GetString()!);
            }).ToArray();
            return ProjectCalls(calls, request);
        }
        if (choice.GetProperty("finish_reason").GetString() is not "stop"
            || message.TryGetProperty("tool_calls", out var extra) && extra.ValueKind != JsonValueKind.Null)
        { throw new InvalidDataException("Copilot response is incomplete or ambiguous."); }
        return Answer(message.GetProperty("content").GetString(), request);
    }

    private static (ModelAssistantMessage Message, int NativeBytes) ParseResponse(JsonElement root, ModelToolRequest request,
        ref ValidationFailure failure)
    {
        if (root.GetProperty("status").GetString() is not "completed")
        { throw new InvalidDataException("Copilot response is incomplete."); }
        // The completed output is authoritative. SSE also carries progress, repeated deltas and envelope metadata.
        var output = root.GetProperty("output");
        var nativeBytes = Encoding.UTF8.GetByteCount(output.GetRawText());
        if (nativeBytes > request.Budget.OutputUtf8Bytes)
        {
            failure = ValidationFailure.NativeOutputLimit;
            throw new InvalidDataException("Copilot output exceeds the current exchange.");
        }
        var calls = new List<(string, string, string)>();
        var text = new StringBuilder();
        foreach (var item in output.EnumerateArray())
        {
            switch (item.GetProperty("type").GetString())
            {
                case "reasoning":
                    ValidateReasoning(item);
                    break;
                case "function_call":
                    calls.Add((item.GetProperty("call_id").GetString()!, item.GetProperty("name").GetString()!,
                        item.GetProperty("arguments").GetString()!));
                    break;
                case "message":
                    if (item.GetProperty("role").GetString() is not "assistant"
                        || item.GetProperty("status").GetString() is not "completed")
                    { throw new InvalidDataException("Copilot returned a foreign or incomplete message."); }
                    foreach (var content in item.GetProperty("content").EnumerateArray())
                    {
                        if (content.GetProperty("type").GetString() is not "output_text")
                        { throw new InvalidDataException("Copilot returned unsupported content."); }
                        text.Append(content.GetProperty("text").GetString());
                    }
                    break;
                default: throw new InvalidDataException("Copilot returned an unsupported output item.");
            }
        }
        return (calls.Count == 0 ? Answer(text.ToString(), request) : ProjectCalls(calls, request), nativeBytes);
    }

    private static void ValidateReasoning(JsonElement item)
    {
        if (item.EnumerateObject().Any(field => field.Name is not ("type" or "id" or "status" or "summary" or "content" or "encrypted_content"))
            || string.IsNullOrWhiteSpace(item.GetProperty("id").GetString())
            || item.TryGetProperty("status", out var status) && status.GetString() is not (null or "completed")
            || item.TryGetProperty("encrypted_content", out var encrypted) && encrypted.ValueKind is not (JsonValueKind.Null or JsonValueKind.String)
            || !TextBlocks(item.GetProperty("summary"), "summary_text")
            || item.TryGetProperty("content", out var content) && content.ValueKind != JsonValueKind.Null && !TextBlocks(content, "reasoning_text"))
        { throw new InvalidDataException("Copilot returned an invalid reasoning item."); }

        static bool TextBlocks(JsonElement blocks, string type) => blocks.EnumerateArray().All(block =>
            block.EnumerateObject().Count() == 2 && string.Equals(block.GetProperty("type").GetString(), type, StringComparison.Ordinal)
            && block.GetProperty("text").ValueKind == JsonValueKind.String);
    }

    private static ModelAssistantMessage ProjectCalls(IReadOnlyCollection<(string Id, string Name, string Arguments)> calls,
        ModelToolRequest request)
    {
        if (calls.Count is < 1 || calls.Count > ModelToolProtocol.MaximumCalls)
        { throw new InvalidDataException("Copilot returned an unbounded batch."); }
        if (calls.Any(call => call.Name is ModelToolProtocol.AskUserToolName))
        {
            if (!request.ClarificationAllowed || calls.Count != 1)
            { throw new InvalidDataException("Copilot clarification must be one isolated admitted call."); }
            var call = calls.Single();
            return ModelToolProtocol.ParseAskUser(Encoding.UTF8.GetBytes(Unwrap(call.Arguments)), call.Id);
        }
        return ModelToolProtocol.ParseAssistant(JsonSerializer.SerializeToUtf8Bytes(new
        {
            kind = "toolCalls",
            calls = calls.Select(call =>
            {
                var descriptor = request.Context.Tools.SingleOrDefault(tool => string.Equals(Name(tool.Id), call.Name, StringComparison.Ordinal))
                    ?? throw new InvalidDataException("Copilot proposed an unavailable tool.");
                using var input = Read(Encoding.UTF8.GetBytes(Unwrap(call.Arguments)));
                return new { callId = call.Id, capabilityId = descriptor.Id, input = input.RootElement.Clone() };
            }),
        }), context: request.Context);
    }

    private static string Unwrap(string arguments)
    {
        using var document = Read(Encoding.UTF8.GetBytes(arguments));
        if (document.RootElement.EnumerateObject().Count() != 1)
        { throw new InvalidDataException("Copilot callback arguments are not exact."); }
        return document.RootElement.GetProperty("input").GetString()
            ?? throw new InvalidDataException("Copilot callback input is missing.");
    }

    private static ModelAssistantMessage Answer(string? text, ModelToolRequest request) =>
        ModelToolProtocol.ParseAssistant(JsonSerializer.SerializeToUtf8Bytes(new { kind = "answer", answer = text }),
            context: request.Context);

    private static (ModelAssistantMessage Message, int NativeBytes) ParseStream(byte[] bytes, string path, ModelToolRequest request,
        ref ValidationFailure failure)
    {
        var text = new UTF8Encoding(false, true).GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal);
        var frames = text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        var answer = new StringBuilder();
        var calls = new SortedDictionary<int, (string Id, string Name, StringBuilder Arguments)>();
        string? finish = null;
        var done = false;
        (ModelAssistantMessage Message, int NativeBytes)? completed = null;
        foreach (var frame in frames)
        {
            var data = string.Join("\n", frame.Split('\n')
                .Where(line => line.StartsWith("data:", StringComparison.Ordinal))
                .Select(line => line[5..].TrimStart(' ')));
            if (data.Length == 0) { continue; }
            if (done)
            {
                failure = ValidationFailure.TrailingData;
                throw new InvalidDataException("Copilot sent content after the stream terminator.");
            }
            // A transport terminator may follow response.completed, but cannot replace it.
            if (string.Equals(data, "[DONE]", StringComparison.Ordinal)) { done = true; continue; }
            if (completed is not null)
            {
                failure = ValidationFailure.TrailingData;
                throw new InvalidDataException("Copilot sent content after completion.");
            }
            using var document = Read(Encoding.UTF8.GetBytes(data));
            var root = document.RootElement;
            if (string.Equals(path, "/responses", StringComparison.Ordinal))
            {
                var type = root.GetProperty("type").GetString();
                if (type is "response.completed") { completed = ParseResponse(root.GetProperty("response"), request, ref failure); }
                else if (type is "response.failed" or "response.incomplete" or "error")
                {
                    failure = ValidationFailure.StreamFailure;
                    throw new InvalidDataException("Copilot stream failed.");
                }
                continue;
            }
            if (!string.Equals(path, "/chat/completions", StringComparison.Ordinal))
            { throw new InvalidDataException("Copilot response endpoint is not admitted."); }
            var choices = root.GetProperty("choices");
            if (choices.GetArrayLength() == 0) { continue; }
            if (choices.GetArrayLength() != 1 || finish is not null)
            { throw new InvalidDataException("Copilot stream has ambiguous choices."); }
            var choice = choices[0];
            if (choice.GetProperty("index").GetInt32() != 0)
            { throw new InvalidDataException("Copilot stream selected another choice."); }
            var delta = choice.GetProperty("delta");
            if (delta.TryGetProperty("role", out var role) && role.GetString() is not "assistant")
            { throw new InvalidDataException("Copilot stream returned a foreign message."); }
            if (delta.TryGetProperty("content", out var content) && content.ValueKind != JsonValueKind.Null)
            { answer.Append(content.GetString()); }
            if (delta.TryGetProperty("tool_calls", out var tools))
            {
                foreach (var call in tools.EnumerateArray())
                {
                    var index = call.GetProperty("index").GetInt32();
                    if (index < 0 || index >= ModelToolProtocol.MaximumCalls)
                    { throw new InvalidDataException("Copilot stream has an unbounded call index."); }
                    if (!calls.TryGetValue(index, out var parts)) { parts = (string.Empty, string.Empty, new()); }
                    if (call.TryGetProperty("id", out var id))
                    {
                        if (parts.Id.Length != 0) { throw new InvalidDataException("Copilot stream replaced a call ID."); }
                        parts.Id = id.GetString()!;
                    }
                    if (call.TryGetProperty("type", out var toolType) && toolType.GetString() is not "function")
                    { throw new InvalidDataException("Copilot stream returned a native tool."); }
                    if (call.TryGetProperty("function", out var function))
                    {
                        if (function.TryGetProperty("name", out var name))
                        {
                            if (parts.Name.Length != 0) { throw new InvalidDataException("Copilot stream replaced a tool name."); }
                            parts.Name = name.GetString()!;
                        }
                        if (function.TryGetProperty("arguments", out var arguments)) { parts.Arguments.Append(arguments.GetString()); }
                    }
                    calls[index] = parts;
                }
            }
            if (choice.TryGetProperty("finish_reason", out var reason) && reason.ValueKind != JsonValueKind.Null)
            { finish = reason.GetString(); }
        }
        if (completed is { } terminal) { return terminal; }
        if (!done || path is "/responses")
        {
            failure = ValidationFailure.MissingCompletion;
            throw new InvalidDataException("Copilot stream did not complete.");
        }
        if (finish is "stop" && calls.Count == 0) { return (Answer(answer.ToString(), request), bytes.Length); }
        if (finish is not "tool_calls" || calls.Keys.Where((index, ordinal) => index != ordinal).Any())
        { throw new InvalidDataException("Copilot stream did not return one complete batch."); }
        return (ProjectCalls(calls.Values.Select(call => (call.Id, call.Name, call.Arguments.ToString())).ToArray(), request), bytes.Length);
    }

    internal static bool ResultsMatch(CopilotTransmission transmission, ModelToolRequest request)
    {
        try
        {
            using var document = Read(transmission.Body.AsSpan());
            var root = document.RootElement;
            var responses = string.Equals(transmission.Destination.AbsolutePath, "/responses", StringComparison.Ordinal);
            var messages = root.GetProperty(responses ? "input" : "messages");
            var results = messages.EnumerateArray().Where(item => responses
                ? item.TryGetProperty("type", out var type) && type.GetString() is "function_call_output"
                : item.TryGetProperty("role", out var role) && role.GetString() is "tool").ToArray();
            var expected = request.Messages.Where(message => message is ModelToolResultMessage or ModelQuestionAnswerMessage).ToArray();
            var images = new List<string>();
            ReadImages(messages, images);
            return images.SequenceEqual(ModelToolImages.Collect(request.Messages)
                .Select(image => "data:image/png;base64," + ModelToolImages.Base64(image)), StringComparer.Ordinal)
                && results.Length == expected.Length && results.Where((item, index) =>
            {
                var id = expected[index] is ModelToolResultMessage tool ? tool.CallId
                    : ((ModelQuestionAnswerMessage)expected[index]).Question.CallId;
                var text = expected[index] is ModelToolResultMessage result ? Encoding.UTF8.GetString(result.Result.AsSpan())
                    : Encoding.UTF8.GetString(ModelToolProtocol.SerializeMessage(expected[index]));
                return !string.Equals(item.GetProperty(responses ? "call_id" : "tool_call_id").GetString(), id, StringComparison.Ordinal)
                    || !string.Equals(ResultText(item.GetProperty(responses ? "output" : "content")), text, StringComparison.Ordinal);
            }).Any() == false;
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
        { return false; }
    }

    private static string? ResultText(JsonElement content)
    {
        if (content.ValueKind == JsonValueKind.String) { return content.GetString(); }
        var text = new StringBuilder();
        foreach (var block in content.EnumerateArray())
        {
            switch (block.GetProperty("type").GetString())
            {
                case "text":
                case "input_text": text.Append(block.GetProperty("text").GetString()); break;
                case "image_url":
                case "input_image": break;
                default: throw new InvalidDataException("Copilot tool result contains unsupported content.");
            }
        }
        return text.ToString();
    }

    private static void ReadImages(JsonElement element, List<string> images)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) { ReadImages(item, images); }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("type", out var type) && type.GetString() is "image_url" or "input_image")
            {
                var image = element.GetProperty("image_url");
                images.Add((image.ValueKind == JsonValueKind.String ? image.GetString() : image.GetProperty("url").GetString())
                    ?? throw new InvalidDataException("Copilot image URL is missing."));
                return;
            }
            foreach (var property in element.EnumerateObject()) { ReadImages(property.Value, images); }
        }
    }

    internal static bool SameQuestion(ModelClarificationQuestion question, string input)
    {
        var observed = ModelToolProtocol.ParseAskUser(Encoding.UTF8.GetBytes(input), question.CallId!);
        return ModelToolProtocol.SerializeMessage(observed).AsSpan().SequenceEqual(ModelToolProtocol.SerializeMessage(question));
    }

    internal static bool SameInput(string expected, string actual)
    {
        using var left = Read(Encoding.UTF8.GetBytes(expected));
        using var right = Read(Encoding.UTF8.GetBytes(actual));
        return JsonElement.DeepEquals(left.RootElement, right.RootElement);
    }

    private static JsonDocument Read(ReadOnlySpan<byte> bytes)
    {
        var document = JsonDocument.Parse(new UTF8Encoding(false, true).GetString(bytes));
        try { Unique(document.RootElement); return document; }
        catch { document.Dispose(); throw; }
    }

    private static void Unique(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in element.EnumerateObject())
            {
                if (!names.Add(field.Name)) { throw new InvalidDataException("Copilot JSON contains duplicate fields."); }
                Unique(field.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        { foreach (var item in element.EnumerateArray()) { Unique(item); } }
    }

    private static string Name(string capability) => string.Equals(capability, Kora.Core.Tools.NotifyUserTool.Id, StringComparison.Ordinal)
        ? capability : "kora_" + capability.Replace('.', '_');
}
