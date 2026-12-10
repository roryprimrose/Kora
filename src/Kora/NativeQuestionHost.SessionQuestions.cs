using Kora.Core.Hosting;
using Kora.Core.Interaction;
using BackgroundQuestionAdmission = Kora.ResponseWindow.BackgroundQuestionAdmission;

namespace Kora;

internal sealed partial class NativeQuestionHost
{
    private readonly Lock sessionHostsGate = new();
    private readonly Dictionary<HostId<SessionIdentity>, NativeQuestionHost> sessionHosts = [];
    private Func<HostRequest, Func<bool>?>? captureSessionInput;
    private Func<HostRequest, BackgroundQuestionAdmission?>? captureBackgroundAnswer;
    private bool sessionHost;
    private NativeQuestionHost[] SessionHosts
    {
        get { lock (sessionHostsGate) { return [.. sessionHosts.Values]; } }
    }

    internal void BindSessionInput(Func<HostRequest, Func<bool>?> capture,
        Func<HostRequest, BackgroundQuestionAdmission?>? background = null)
    {
        captureSessionInput = capture;
        captureBackgroundAnswer = background;
    }

    internal IReadOnlyList<Kora.Application.ViewModels.MainViewModel.BackgroundDecisionTarget> CaptureBackgroundDecisions() =>
        SessionHosts.SelectMany(host => host.CaptureBackgroundDecisions())
            .Concat(current is { } model && !disposed && currentAdmission?.Invoke() == true
                ? model.CaptureBackgroundDecision(() => !disposed && ReferenceEquals(current, model)
                    && currentAdmission?.Invoke() == true && canInteract()) is { } target ? [target] : []
                : [])
            .OrderBy(target => target.AttentionOrder)
            .ThenBy(target => target.Question.Key.QuestionId.Value).ToArray();

    internal async Task<HostInteractionDecision> ReviewBackgroundQuestionAsync(HostQuestionRecord expected, Func<bool> admitted)
    {
        if (!admitted()) { return new(HostInteractionOutcome.Denied, "background-question-unavailable"); }
        var session = await store.ReadSessionAsync(expected.Key.Request.SessionId, CancellationToken.None);
        var records = await store.ReadQuestionsAsync(expected.Key.Request.SessionId, CancellationToken.None);
        return admitted() && session is { IsActive: true } && session.Generation == expected.SessionGeneration
            && records.Any(record => Kora.Application.Interaction.HostAuthorizationService.MatchesReplyTarget(expected, record))
            ? new(HostInteractionOutcome.Presented, "background-question-reviewed", expected)
            : new(HostInteractionOutcome.Denied, "background-question-unavailable");
    }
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
                captureBackgroundAnswer = request => captureBackgroundAnswer?.Invoke(request),
            };
            if (workspace is not null) { owned.BindWorkspace(workspace); }
            sessionHosts.Add(session, owned);
            return owned;
        }
    }
}
