using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionWorkspaceService
{
    private ISessionConversationStore Conversations => store as ISessionConversationStore
        ?? throw new InvalidOperationException("The consolidated private conversation authority is unavailable.");

    public Task<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token) =>
        ReadAsync(() => Conversations.ReadConversationDraftAsync(session, token), token);

    internal Task<ConversationDraftSnapshot> ReadConversationDraftForRecoveryAsync(SessionWorkspaceEntry target,
        Func<bool> admitted, CancellationToken token) =>
        ReadAsync(async () =>
        {
            var request = HostActivity.RequireCurrent().Request;
            var control = access.ControlRevision;
            void RequireCurrent()
            {
                token.ThrowIfCancellationRequested();
                if (request.Origin != RequestOrigin.LocalUi || request.InvocationId is not null
                    || request.SessionId != target.Authority.SessionId || !access.CanControl
                    || access.ControlRevision != control || !admitted())
                { throw new InvalidOperationException("Draft recovery requires unchanged exact-session native private control."); }
            }
            RequireCurrent();
            var before = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
            RequireCurrent();
            if (before != target) { throw new InvalidOperationException("The exact draft recovery session source changed. Refresh explicitly."); }
            var draft = await Conversations.ReadConversationDraftAsync(target.Authority.SessionId, token).ConfigureAwait(false);
            var after = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
            RequireCurrent();
            if (after != target) { throw new InvalidOperationException("The draft recovery session generation or metadata changed."); }
            draft.Draft.Validate();
            if (draft.Session != target.Authority || draft.Draft.SessionId != target.Authority.SessionId
                || draft.ExpectedTarget is { } expected && expected != target)
            { throw new InvalidDataException("Legacy recovery requires the exact session generation and saved source."); }
            return draft with { ExpectedTarget = target };
        }, token);

    /// <summary>Saves, or clears when empty, one session's unsent text so it survives Kora closing.</summary>
    internal async Task SaveUnsentAsync(WorkSessionAuthorization session, string body, Func<bool> admitted, CancellationToken token,
        WorkSessionAuthorization? archivedFrom = null)
    {
        var saved = await ReadAsync(() => Conversations.ReadConversationDraftAsync(session.SessionId, token), token).ConfigureAwait(false);
        if (saved.Session != session)
        { throw new InvalidOperationException("The session changed, so its unsent message can't be saved."); }
        var desired = body.Length == 0 ? null : body;
        if (string.Equals(saved.Draft.Body, desired, StringComparison.Ordinal)) { return; }
        if (archivedFrom is not null) { saved = saved.ForArchivedClose(archivedFrom, desired); }
        await ControlAsync(session.SessionId, RequestOrigin.LocalUi,
            (request, eligible) => Conversations.CommitConversationDraftAsync(request, saved, desired, eligible, token),
            token, admitted, existingSubject: true, terminalCommitted: true).ConfigureAwait(false);
    }

    /// <summary>Reads the unsent text saved for a session when Kora last closed, if any.</summary>
    internal async Task<string?> ReadSavedUnsentAsync(SessionWorkspaceEntry target, Func<bool> admitted, CancellationToken token) =>
        (await ReadConversationDraftForRecoveryAsync(target, admitted, token).ConfigureAwait(false)).Draft.Body;

    public Task<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session,
        ConversationCursor? cursor, int limit, CancellationToken token) =>
        ReadAsync(() => Conversations.ReadConversationPageAsync(session, cursor, limit, token), token);

    public Task<AdmittedDetailContent> ReadConversationDetailAsync(SessionWorkspaceEntry target,
        ConversationMessage expected, Func<bool> admitted, CancellationToken token, bool assistant = false,
        Guid? observationId = null, bool submittedContext = false) =>
        ReadAsync(async () =>
        {
            var request = HostActivity.RequireCurrent().Request;
            if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || request.InvocationId is not null
                || request.SessionId != target.Authority.SessionId)
            { throw new InvalidOperationException("Conversation Details require host-resolved exact-session original-user presentation, not model authority."); }
            return await ResolveConversationDetailAsync(target, expected, admitted, assistant, observationId, submittedContext, token).ConfigureAwait(false);
        }, token);

    internal Task<AdmittedDetailContent> ReadOfferedDetailsAsync(Presentation.DetailsOfferRequest request,
        Func<bool> admitted, CancellationToken token) =>
        ReadAsync(() => ResolveConversationDetailAsync(request.Target, request.Receipt.Message, admitted,
            assistant: true, observationId: null, submittedContext: false, token), token);

    private async ValueTask<AdmittedDetailContent> ResolveConversationDetailAsync(SessionWorkspaceEntry target,
        ConversationMessage expected, Func<bool> admitted, bool assistant,
        Guid? observationId, bool submittedContext, CancellationToken token)
    {
        expected.Validate();
        if (!admitted() || expected.Request.SessionId != target.Authority.SessionId)
        { throw new InvalidOperationException("Select an exact retained record from this session before opening Details."); }
        var actualTarget = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        var actual = await Conversations.ReadConversationMessageAsync(target.Authority.SessionId,
            expected.Request.RequestId, token).ConfigureAwait(false);
        if (actualTarget != target || actual != expected)
        { throw new InvalidOperationException("The exact conversation record or session source changed. Refresh; no newer record was substituted."); }
        var answer = assistant ? actual.AssistantResponse
            ?? throw new InvalidOperationException("This exact message has no retained assistant answer.") : null;
        var observation = observationId is { } id
            ? actual.Observations?.Items.SingleOrDefault(item => item.Id == id)
                ?? throw new InvalidOperationException("This exact retained observation is unavailable; no replacement was queried.")
            : null;
        if (assistant && observation is not null || submittedContext && (assistant || observation is not null))
        { throw new InvalidOperationException("Choose one exact retained source, not a combined source."); }
        var availability = submittedContext && actual.SubmittedContext is not null
            ? await Conversations.ReadSubmittedContextAvailabilityAsync(actual, token).ConfigureAwait(false)
            : default;
        var content = new AdmittedDetailContent(submittedContext ? AnswerContextInspection.Reference(actual, availability)
                : new(new(observation?.Id ?? answer?.Provenance.Turn.Value ?? actual.Request.RequestId.Value), actual.Revision),
            assistant ? DetailContentKind.Markdown : DetailContentKind.PlainText,
            submittedContext ? DetailContentOrigin.RetainedAnswerContext
                : observation is not null ? DetailContentOrigin.RetainedLocalObservation
                : assistant ? DetailContentOrigin.RetainedAssistant : DetailContentOrigin.RetainedConversation,
            DetailSensitivity.DisclosureConfirmationRequired,
            submittedContext ? "What Kora used for this answer"
                : observation is not null ? "Observed " + observation.CapabilityId
                : assistant ? "Saved assistant answer" : "Your original message",
            observation is not null ? "Original local host observation at " + LocalTimeDisplay.Format(observation.ObservedAt)
                + "; not current truth, execution, context, speech, export or clipboard authority."
                : "Historical private immutable conversation source; not current execution, an approval or clipboard authority.",
            submittedContext ? AnswerContextInspection.Describe(actual, availability) : observation?.ResultJson ?? answer?.Body ?? actual.Body,
            conversationMessage: actual, contextAvailability: availability);
        var finalTarget = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
        var final = await Conversations.ReadConversationMessageAsync(target.Authority.SessionId,
            expected.Request.RequestId, token).ConfigureAwait(false);
        var finalAvailability = submittedContext && actual.SubmittedContext is not null
            ? await Conversations.ReadSubmittedContextAvailabilityAsync(actual, token).ConfigureAwait(false)
            : default;
        token.ThrowIfCancellationRequested();
        if (!admitted() || finalTarget != target || final != actual
            || !availability.IsDefault && !availability.SequenceEqual(finalAvailability))
        { throw new InvalidOperationException("Conversation detail source or private admission changed before publication."); }
        return content;
    }

    public Task<ConversationMessage> ReadSpeechSummarySuggestionAsync(SessionWorkspaceEntry target,
        ConversationMessage expected, Func<bool> admitted, CancellationToken token) =>
        ReadSettingSuggestionAsync(target, expected, admitted, token);

    public Task<ConversationMessage> ReadSettingSuggestionAsync(SessionWorkspaceEntry target,
        ConversationMessage expected, Func<bool> admitted, CancellationToken token) =>
        ReadAsync(async () =>
        {
            var request = HostActivity.RequireCurrent().Request;
            SessionConversationService.RequireOriginalSource(request.Origin);
            var control = access.ControlRevision;
            bool Live() => access.CanInspect && access.CanControl && access.ControlRevision == control && admitted();
            if (request.SessionId != target.Authority.SessionId || request.InvocationId is not null
                || !target.Authority.IsActive || expected.Request.SessionId != target.Authority.SessionId
                || expected.Generation != target.Authority.Generation || !Live())
            { throw new InvalidOperationException("Setting review requires exact Active-session original-user control."); }
            expected.Validate();
            var before = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
            var actual = await Conversations.ReadConversationMessageAsync(target.Authority.SessionId,
                expected.Request.RequestId, token).ConfigureAwait(false);
            var after = await store.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false);
            var final = await Conversations.ReadConversationMessageAsync(target.Authority.SessionId,
                expected.Request.RequestId, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (before != target || after != target || actual != expected || final != actual || !Live())
            { throw new InvalidOperationException("The exact retained setting suggestion source changed; no newer answer was substituted."); }
            return actual;
        }, token);

}