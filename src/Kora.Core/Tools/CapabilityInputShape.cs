namespace Kora.Core.Tools;

public enum CapabilityInputShape
{
    None,
    Page,
    Id,
    WebPageAddress,
    MetadataReference,
    // 5 was the retired registered-setting lookup input; later values keep their numbers.
    ProviderSettings = 6,
    ReleaseVersion = 7,
    SessionId = 8,
    SettingsQuery = 9,
    ScreenCapture = 10,
    InventoryQuery = 11,
    SessionSubject = 12,
    McpOperation = 13,
    SessionModelProposal = 14,
    ScriptRun = 15,
    Notification = 16,
    SurfaceVisibility = 17,
}
