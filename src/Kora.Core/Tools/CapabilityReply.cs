using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Kora.Core.Tools;

/// <summary>
/// Serialized result envelope. <see cref="Images"/> is a separate, separately bounded channel that is never serialized
/// into the text result.
/// </summary>
public sealed record CapabilityReply(
    CapabilityOutcome Outcome,
    string Reason,
    CapabilityDescriptorPage? Capabilities = null,
    CapabilityDescriptor? Descriptor = null,
    ApplicationVersionObservation? Version = null,
    ReadinessPage? Readiness = null,
    RuntimePage? Runtimes = null,
    RuntimeObservation? Runtime = null,
    Kora.Core.Network.LocalWebPageResult? WebPage = null,
    Kora.Core.Mcp.McpModelResult? Mcp = null,
    SessionDescriptorPage? Sessions = null,
    CustomizationMetadataPage? Customizations = null,
    Kora.Core.Dependencies.SessionModelMetrics? SessionMetrics = null,
    ProviderSettingsResult? ProviderSettings = null,
    Kora.Core.Maintenance.MaintenanceToolObservation? Maintenance = null,
    SessionMetadataSnapshot? SessionMetadata = null,
    ScreenToolResult? Screen = null,
    Kora.Core.Scripts.ScriptToolResult? Script = null)
{
    [JsonIgnore]
    public ConversationResourceResultUse? ResourceUse { get; init; }

    [JsonIgnore]
    public ImmutableArray<Kora.Core.Screen.CapturedScreenImage> Images { get; init; } = [];
}
