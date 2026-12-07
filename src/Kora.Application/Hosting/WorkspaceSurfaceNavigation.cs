using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.Hosting;

public sealed record WorkspaceSurfaceNavigation(WorkspaceSurfaceTarget Target, Func<bool> IsAdmitted,
    int? SessionPosition = null, SessionName? ConversationName = null, RequestOrigin Origin = RequestOrigin.LocalUi,
    string? ObservationName = null, int? ChoiceNumber = null)
{
    public Func<string, Func<bool>, CancellationToken, Task<int?>>? VoiceChoice { get; init; }
    public HostRequest? Request { get; init; }
    public CancellationToken CancellationToken { get; init; }
    public WorkspaceSurfaceNavigationOutcome Outcome { get; set; } = WorkspaceSurfaceNavigationOutcome.Unavailable;
}
