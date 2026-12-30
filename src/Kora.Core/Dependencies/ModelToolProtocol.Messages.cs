using System.Collections.Immutable;
using System.Text.Json;
using Kora.Core.Tools;

namespace Kora.Core.Dependencies;

public static partial class ModelToolProtocol
{
    public static ModelAssistantMessage ParseAssistant(ReadOnlySpan<byte> wire, bool clarificationAllowed = false,
        Mcp.McpModelTool? mcpTool = null, bool formsAllowed = false, ModelToolContext? context = null)
    {
        using var document = ReadJson(wire, TurnOutputUtf8Bytes(context?.Constraints));
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("kind", out var kind)
            || kind.ValueKind != JsonValueKind.String)
        { throw new InvalidDataException("An assistant message requires an exact kind."); }
        if (string.Equals(kind.GetString(), "answer", StringComparison.Ordinal))
        {
            RequireFields(root, "kind", "answer");
            var raw = ReadString(root, "answer");
            var proposal = context is null ? new Conversation.ConversationTitleProposal(raw, null,
                Conversation.ConversationTitleProposal.Outcome.NotRequested)
                : Conversation.ConversationTitleProposal.Read(context, raw);
            if (string.IsNullOrWhiteSpace(proposal.Answer)
                || JsonSerializer.SerializeToUtf8Bytes(new LocalModelResponse(proposal.Answer, null)).Length
                    > AnswerOutputUtf8Bytes(context?.Constraints))
            { throw new InvalidDataException("The complete final answer is empty or exceeds the host response limit."); }
            return new ModelFinalResponse(proposal.Answer, raw, proposal.Title, proposal.Status);
        }
        if (clarificationAllowed && string.Equals(kind.GetString(), "question", StringComparison.Ordinal))
        { return ReadQuestion(root, formsAllowed); }
        if (!string.Equals(kind.GetString(), "toolCalls", StringComparison.Ordinal))
        { throw new InvalidDataException("Unsupported assistant message kind."); }
        RequireFields(root, "kind", "calls");
        var calls = root.GetProperty("calls");
        if (calls.ValueKind != JsonValueKind.Array || calls.GetArrayLength() is < 1
            || calls.GetArrayLength() > MaximumCalls)
        { throw new InvalidDataException("The assistant tool-call count exceeds the finite limit."); }
        var result = ImmutableArray.CreateBuilder<ModelToolCall>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var call in calls.EnumerateArray())
        {
            RequireFields(call, "callId", "capabilityId", "input");
            var callId = ReadString(call, "callId");
            var capabilityId = ReadString(call, "capabilityId");
            if (!ValidCallId(callId) || !ids.Add(callId))
            { throw new InvalidDataException("Tool-call correlation must be unique bounded ASCII, not host identity."); }
            var input = call.GetProperty("input").GetRawText();
            if (mcpTool is not null)
            {
                if (!string.Equals(capabilityId, mcpTool.Id, StringComparison.Ordinal))
                { throw new InvalidDataException("The external capability is not in this exact request."); }
                new Mcp.McpToolSchema(mcpTool.InputSchema).ValidateArguments(input);
                result.Add(new(callId, capabilityId, input));
                continue;
            }
            var descriptor = ReadOnlyCapabilityCatalog.FindExact(capabilityId)
                ?? (string.Equals(capabilityId, SurfaceVisibilityTool.Id, StringComparison.Ordinal)
                    ? SurfaceVisibilityTool.Descriptor : null)
                ?? (string.Equals(capabilityId, NotifyUserTool.Id, StringComparison.Ordinal)
                    ? NotifyUserTool.Descriptor : null)
                ?? (string.Equals(capabilityId, SettingsNavigationTool.Id, StringComparison.Ordinal)
                    ? SettingsNavigationTool.Descriptor : null)
                ?? ProviderSettingsTools.FindExact(capabilityId)
                ?? MaintenanceTools.FindExact(capabilityId)
                ?? CustomizationDiscoveryTools.FindExact(capabilityId)
                ?? Network.LocalWebPageTool.FindExact(capabilityId)
                ?? (context?.Constraints?.Version == 3 ? Mcp.ConversationMcpTool.FindExact(capabilityId) : null)
                ?? (context?.Constraints?.Version == 3
                    ? Scripts.ConversationScriptTool.FindExact(capabilityId, TurnOutputUtf8Bytes(context.Constraints)) : null)
                ?? (string.Equals(capabilityId, SessionMetadataTool.Id, StringComparison.Ordinal)
                    ? context?.Constraints?.Version == 3
                        ? context.Tools.SingleOrDefault(tool => string.Equals(tool.Id, capabilityId, StringComparison.Ordinal))
                        : SessionMetadataTool.Descriptor
                    : null)
                ?? (string.Equals(capabilityId, SessionDiscoveryTool.Id, StringComparison.Ordinal)
                    ? SessionDiscoveryTool.Descriptor : null)
                ?? ScreenTools.FindExact(capabilityId);
            if (descriptor is null || descriptor.Availability != CapabilityAvailability.Available
                || !descriptor.CallerLanes.Contains(CapabilityLane.Execution)
                || context?.Constraints?.Version == 3 && !context.Tools.Any(tool => CapabilityReplyWire.IsExactDescriptor(tool, descriptor)))
            { throw new InvalidDataException("The requested capability is not in the available execution catalogue."); }
            if (CapabilityInputPolicy.Read(descriptor, input).DenialReason is not null)
            { throw new InvalidDataException("The complete capability input is not admitted."); }
            result.Add(new(callId, capabilityId, input));
        }
        return new ModelAssistantToolCalls(result.ToImmutable());
    }

    public static ModelToolResultMessage CreateToolResult(ModelToolCall call, CapabilityReply reply,
        Mcp.McpModelTool? mcpTool = null, ModelToolContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(reply);
        // A script result may use its turn's share of the reply budget; every other result keeps the shared bound.
        var resultLimit = string.Equals(call.CapabilityId, Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)
            ? TurnOutputUtf8Bytes(context?.Constraints) : MaximumOutputUtf8Bytes;
        if (reply.Outcome != CapabilityOutcome.Succeeded || string.IsNullOrWhiteSpace(reply.Reason)
            || CapabilityReplyWire.GetSerializedSize(reply) > resultLimit)
        { throw new InvalidDataException("The host tool result is invalid or exceeds its complete bound."); }
        if (reply.ResourceUse is not null && (mcpTool is not null || context?.Constraints?.Version != 3
            || !string.Equals(call.CapabilityId, SessionMetadataTool.Id, StringComparison.Ordinal)
                && !string.Equals(call.CapabilityId, Network.LocalWebPageTool.Descriptor.Id, StringComparison.Ordinal)
                && !string.Equals(call.CapabilityId, Mcp.ConversationMcpTool.Id, StringComparison.Ordinal)
                && !string.Equals(call.CapabilityId, Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)))
        { throw new InvalidDataException("Fresh resource correlation is confined to its captured conversation tool."); }
        if (mcpTool is null) { ValidateResult(call, reply, context: context); }
        else
        {
            new Mcp.McpToolSchema(mcpTool.InputSchema).ValidateArguments(call.InputJson);
            if (!string.Equals(call.CapabilityId, mcpTool.Id, StringComparison.Ordinal)
                || reply.Mcp is not { } external || !string.Equals(external.ToolId, call.CapabilityId, StringComparison.Ordinal)
                || external.SourceRevision.Length != 64 || external.SourceRevision.Any(character => !char.IsAsciiHexDigit(character))
                || external.ObservedAt.Offset != TimeSpan.Zero
                || reply.WebPage is not null || reply.Capabilities is not null || reply.Descriptor is not null
                || reply.Version is not null || reply.Readiness is not null || reply.Runtimes is not null || reply.Runtime is not null
                || reply.Sessions is not null || reply.Customizations is not null
                || reply.SessionMetrics is not null || reply.ProviderSettings is not null
                || reply.Maintenance is not null || reply.SessionMetadata is not null
                || reply.Screen is not null || !reply.Images.IsDefaultOrEmpty)
            { throw new InvalidDataException("The external result does not match its exact requested tool and provenance."); }
            ValidateText(external.Text);
            if (external.StructuredJson is { } structured)
            {
                using var inert = ReadJson(StrictUtf8.GetBytes(structured), Mcp.McpProtocol.MaximumResultUtf8Bytes);
                if (inert.RootElement.ValueKind != JsonValueKind.Object)
                { throw new InvalidDataException("External structured content requires an inert object."); }
            }
        }
        var wire = CapabilityReplyWire.Serialize(reply);
        using var document = ReadJson(wire, resultLimit);
        return new(call.CallId, call.CapabilityId, ImmutableArray.CreateRange(wire), reply.Images, reply.ResourceUse);
    }

    public static byte[] SerializeMessage(ModelToolMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) { WriteMessage(writer, message); }
        return stream.ToArray();
    }

    internal static bool ValidCallId(string id) =>
        id.Length is >= 1 and <= 64 && id.Any(character => char.IsAsciiLetterOrDigit(character) && character != '0')
        && id.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    private static void WriteMessage(Utf8JsonWriter writer, ModelToolMessage message)
    {
        writer.WriteStartObject();
        if (message is ModelFinalResponse final)
        {
            writer.WriteString("kind", "answer");
            writer.WriteString("answer", final.WireAnswer);
        }
        else if (message is ModelAssistantToolCalls assistant)
        {
            writer.WriteString("kind", "toolCalls");
            writer.WriteStartArray("calls");
            foreach (var call in assistant.Calls)
            {
                writer.WriteStartObject();
                writer.WriteString("callId", call.CallId);
                writer.WriteString("capabilityId", call.CapabilityId);
                writer.WritePropertyName("input");
                writer.WriteRawValue(call.InputJson);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        else if (message is ModelClarificationQuestion question)
        {
            writer.WriteString("kind", "question");
            writer.WriteString("prompt", question.Question.Prompt);
            if (question.Question.Fields is { } fields) { WriteFormFields(writer, fields); }
            else
            {
                writer.WriteStartArray("options");
                foreach (var label in question.Question.Options) { writer.WriteStringValue(label); }
                writer.WriteEndArray();
                if (question.CallId is not null || question.Question.Minimum != 1 || question.Question.Maximum != 1)
                {
                    writer.WriteNumber("minimum", question.Question.Minimum);
                    writer.WriteNumber("maximum", question.Question.Maximum);
                }
            }
            if (question.CallId is { } callId) { writer.WriteString("callId", callId); }
        }
        else if (message is ModelQuestionAnswerMessage answer)
        {
            writer.WriteString("kind", "clarificationAnswer");
            writer.WriteStartArray("choices");
            foreach (var choice in answer.Answer.Choices) { writer.WriteStringValue(choice); }
            writer.WriteEndArray();
            writer.WriteString("text", answer.Answer.Text);
            writer.WriteString("channel", answer.Channel.ToString());
            if (!answer.Answer.Fields.IsEmpty)
            {
                writer.WriteStartArray("fields");
                foreach (var field in answer.Answer.Fields)
                {
                    writer.WriteStartObject();
                    writer.WriteString("fieldId", field.FieldId);
                    writer.WriteString("text", field.Text);
                    writer.WriteString("choice", field.Choice);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
        }
        else
        {
            // The closed hierarchy's remaining concrete message is the host result.
            var result = (ModelToolResultMessage)message;
            writer.WriteString("kind", "toolResult");
            writer.WriteString("callId", result.CallId);
            writer.WriteString("capabilityId", result.CapabilityId);
            writer.WritePropertyName("result");
            writer.WriteRawValue(result.Result.AsSpan());
        }
        writer.WriteEndObject();
    }

    private static void ValidateHistory(ImmutableArray<ModelToolMessage> messages, bool clarificationAllowed, ModelToolContext context)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var callCount = 0;
        var questionSeen = false;
        var index = 0;
        while (index < messages.Length)
        {
            if (clarificationAllowed && !questionSeen && messages[index] is ModelClarificationQuestion)
            {
                if (((ModelClarificationQuestion)messages[index]).CallId is { } questionId && !ids.Add(questionId))
                { throw new InvalidDataException("Question tool correlation cannot reuse another call."); }
                ValidateReadOnlyQuestion(messages, ref index);
                questionSeen = true;
                continue;
            }
            if (messages[index++] is not ModelAssistantToolCalls assistant
                || assistant.Calls.Length > MaximumCalls - callCount)
            { throw new InvalidDataException("History must contain only complete serial tool exchanges."); }
            callCount += assistant.Calls.Length;
            foreach (var call in assistant.Calls)
            {
                if (!ids.Add(call.CallId) || index >= messages.Length
                    || messages[index++] is not ModelToolResultMessage result
                    || !string.Equals(result.CallId, call.CallId, StringComparison.Ordinal)
                    || !string.Equals(result.CapabilityId, call.CapabilityId, StringComparison.Ordinal))
                { throw new InvalidDataException("Tool results must correlate exactly once to the complete assistant message."); }
                if (result.ResourceUse is not null || context.Constraints?.Version == 3
                    && (string.Equals(call.CapabilityId, SessionMetadataTool.Id, StringComparison.Ordinal)
                        || string.Equals(call.CapabilityId, Network.LocalWebPageTool.Descriptor.Id, StringComparison.Ordinal)
                        || string.Equals(call.CapabilityId, Mcp.ConversationMcpTool.Id, StringComparison.Ordinal)
                        || string.Equals(call.CapabilityId, Scripts.ConversationScriptTool.Id, StringComparison.Ordinal)))
                {
                    if (result.ResourceUse is null)
                    { throw new InvalidDataException("Conversation resource history requires its original fresh-result binding."); }
                    result.ResourceUse.Validate(context, call.CapabilityId, result.Result.AsSpan());
                    CapabilityReply reply;
                    try
                    {
                        reply = JsonSerializer.Deserialize<CapabilityReply>(result.Result.AsSpan(), RetainedResultOptions)
                            ?? throw new InvalidDataException("Conversation resource history cannot contain a null result.");
                    }
                    catch (JsonException exception)
                    { throw new InvalidDataException("Conversation resource history has malformed result bytes.", exception); }
                    ValidateResult(call, reply with { ResourceUse = result.ResourceUse }, context: context);
                }
            }
        }
    }
}
