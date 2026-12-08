using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.Presentation;

public interface ISessionMetadataSearchVoiceTarget
{
    bool IsCurrent { get; }
    SessionMetadataSearchVoiceCommand.Surface Surface { get; }
    string TargetId { get; }
    string DisplayName { get; }
    string Readback(SessionMetadataSearchVoiceCommand.Operation action);
    string? UnavailableReason(SessionMetadataSearchVoiceCommand.Operation action);
    Func<bool> CaptureAdmission();
    Task<SessionMetadataSearchVoiceTarget.Outcome?> ApplyAsync(
        SessionMetadataSearchVoiceCommand.Operation action, RequestOrigin origin, Func<bool> admitted);
}
