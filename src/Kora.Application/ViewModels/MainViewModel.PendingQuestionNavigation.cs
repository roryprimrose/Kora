using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Interaction;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public Func<bool> CaptureQuestionNoticeNavigationEligibility()
    {
        var current = CapturePromptSelection();
        bool Ready() => !IsBusy && !IsResponseInteractionPending
            && composerDictation?.IsActive != true && promptInputVoice?.IsActive != true
            && questionVoiceReplies?.IsActive != true && customizationVoiceTarget?.IsCurrent != true
            && retainedAnswerDecisionsEligible() && Volatile.Read(ref pushToTalkHeld) == 0;
        var initiallyReady = Ready();
        return () => initiallyReady && current() && Ready();
    }

    private IPendingQuestionNavigation? pendingQuestionNavigation;
    private long pendingQuestionNavigationRevision;
    private string pendingQuestionNavigationStatus = string.Empty;
    public string PendingQuestionNavigationStatus
    {
        get => pendingQuestionNavigationStatus;
        private set => SetProperty(ref pendingQuestionNavigationStatus, value);
    }

    public void BindPendingQuestionNavigation(IPendingQuestionNavigation? navigation)
    {
        pendingQuestionNavigation = navigation;
        Interlocked.Increment(ref pendingQuestionNavigationRevision);
    }

    private sealed record PendingQuestionCapture(IPendingQuestionNavigation? Presenter, IPendingQuestionFocus? Focus,
        PendingQuestionCommand? Command, long NameRevision, long InputRevision, long OwnerBinding,
        long PresenterBinding, string Composer, SessionSelectedTarget? Selection);

    private sealed record NumberedPendingQuestions(SessionSelectedTarget Selection, SessionWorkSnapshot Work,
        Func<bool> IsCurrent, RequestOrigin Origin);

    private NumberedPendingQuestions? numberedPendingQuestions;
    private bool selectedQuestionBusy;
    private long selectedQuestionRevision;

    private PendingQuestionCapture CapturePendingQuestion(string text, bool beforeRouting = false)
    {
        var presenter = pendingQuestionNavigation;
        var presenterBinding = Interlocked.Read(ref pendingQuestionNavigationRevision);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var inputRevision = Interlocked.Read(ref workspaceSurfaceInputRevision) + (beforeRouting ? 1 : 0);
        var ownerBinding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var composer = CommandText;
        var command = PendingQuestionCommand.Parse(text, AssistantName);
        IPendingQuestionFocus? focus = null;
        SessionSelectedTarget? selection = null;
        try
        {
            if (command?.UseSelectedTarget == true)
            { selection = CaptureSessionSelectedTarget(static () => true); }
            if (command is { SessionId: { } session, TaskId: { } task })
            { focus = presenter?.CaptureFocus(session, task); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Capturing the exact pending question focus");
        }
        return new(presenter, focus, command, nameRevision, inputRevision, ownerBinding, presenterBinding, composer, selection);
    }

    private async Task ExecutePendingQuestionCommand(PendingQuestionCommand command, string text,
        SecurityAuditInitiator initiator, ManualCallInput? originalInput, PendingQuestionCapture? originalTarget)
    {
        const string unavailable = "Pending question navigation unavailable. Only the exact still-live original native question can be focused; no answer or recovery was performed.";
        var origin = OriginalOrigin(initiator);
        if (initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || !isAssistantNameAvailable
            || origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(text))
        {
            PendingQuestionNavigationStatus = unavailable;
            return;
        }
        if (command.IsHelp || !command.UseSelectedTarget && command.QuestionNumber is null
            && (command.SessionId is null || command.TaskId is null))
        {
            PendingQuestionNavigationStatus = PendingQuestionCommand.Help;
            return;
        }
        var input = originalInput ?? CaptureManualCallInput(origin, CallPolicyRevision);
        var target = originalTarget ?? CapturePendingQuestion(text);
        var active = true;
        bool Admitted() => active && input.Origin == origin && input.NavigationInitiallyAdmitted && input.Eligible()
            && !IsProtectedCall && input.Revision == CallPolicyRevision && CanRevealPrivatePresentation
            && input.NavigationOwnerRevision == auditImpactOwnerRevision()
            && target.OwnerBinding == Interlocked.Read(ref settingsOwnershipBindingRevision)
            && target.InputRevision == Interlocked.Read(ref workspaceSurfaceInputRevision)
            && target.NameRevision == assistantNameConfiguration.Get().Revision
            && string.Equals(target.Composer, CommandText, StringComparison.Ordinal)
            && target.PresenterBinding == Interlocked.Read(ref pendingQuestionNavigationRevision)
            && ReferenceEquals(target.Presenter, pendingQuestionNavigation);
        if (command.UseSelectedTarget || command.QuestionNumber is not null)
        {
            await ExecuteSelectedPendingQuestionAsync(command, target, origin, initiator, Admitted);
            active = false;
            return;
        }
        if (!Admitted() || target.Focus is null)
        {
            PendingQuestionNavigationStatus = unavailable;
            return;
        }
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation, origin);
        try
        {
            await uiDispatcher.InvokeAsync(async () =>
            {
                using var activity = continuation();
                try
                {
                    var focused = Admitted() && await target.Focus.FocusAsync(Admitted) && Admitted();
                    PendingQuestionNavigationStatus = focused
                        ? "Exact pending question focused. Answer separately using its existing native controls."
                        : unavailable;
                    activity.Complete(focused ? HostOperationOutcome.Completed : HostOperationOutcome.Cancelled);
                }
                catch
                {
                    activity.Complete(HostOperationOutcome.Failed);
                    throw;
                }
            });
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Focusing the exact pending question");
            PendingQuestionNavigationStatus = unavailable;
        }
        finally { active = false; }
    }

    private async Task ExecuteSelectedPendingQuestionAsync(PendingQuestionCommand command, PendingQuestionCapture target,
        RequestOrigin origin, SecurityAuditInitiator initiator, Func<bool> admitted)
    {
        const string refused = "Pending question navigation unavailable. Choose one conversation in Sessions and request a fresh pending question list. No question was answered.";
        if (selectedQuestionBusy)
        {
            Interlocked.Increment(ref selectedQuestionRevision);
            numberedPendingQuestions = null;
            PendingQuestionNavigationStatus = refused;
            return;
        }
        selectedQuestionBusy = true;
        var service = sessionCommands;
        var owner = auditImpactOwnerRevision();
        var revision = Interlocked.Read(ref selectedQuestionRevision);
        bool Eligible() => admitted() && service is not null && ReferenceEquals(service, sessionCommands)
            && revision == Interlocked.Read(ref selectedQuestionRevision)
            && auditImpactOwnerRevision() == owner
            && (origin != RequestOrigin.ActivatedVoice || voiceOwnershipEligible() && IsPrivateSpeechPresentationEligible
                && IsSpeechOutputAvailable && EffectiveResponseMode != Kora.Core.Voice.ResponseOutputMode.VisualOnly
                && !IsCallVisualOverrideActive);
        try
        {
            if (!Eligible() || origin == RequestOrigin.ActivatedVoice && !IsSpeechResponseEnabled)
            { throw new InvalidOperationException("Private pending-question navigation is unavailable."); }
            NumberedPendingQuestions snapshot;
            if (command.UseSelectedTarget)
            {
                numberedPendingQuestions = null;
                var selection = target.Selection
                    ?? throw new InvalidOperationException("No original selected conversation was captured.");
                bool Current() => Eligible() && selection.IsCurrent();
                if (!Current()) { throw new OperationCanceledException("The selected conversation changed."); }
                if (origin == RequestOrigin.ActivatedVoice)
                { await SpeakExactQuestionAsync(selection.Readback, Current, CancellationToken.None); }
                var work = await service!.ReadWorkAsync(selection.Target.Authority.SessionId, CancellationToken.None);
                if (!Current() || work.Session != selection.Target || work.OmittedQuestions != 0
                    || work.PendingQuestions.IsDefault || work.PendingQuestions.Length > SessionWorkSnapshot.MaximumRecords)
                { throw new InvalidOperationException("A complete current pending-question list is unavailable."); }
                var binding = target.PresenterBinding;
                var privacy = privacyObservation.Current.TopologyRevision;
                var call = CallPolicyRevision;
                var name = assistantNameConfiguration.Get().Revision;
                var recovery = Volatile.Read(ref voiceRecoveryRevision);
                bool SnapshotCurrent() => selection.IsCurrent() && ReferenceEquals(service, sessionCommands)
                    && revision == Interlocked.Read(ref selectedQuestionRevision)
                    && auditImpactOwnerRevision() == owner
                    && privacyObservation.Current.TopologyRevision == privacy && CallPolicyRevision == call
                    && assistantNameConfiguration.Get().Revision == name && Volatile.Read(ref voiceRecoveryRevision) == recovery
                    && binding == Interlocked.Read(ref pendingQuestionNavigationRevision);
                snapshot = new(selection, work, SnapshotCurrent, origin);
                if (work.PendingQuestions.Length == 0)
                { throw new InvalidOperationException("The selected conversation has no pending question."); }
                if (work.PendingQuestions.Length > 1)
                {
                    var readback = selection.Readback + " Pending questions. "
                        + string.Join(" ", work.PendingQuestions.Select((_, index) =>
                            "Question " + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "."))
                        + " Say open pending question followed by its number. Question contents are not spoken.";
                    var listAudit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation,
                        "pending.question.list", initiator, "selected-conversation-question-numbers");
                    try
                    {
                        if (origin == RequestOrigin.ActivatedVoice)
                        { await SpeakExactQuestionAsync(readback, Current, CancellationToken.None); }
                        await RequirePendingQuestionSnapshotAsync(snapshot, Current);
                        await CompleteAuditAsync(listAudit, SecurityAuditOutcome.Succeeded);
                    }
                    catch (Exception exception)
                    {
                        await CompleteAuditAsync(listAudit, exception is OperationCanceledException
                            ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed, "pending-question-list-unavailable");
                        throw;
                    }
                    numberedPendingQuestions = snapshot;
                    PendingQuestionNavigationStatus = readback;
                    return;
                }
            }
            else
            {
                snapshot = numberedPendingQuestions
                    ?? throw new InvalidOperationException("Request the selected conversation's pending questions first.");
                if (snapshot.Origin != origin || !snapshot.IsCurrent())
                { throw new InvalidOperationException("The pending question number is stale."); }
            }
            var number = command.QuestionNumber ?? 1;
            if (number < 1 || number > snapshot.Work.PendingQuestions.Length)
            { throw new InvalidOperationException("The question number is not in the original list."); }
            bool Exact() => Eligible() && snapshot.IsCurrent();
            await RequirePendingQuestionSnapshotAsync(snapshot, Exact);
            var question = snapshot.Work.PendingQuestions[number - 1];
            var observed = await service!.ReadExactTaskAsync(question.Key.Request, CancellationToken.None);
            if (!Exact() || observed?.Question?.Key != question.Key
                || observed.Question.Status != QuestionStatus.Pending)
            { throw new InvalidOperationException("The numbered question is not the task's current hosted question."); }
            var focus = target.Presenter?.CaptureFocus(question.Key.Request.SessionId.Value, question.Key.Request.TaskId.Value)
                ?? throw new InvalidOperationException("The original native question is not hosted.");
            if (origin == RequestOrigin.ActivatedVoice)
            { await SpeakExactQuestionAsync(snapshot.Selection.Readback + " Open question "
                + number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ". Question contents are not spoken.",
                Exact, CancellationToken.None); }
            await RequirePendingQuestionSnapshotAsync(snapshot, Exact);
            var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation,
                "pending.question.focus", initiator, "selected-conversation-question");
            try
            {
                await uiDispatcher.InvokeAsync(async () =>
                {
                    if (!Exact() || !await focus.FocusAsync(Exact) || !Exact())
                    { throw new OperationCanceledException("Original pending question navigation was revoked."); }
                });
                await CompleteAuditAsync(audit, SecurityAuditOutcome.Succeeded);
                numberedPendingQuestions = null;
                PendingQuestionNavigationStatus = "Exact pending question focused. Answer separately using its existing native controls.";
            }
            catch (Exception exception)
            {
                await CompleteAuditAsync(audit, exception is OperationCanceledException
                    ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed, "pending-question-focus-unavailable");
                throw;
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            numberedPendingQuestions = null;
            ApplicationLog.Error(logger, exception, "Opening a selected conversation pending question");
            PendingQuestionNavigationStatus = refused;
        }
        finally { selectedQuestionBusy = false; }
    }

    private async Task RequirePendingQuestionSnapshotAsync(NumberedPendingQuestions snapshot, Func<bool> admitted)
    {
        if (!admitted())
        { throw new OperationCanceledException("The selected pending question list changed."); }
        var work = await sessionCommands!.ReadWorkAsync(snapshot.Selection.Target.Authority.SessionId, CancellationToken.None);
        if (!admitted() || !snapshot.IsCurrent() || work.Session != snapshot.Selection.Target
            || work.AuthorityRevision != snapshot.Work.AuthorityRevision || work.OmittedQuestions != 0
            || work.PendingQuestions.IsDefault || !work.PendingQuestions.SequenceEqual(snapshot.Work.PendingQuestions)
            || work.PendingQuestions.Any(question => question.Status != QuestionStatus.Pending
                || question.ExpiresAt <= DateTimeOffset.UtcNow
                || question.Key.Request.SessionId != snapshot.Selection.Target.Authority.SessionId
                || question.Generation != snapshot.Selection.Target.Authority.Generation))
        { throw new InvalidOperationException("The pending question list changed. Request a fresh list."); }
    }
}
