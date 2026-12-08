using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.Presentation;

public sealed class SessionMetadataSearchVoiceTarget(
    Func<bool> current, Func<Func<bool>> capture,
    Func<SessionMetadataSearchVoiceCommand.Operation, RequestOrigin, Func<bool>, Task<SessionMetadataSearchVoiceTarget.Outcome?>> apply)
    : ISessionMetadataSearchVoiceTarget
{
    public sealed record Outcome(int? Count = null);

    public bool IsCurrent => current();
    public Func<bool> CaptureAdmission() => capture();
    public Task<Outcome?> ApplyAsync(SessionMetadataSearchVoiceCommand.Operation action, RequestOrigin origin, Func<bool> admitted) =>
        apply(action, origin, admitted);
}
