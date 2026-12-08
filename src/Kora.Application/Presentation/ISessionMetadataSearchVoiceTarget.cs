using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.Presentation;

public interface ISessionMetadataSearchVoiceTarget
{
    bool IsCurrent { get; }
    Func<bool> CaptureAdmission();
    Task<SessionMetadataSearchVoiceTarget.Outcome?> ApplyAsync(
        SessionMetadataSearchVoiceCommand.Operation action, RequestOrigin origin, Func<bool> admitted);
}
