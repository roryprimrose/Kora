using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.Presentation;

public sealed class SessionMetadataSearchVoiceTarget(
    Func<bool> current, Func<Func<bool>> capture,
    Func<SessionMetadataSearchVoiceCommand.Operation, RequestOrigin, Func<bool>, Task<SessionMetadataSearchVoiceTarget.Outcome?>> apply,
    SessionMetadataSearchVoiceCommand.Surface surface = SessionMetadataSearchVoiceCommand.Surface.AllWork,
    string targetId = "all-work", string displayName = "All work",
    Func<SessionMetadataSearchVoiceCommand.Operation, string>? readback = null,
    Func<SessionMetadataSearchVoiceCommand.Operation, string?>? unavailableReason = null)
    : ISessionMetadataSearchVoiceTarget
{
    public sealed record Outcome(int? Count = null);

    public bool IsCurrent => current();
    public SessionMetadataSearchVoiceCommand.Surface Surface => surface;
    public string TargetId => targetId;
    public string DisplayName => displayName;
    public string? UnavailableReason(SessionMetadataSearchVoiceCommand.Operation action) => unavailableReason?.Invoke(action);
    public string Readback(SessionMetadataSearchVoiceCommand.Operation action) => readback is not null ? readback(action) : action switch
    {
        SessionMetadataSearchVoiceCommand.Operation.Search =>
            "Search saved metadata in the focused All work view using its visible query and filters. The current row selection will be cleared. No conversation will be opened.",
        SessionMetadataSearchVoiceCommand.Operation.Next =>
            "Read the next metadata page in the focused All work view using its visible query and filters. The current row selection will be cleared. No conversation will be opened.",
        SessionMetadataSearchVoiceCommand.Operation.Cancel =>
            "Cancel the read in the focused All work view. Its loaded page and row selection may be cleared. No new read or conversation will be opened.",
        _ => "Clear the metadata query, loaded page and row selection in the focused All work view. No read or conversation will be opened.",
    };
    public Func<bool> CaptureAdmission() => capture();
    public Task<Outcome?> ApplyAsync(SessionMetadataSearchVoiceCommand.Operation action, RequestOrigin origin, Func<bool> admitted) =>
        apply(action, origin, admitted);
}
