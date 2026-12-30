using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kora.Core.Tools;

namespace Kora.Core.Dependencies;

public static partial class ModelToolProtocol
{
    internal const int ConversationContextVersion = 2;
    internal const int ConversationResourceContextVersion = 3;
    private static readonly IReadOnlyList<CapabilityDescriptor> ConversationTools = Array.AsReadOnly(
        ReadOnlyCapabilityCatalog.Descriptors.Append(SettingsNavigationTool.Descriptor)
            .Append(SurfaceVisibilityTool.Descriptor)
            .Append(NotifyUserTool.Descriptor).Concat(ScreenTools.Descriptors).ToArray());
    private static readonly JsonSerializerOptions ContextOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
    };

    public static ModelToolContext ReadContext(ReadOnlySpan<byte> wire, ModelTurnProvenance provenance)
    {
        ValidateProvenance(provenance);
        using var document = ReadJson(wire, MaximumInputUtf8Bytes);
        var compact = document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("ContextVersion", out _);
        if (compact)
        {
            RequireFields(document.RootElement, "ContextVersion", "SystemPolicy", "UserRequest", "Evidence",
                "ToolMode", "Tools", "MaximumOutputUtf8Bytes", "Constraints", "ToolCatalogueDigest");
        }
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("OutputFormat", out _))
        { RequireFields(document.RootElement, "SystemPolicy", "UserRequest", "Evidence", "ToolMode", "Tools", "MaximumOutputUtf8Bytes", "OutputFormat"); }
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("WebPages", out _))
        {
            RequireFields(document.RootElement, "SystemPolicy", "UserRequest", "Evidence", "ToolMode", "Tools", "MaximumOutputUtf8Bytes", "WebPages");
            RequireFields(document.RootElement.GetProperty("WebPages"), "Destinations");
        }
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("McpTool", out _))
        { RequireFields(document.RootElement, "SystemPolicy", "UserRequest", "Evidence", "ToolMode", "Tools", "MaximumOutputUtf8Bytes", "McpTool"); }
        else if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("Constraints", out _))
        { RequireFields(document.RootElement, "SystemPolicy", "UserRequest", "Evidence", "ToolMode", "Tools", "MaximumOutputUtf8Bytes", "Constraints"); }
        else
        { RequireFields(document.RootElement, "SystemPolicy", "UserRequest", "Evidence", "ToolMode", "Tools", "MaximumOutputUtf8Bytes"); }
        ContextContent content;
        try
        {
            // RequireFields has already established an object; the fixed serializer has no null-producing converter.
            content = compact ? ReadCompactContext(document.RootElement)
                : document.RootElement.Deserialize<ContextContent>(ContextOptions)!;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        { throw new InvalidDataException("The host context has invalid typed fields.", exception); }
        var tools = content.Constraints?.GetTools(content.ToolMode) ?? GetTools(content.ToolMode);
        _ = ModelOutputSchemas.GetSchema(content.OutputFormat);
        if (content.SystemPolicy is null || content.UserRequest is null || content.Evidence is null
            || content.Constraints?.Version == 3 && !compact
            || content.OutputFormat != ModelOutputFormat.Text
                && (content.ToolMode != ModelToolMode.None
                    || provenance.Selection.Provider != ModelProviderIdentity.Ollama)
            || (content.ToolMode == ModelToolMode.McpReadOnly) != (content.McpTool is not null)
            || content.WebPages is not null && content.ToolMode != ModelToolMode.LocalWebPage
            || content.Tools is null || content.MaximumOutputUtf8Bytes != AnswerOutputUtf8Bytes(content.Constraints)
            || content.Tools.Length != tools.Count
            || content.Tools.Where((descriptor, index) => descriptor is null
                || !CapabilityReplyWire.IsExactDescriptor(descriptor, tools[index])).Any())
        { throw new InvalidDataException("The complete host context or catalogue does not match the admitted protocol."); }
        var evidence = ModelContextEnvelope.ValidateContent(provenance.Request, content.SystemPolicy,
            content.UserRequest, content.Evidence);
        if (content.ToolMode == ModelToolMode.HostedClarification
            && (provenance.Selection.Provider != ModelProviderIdentity.Claude || !evidence.IsEmpty))
        { throw new InvalidDataException("Hosted clarification requires its explicit Claude operation without source evidence."); }
        return new(provenance, content.SystemPolicy, content.UserRequest, evidence, content.ToolMode,
            ImmutableArray.CreateRange(wire.ToArray()), content.Constraints, content.McpTool, content.WebPages, content.OutputFormat)
        { SessionTitleNonce = Conversation.ConversationTitleProposal.ReadNonce(content.SystemPolicy, provenance.Request) };
    }

    // References bind every descriptor field, not just IDs or schema versions.
    internal static string GetCatalogueDigest(IReadOnlyList<CapabilityDescriptor> tools) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(tools)));

    private static ContextContent ReadCompactContext(JsonElement root)
    {
        var compact = root.Deserialize<CompactContextContent>(ContextOptions)!;
        var expectedVersion = compact.Constraints?.Version == 3
            ? ConversationResourceContextVersion : ConversationContextVersion;
        if (compact.ContextVersion != expectedVersion || compact.ToolMode != ModelToolMode.InteractiveConversation)
        { throw new InvalidDataException("The compact context requires its exact versioned conversation mode."); }
        var tools = compact.Constraints?.GetTools(compact.ToolMode) ?? GetTools(compact.ToolMode);
        if (compact.Tools is null || compact.Tools.Length != tools.Count
            || compact.Tools.Where((id, index) => !string.Equals(id, tools[index].Id, StringComparison.Ordinal)).Any()
            || !string.Equals(compact.ToolCatalogueDigest, GetCatalogueDigest(tools), StringComparison.Ordinal))
        { throw new InvalidDataException("The compact catalogue references do not match the exact host descriptors."); }
        return new(compact.SystemPolicy, compact.UserRequest, compact.Evidence, compact.ToolMode,
            tools.ToArray(), compact.MaximumOutputUtf8Bytes, compact.Constraints);
    }

    public static IReadOnlyList<CapabilityDescriptor> GetTools(ModelToolMode mode) => mode switch
    {
        ModelToolMode.ReadOnly => ReadOnlyCapabilityCatalog.Descriptors,
        ModelToolMode.InteractiveConversation => ConversationTools,
        ModelToolMode.ProviderSettings => ProviderSettingsTools.Descriptors,
        ModelToolMode.ApplicationMaintenance => MaintenanceTools.Descriptors,
        ModelToolMode.None or ModelToolMode.HostedClarification => [],
        ModelToolMode.LocalWebPage => Network.LocalWebPageTool.Descriptors,
        ModelToolMode.McpReadOnly => [],
        ModelToolMode.SessionDiscovery => SessionDiscoveryTool.Descriptors,
        ModelToolMode.SessionMetadata => SessionMetadataTool.Descriptors,
        ModelToolMode.CustomizationDiscovery => CustomizationDiscoveryTools.Descriptors,
        _ => throw new InvalidDataException("The complete turn requires a known host tool mode."),
    };

    private sealed record ContextContent(string SystemPolicy, string UserRequest, ModelContextEvidence[] Evidence,
        ModelToolMode ToolMode, CapabilityDescriptor[] Tools, int MaximumOutputUtf8Bytes,
        ModelTurnConstraints? Constraints = null, Mcp.McpModelTool? McpTool = null, Network.LocalWebPageScope? WebPages = null,
        ModelOutputFormat OutputFormat = ModelOutputFormat.Text);

    private sealed record CompactContextContent(int ContextVersion, string SystemPolicy, string UserRequest,
        ModelContextEvidence[] Evidence, ModelToolMode ToolMode, string[] Tools, int MaximumOutputUtf8Bytes,
        ModelTurnConstraints? Constraints, string ToolCatalogueDigest);
}
