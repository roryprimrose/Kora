namespace Kora.Core.Tools;

public sealed record CapabilityInputResult(
    string? DenialReason, CapabilityPageInput? Page = null, CapabilityIdInput? Id = null,
    Uri? WebPageAddress = null, ProviderSettingsInput? ProviderSettings = null,
    Kora.Core.Maintenance.ReleaseVersion? ReleaseVersion = null, string? SettingsQuery = null,
    Kora.Core.Screen.ScreenCaptureRequest? ScreenCapture = null, InventoryQuery? Inventory = null,
    SessionMetadataSubject? SessionSubject = null, Kora.Core.Mcp.ConversationMcpOperation? McpOperation = null,
    SessionModelProposalInput? SessionModel = null,
    Kora.Core.Scripts.ConversationScriptRequest? Script = null, string? Notification = null,
    Commands.SurfaceVisibility? Visibility = null);
