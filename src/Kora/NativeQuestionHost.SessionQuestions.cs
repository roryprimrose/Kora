using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class NativeQuestionHost
{
    private readonly Lock sessionHostsGate = new();
    private readonly Dictionary<HostId<SessionIdentity>, NativeQuestionHost> sessionHosts = [];
    private Func<HostRequest, Func<bool>?>? captureSessionInput;
    private bool sessionHost;
    private NativeQuestionHost[] SessionHosts
    {
        get { lock (sessionHostsGate) { return [.. sessionHosts.Values]; } }
    }

    internal void BindSessionInput(Func<HostRequest, Func<bool>?> capture) => captureSessionInput = capture;
    internal bool HasSession(HostId<SessionIdentity> session)
    {
        lock (sessionHostsGate) { return sessionHosts.ContainsKey(session); }
    }

    internal NativeQuestionHost ForSession(HostId<SessionIdentity> session)
    {
        lock (sessionHostsGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (sessionHosts.TryGetValue(session, out var existing)) { return existing; }
            var owned = new NativeQuestionHost(store, time, logger, _ => voiceReplies)
            {
                sessionHost = true,
                canInteract = () => !disposed && canInteract(),
                callObservation = () => callObservation?.Invoke()
                    ?? throw new InvalidOperationException("The original desktop policy observation is unavailable."),
                admissionRevision = () => admissionRevision?.Invoke()
                    ?? throw new InvalidOperationException("The original desktop ownership is unavailable."),
                privateRevision = () => privateRevision?.Invoke()
                    ?? throw new InvalidOperationException("The original private presentation is unavailable."),
                createClipboardAnswer = createClipboardAnswer,
                captureSessionInput = request => captureSessionInput?.Invoke(request) ?? (static () => false),
            };
            if (workspace is not null) { owned.BindWorkspace(workspace); }
            sessionHosts.Add(session, owned);
            return owned;
        }
    }
}
