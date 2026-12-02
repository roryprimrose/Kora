using System.Text;
using System.Text.Json;

using Kora.Core.Dependencies;

namespace Kora.Core.Mcp;

/// <summary>Exact model-proposed parameters, never MCP source or execution authority.</summary>
public sealed record ConversationMcpOperation(McpCapabilityKind Kind, string Identity, string Arguments)
{
    public static ConversationMcpOperation Read(JsonElement input)
    {
        var fields = input.EnumerateObject().ToArray();
        if (fields.Length != 3 || fields.Any(field => field.Name is not ("kind" or "identity" or "arguments")
            || field.Value.ValueKind != JsonValueKind.String)
            || !input.TryGetProperty("kind", out var kind)
            || !input.TryGetProperty("identity", out var identity)
            || !input.TryGetProperty("arguments", out var arguments))
        { throw new InvalidDataException("MCP requires an exact primitive, identity and JSON argument object."); }
        var primitive = kind.GetString() switch
        {
            "tool" => McpCapabilityKind.Tool,
            "resource" => McpCapabilityKind.Resource,
            "template" => McpCapabilityKind.ResourceTemplate,
            "prompt" => McpCapabilityKind.Prompt,
            _ => throw new InvalidDataException("The MCP primitive is unsupported."),
        };
        var id = identity.GetString()!;
        if (primitive == McpCapabilityKind.Resource) { McpCapabilityProtocol.ValidateUri(id); }
        else if (primitive == McpCapabilityKind.ResourceTemplate) { _ = new McpResourceTemplate(id); }
        else { McpToolSchema.ValidateName(id); }
        var json = arguments.GetString()!;
        using var document = ModelToolProtocol.ReadJson(Encoding.UTF8.GetBytes(json), McpToolSchema.MaximumArgumentsUtf8Bytes);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || primitive == McpCapabilityKind.Resource && document.RootElement.EnumerateObject().Any())
        { throw new InvalidDataException("MCP arguments require an object; exact resource reads require no parameters."); }
        return new(primitive, id, json);
    }

    public override string ToString() => nameof(ConversationMcpOperation);
}
