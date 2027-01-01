using System.Text;
using System.Text.Json;
using Anthropic.Models.Messages;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Microsoft.Extensions.AI;

namespace Kora.Windows.Dependencies;

/// <summary>Maps validated MEAI content to inert Claude names/results and declarations, never tool execution.</summary>
internal static class ClaudeToolMessages
{
    internal static string Name(string id) => string.Equals(id, NotifyUserTool.Id, StringComparison.Ordinal) ? id : "kora_" + id.Replace('.', '_');

    internal static List<ChatMessage> CreateMessages(ModelToolRequest request, bool includeSensitiveData = true)
    {
        ModelToolChatMessages.Validate(request.Context, request.Messages, request.ChatMessages);
        List<ChatMessage> messages = [new(ChatRole.System, SensitiveDataInstruction.ApplyTo(request.Context.SystemPolicy, includeSensitiveData))];
        foreach (var message in request.ChatMessages)
        {
            foreach (var content in message.Contents)
            {
                AIContent native = content switch
                {
                    TextContent text => new TextContent(text.Text),
                    FunctionCallContent call => new FunctionCallContent(call.CallId,
                        string.Equals(call.Name, ModelToolProtocol.AskUserToolName, StringComparison.Ordinal) ? call.Name : Name(call.Name),
                        call.Arguments),
                    FunctionResultContent { Result: ModelToolResultMessage result } function =>
                        new FunctionResultContent(function.CallId, ResultContent(result)),
                    FunctionResultContent { Result: ModelQuestionAnswerMessage answer } function =>
                        new FunctionResultContent(function.CallId, ModelToolChatMessages.Text(answer)),
                    _ => throw new InvalidDataException("Only validated package history can enter Claude."),
                };
                if (messages.Count == 1 && message.Role == ChatRole.User && native is TextContent
                    && Kora.Core.Conversation.HostedConversationHistoryContext.Supports(request.Context))
                { native = new TextContent(Kora.Core.Conversation.HostedConversationHistoryContext.NativeInput(request.Context)); }
                if (messages[^1].Role == message.Role) { messages[^1].Contents.Add(native); }
                else { messages.Add(new(message.Role, [native])); }
            }
        }
        return messages;
    }

    /// <summary>Text-only results stay a string; screenshots become native base64 PNG blocks after the exact text.</summary>
    private static object ResultContent(ModelToolResultMessage result)
    {
        var text = Encoding.UTF8.GetString(result.Result.AsSpan());
        if (result.Images.IsEmpty) { return text; }
        List<Block> blocks = [new TextBlockParam { Text = text }];
        blocks.AddRange(result.Images.Select(image => (Block)new ImageBlockParam
        {
            Source = new Base64ImageSource { Data = ModelToolImages.Base64(image), MediaType = MediaType.ImagePng },
        }));
        return new ToolResultBlockParamContent(blocks);
    }

