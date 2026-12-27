using Kora.Application.ViewModels;

namespace Kora;

internal static class ConversationShutdownGuard
{
    internal static void Bind(MainViewModel main, SessionsWindowController sessions,
        SessionRoutingController? routing = null, EvidenceWindowController? evidence = null)
    {
        Func<bool>? current = null;
        main.BindConversationShutdown(async () =>
        {
            current = null;
            if (routing is not null && !await routing.PrepareShutdown()) { return false; }
            var routingCurrent = routing?.CaptureShutdownEligibility() ?? (static () => true);
            if (!await sessions.PrepareShutdown()) { return false; }
            var sessionsCurrent = sessions.CaptureShutdownEligibility();
            if (evidence is not null) { await evidence.PrepareShutdownAsync(); }
            var evidenceCurrent = evidence?.CaptureShutdownEligibility() ?? (static () => true);
            current = () => routingCurrent() && sessionsCurrent() && evidenceCurrent();
            return current();
        }, () => current?.Invoke() == true, () =>
        {
            var sessionsCurrent = sessions.CaptureShutdownEligibility(exitWithoutDisclosure: true);
            var routingCurrent = routing?.CaptureShutdownEligibility() ?? (static () => true);
            var evidenceCurrent = evidence?.CaptureShutdownEligibility() ?? (static () => true);
            return () => sessionsCurrent() && routingCurrent() && evidenceCurrent();
        }, sessions.ReleaseShutdown);
    }
}
