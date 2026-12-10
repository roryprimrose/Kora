using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal (string Name, bool Foreground, Func<bool> Current)? CaptureBackgroundQuestionSession(
        HostRequest request, HostRevision generation)
    {
        var target = sessions?.Records.FirstOrDefault(entry => entry.Authority.SessionId == request.SessionId);
        var control = access.ControlRevision;
        bool Current() => !closed && access.CanInspect && access.CanControl && control == access.ControlRevision
            && target is { Authority.IsActive: true } && target.Authority.Generation == generation
            && sessions?.Records.Any(entry => entry.Authority == target.Authority) == true;
        if (!Current() || target is null) { return null; }
        return (target.Metadata?.Name.Value ?? attentionNames.GetValueOrDefault(request.SessionId) ?? "Another conversation",
            selected?.Authority.SessionId == request.SessionId, Current);
    }

    internal int BackgroundQuestionOrder(HostId<SessionIdentity> session)
    {
        var index = 0;
        foreach (var item in attention.Keys)
        {
            if (item == session) { return index; }
            index++;
        }
        return int.MaxValue;
    }
}