    /// <summary>
    /// Admits exactly the canonical screenshots inside their own tool results, returning their physical byte count.
    /// Any other image block, altered data or media type, or missing image fails closed.
    /// </summary>
    internal static int ValidateImages(JsonElement root, IEnumerable<ModelToolMessage> history)
    {
        var expected = history.OfType<ModelToolResultMessage>().Where(result => !result.Images.IsEmpty)
            .ToDictionary(result => result.CallId, result => result.Images, StringComparer.Ordinal);
        var admitted = 0;
        var bytes = 0;
        foreach (var message in root.GetProperty("messages").EnumerateArray())
        {
            if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) { continue; }
            foreach (var block in content.EnumerateArray())
            {
                if (block.ValueKind != JsonValueKind.Object || !block.TryGetProperty("type", out var type)
                    || type.GetString() is not "tool_result" || !block.TryGetProperty("content", out var result)
                    || result.ValueKind != JsonValueKind.Array)
                { continue; }
                var images = result.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object
                    && item.TryGetProperty("type", out var itemType) && itemType.GetString() is "image").ToArray();
                if (images.Length == 0) { continue; }
                if (!block.TryGetProperty("tool_use_id", out var id) || id.ValueKind != JsonValueKind.String
                    || !expected.Remove(id.GetString()!, out var canonical) || images.Length != canonical.Length)
                { throw new InvalidDataException("Claude screenshots are admitted only on their exact host tool result."); }
                for (var index = 0; index < images.Length; index++)
                {
                    if (!ExactImage(images[index], canonical[index]))
                    { throw new InvalidDataException("Claude screenshot differs from the exact host image."); }
                    bytes = checked(bytes + images[index].GetRawText().Length);
                }
                admitted += images.Length;
            }
        }
        if (expected.Count != 0 || CountImages(root) != admitted)
        { throw new InvalidDataException("Claude request omitted or added screenshots outside exact host tool results."); }
        return bytes;
    }

    private static bool ExactImage(JsonElement block, Kora.Core.Screen.CapturedScreenImage image) =>
        block.EnumerateObject().Count() == 2
        && block.TryGetProperty("source", out var source) && source.ValueKind == JsonValueKind.Object
        && source.EnumerateObject().Count() == 3
        && source.TryGetProperty("type", out var type) && type.GetString() is "base64"
        && source.TryGetProperty("media_type", out var media) && media.GetString() is Kora.Core.Screen.ScreenImageBounds.MediaType
        && source.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.String
        && string.Equals(data.GetString(), ModelToolImages.Base64(image), StringComparison.Ordinal);

    private static int CountImages(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => (element.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String
            && type.GetString() is "image" ? 1 : 0) + element.EnumerateObject().Sum(property => CountImages(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().Sum(CountImages),
        _ => 0,
    };


    internal static bool QuestionAvailable(ModelToolRequest request) =>
        request.ClarificationAllowed && (request.Context.ToolMode == ModelToolMode.InteractiveConversation
            ? !request.Messages.OfType<ModelClarificationQuestion>().Any() : request.Messages.IsEmpty);

    internal static List<AITool> CreateTools(ModelToolRequest request) =>
        CreateTools(request.Context.Tools, request.ClarificationAllowed
            && (request.Context.ToolMode != ModelToolMode.InteractiveConversation || QuestionAvailable(request)));

    internal static List<AITool> CreateTools(IReadOnlyList<CapabilityDescriptor> descriptors, bool questionAllowed)
    {
        List<AITool> tools = [];
        if (questionAllowed)
        {
            using var question = JsonDocument.Parse(ModelToolProtocol.AskUserInputSchema);
            tools.Add(Declaration(ModelToolProtocol.AskUserToolName, ModelToolProtocol.AskUserDescription, question.RootElement));
        }
        foreach (var descriptor in descriptors)
        {
            using var memory = new MemoryStream();
            using (var writer = new Utf8JsonWriter(memory))
            { CapabilityInputSchema.Write(writer, descriptor, includeEmptyRequired: true, boundedOffset: true); }
            using var schema = JsonDocument.Parse(memory.ToArray());
            tools.Add(Declaration(Name(descriptor.Id), string.Equals(descriptor.Id, NotifyUserTool.Id, StringComparison.Ordinal) ? NotifyUserTool.Policy
                : string.Equals(descriptor.Id, SurfaceVisibilityTool.Id, StringComparison.Ordinal) ? SurfaceVisibilityTool.Policy
                : descriptor.Effect == CapabilityEffect.NativePresentation
                ? SettingsNavigationTool.ModelPolicy
                : ScreenTools.FindExact(descriptor.Id) is not null ? ScreenTools.Description(descriptor.Id)
                : descriptor.Effect == CapabilityEffect.ReviewedScriptRun ? Kora.Core.Scripts.ConversationScriptTool.Describe(descriptor)
                : "Host-owned read-only observation: " + descriptor.Id, schema.RootElement));
        }
        return tools;
    }

    private static AITool Declaration(string name, string description, JsonElement schema) =>
        new ToolUnion(new Tool
        {
            Name = name, Description = description,
            InputSchema = new InputSchema(schema.EnumerateObject().ToDictionary(property => property.Name,
                property => property.Value.Clone(), StringComparer.Ordinal)),
        }).AsAITool();

    internal static void Validate(byte[] bytes, ProviderProfileTuple profile, int outputLimit, int inputLimit,
        ModelToolRequest request)
    {
        using var json = ClaudeMessagesRuntime.Parse(bytes);
        var root = json.RootElement;
        if (root.GetProperty("stop_reason").GetString() is "end_turn")
        {
            _ = ClaudeMessagesRuntime.ParseAnswer(bytes, profile, outputLimit, inputLimit,
                ModelToolProtocol.AnswerOutputUtf8Bytes(request.Context.Constraints));
            return;
        }
        ClaudeMessagesRuntime.ValidateMessage(root, profile, outputLimit, inputLimit, "tool_use");
        var content = root.GetProperty("content");
        if (content.ValueKind != JsonValueKind.Array || content.GetArrayLength() is < 1 or > 6
            || QuestionAvailable(request) && request.Context.ToolMode != ModelToolMode.InteractiveConversation
                && content.GetArrayLength() != 1)
        { throw new InvalidDataException("Claude proposals exceed the admitted whole-batch bound."); }
        foreach (var block in content.EnumerateArray())
        {
            if (block.EnumerateObject().Count() != 4 || block.GetProperty("type").GetString() is not "tool_use"
                || block.GetProperty("id").ValueKind != JsonValueKind.String
                || block.GetProperty("input").ValueKind != JsonValueKind.Object)
            { throw new InvalidDataException("Only exact client tool proposals are admitted."); }
            var name = block.GetProperty("name").GetString();
            if (name is ModelToolProtocol.AskUserToolName
                ? !QuestionAvailable(request) || content.GetArrayLength() != 1
                : QuestionAvailable(request) && request.Context.ToolMode != ModelToolMode.InteractiveConversation
                    || !request.Context.Tools.Any(tool => string.Equals(Name(tool.Id), name, StringComparison.Ordinal)))
            { throw new InvalidDataException("Claude proposed a tool outside the advertised subset."); }
        }
    }

    internal static ModelAssistantMessage Parse(ChatResponse response, ModelToolRequest request)
    {
        if (response.Messages.Count != 1 || response.Messages[0].Role != ChatRole.Assistant)
        { throw new InvalidDataException("SDK returned an unsupported assistant message."); }
        var content = response.Messages[0].Contents;
        if (response.FinishReason == ChatFinishReason.Stop && content.All(item => item is TextContent))
        {
            return ModelToolProtocol.ParseAssistant(JsonSerializer.SerializeToUtf8Bytes(new
            { kind = "answer", answer = response.Text }), context: request.Context);
        }
        if (response.FinishReason != ChatFinishReason.ToolCalls || content.Count is < 1 or > 6
            || content.Any(item => item is not FunctionCallContent))
        { throw new InvalidDataException("SDK returned unsupported tool proposals."); }
        var calls = content.OfType<FunctionCallContent>().ToArray();
        if (calls.Any(call => call.Name is ModelToolProtocol.AskUserToolName))
        {
            if (!QuestionAvailable(request) || calls.Length != 1)
            { throw new InvalidDataException("A hosted clarification must be one isolated question."); }
            return ModelToolProtocol.ParseAskUser(JsonSerializer.SerializeToUtf8Bytes(ToolInput(calls[0])), calls[0].CallId);
        }
        if (QuestionAvailable(request) && request.Context.ToolMode != ModelToolMode.InteractiveConversation)
        { throw new InvalidDataException("A dedicated hosted clarification cannot acquire observations."); }
        return ModelToolProtocol.ParseAssistant(JsonSerializer.SerializeToUtf8Bytes(new
        {
            kind = "toolCalls",
            calls = calls.Select(call => new
            {
                callId = call.CallId,
                capabilityId = request.Context.Tools.SingleOrDefault(tool => string.Equals(Name(tool.Id), call.Name, StringComparison.Ordinal))?.Id
                    ?? throw new InvalidDataException("SDK proposed a tool outside the advertised subset."),
                input = ToolInput(call),
            }),
        }), context: request.Context);
    }

    private static IReadOnlyDictionary<string, JsonElement> ToolInput(FunctionCallContent call)
    {
        if (call.RawRepresentation is not ToolUseBlock native
            || !string.Equals(native.ID, call.CallId, StringComparison.Ordinal)
            || !string.Equals(native.Name, call.Name, StringComparison.Ordinal))
        { throw new InvalidDataException("SDK tool projection lost the exact native proposal."); }
        return native.Input;
    }
}
