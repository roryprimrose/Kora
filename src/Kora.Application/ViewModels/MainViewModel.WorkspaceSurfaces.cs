using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Application.Skills;
using Kora.Application.Hosting.SessionRouting;
using Kora.Core.Voice;
using System.ComponentModel;
using System.Runtime.ExceptionServices;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public event Func<WorkspaceSurfaceNavigation, Task>? WorkspaceSurfaceRequested;
    private long workspaceSurfaceInputRevision;
    private NamedConversationReply? namedConversationReply;

    private sealed class NamedConversationReply(OwnedSkillQuestionContinuation? questions) : IDisposable
    {
        internal OwnedSkillQuestionContinuation? Questions { get; } = questions;
        internal IQuestionVoiceRecognitionService? Capture { get; set; }
        internal required Func<bool> AcceptInput { get; init; }
        public void Dispose() => Interlocked.Exchange(ref collection, null)?.Dispose();
        private IDisposable? collection;
        internal void OpenManual(IQuestionVoiceRecognitionService capture)
        {
            Capture = capture;
            collection = Questions!.OpenExact(capture);
        }
        internal void Acknowledge(RequestOrigin origin)
        {
            if (origin == RequestOrigin.ActivatedVoice && collection is not null)
            { Questions!.AcknowledgeExact(Capture!.CaptureGeneration); }
            Dispose();
        }
    }

    public async Task<bool> OpenNamedConversationChoiceByVoiceAsync(SessionWorkspaceEntry target, Func<bool> current,
        Func<Task<bool>> open, CancellationToken token)
    {
        var request = HostActivity.RequireCurrent().Request;
        bool Current() => !disposed && current() && CanEnterRetainedAnswerRead && CanRevealPrivatePresentation
            && IsHostInputEligible && !IsProtectedCall;
        if (request.Origin != RequestOrigin.ActivatedVoice || request.InvocationId is not null || !Current())
        { throw new InvalidOperationException("Conversation choice requires original private activated voice."); }
        var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation, "session.conversation.open",
            SecurityAuditInitiator.VoiceCommand, target.Authority.SessionId.Value.ToString("D"));
        var outcome = SecurityAuditOutcome.Failed;
        try
        {
            token.ThrowIfCancellationRequested();
            await SpeakExactQuestionAsync("Open conversation " + target.Metadata!.Name.Value + ", "
                + (target.Authority.IsActive ? "Active" : "Done")
                + ". Show its existing retained history. No request is sent, no model is called, "
                + "Done work is not resumed and no permission is granted.", Current, token);
            token.ThrowIfCancellationRequested();
            if (!Current()) { throw new OperationCanceledException("The presented conversation changed during readback."); }
            var opened = await open();
            outcome = opened ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Cancelled;
            return outcome == SecurityAuditOutcome.Succeeded;
        }
        catch (OperationCanceledException) { outcome = SecurityAuditOutcome.Cancelled; throw; }
        finally { await CompleteAuditAsync(audit, outcome); }
    }

    public async Task<bool> ShowSessionLogsByVoiceAsync(SessionWorkspaceEntry target, Func<bool> admitted,
        Func<Task<bool>> show, CancellationToken token)
    {
        var request = HostActivity.RequireCurrent().Request;
        bool Current() => !disposed && admitted() && IsHostInputEligible && !IsProtectedCall
            && CanRevealPrivatePresentation;
        if (request.Origin != RequestOrigin.ActivatedVoice || request.InvocationId is not null || !Current())
        { throw new InvalidOperationException("Session logs require original activated voice and current private non-call admission."); }
        var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation, "session.logs.read",
            SecurityAuditInitiator.VoiceCommand, target.Authority.SessionId.Value.ToString("D"));
        var outcome = SecurityAuditOutcome.Failed;
        try
        {
            token.ThrowIfCancellationRequested();
            await SpeakExactQuestionAsync("Show diagnostic logs for the selected session: "
                + (target.Metadata is { } metadata ? metadata.Name.Value : "Unnamed conversation")
                + ". Display only. Log contents will not be spoken.", Current, token);
            token.ThrowIfCancellationRequested();
            if (!Current()) { throw new OperationCanceledException("The selected session log request changed during readback."); }
            var shown = await show();
            outcome = shown && Current() ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Cancelled;
            return outcome == SecurityAuditOutcome.Succeeded;
        }
        catch (OperationCanceledException)
        {
            outcome = SecurityAuditOutcome.Cancelled;
            throw;
        }
        finally { await CompleteAuditAsync(audit, outcome); }
    }

    private async Task ExecuteWorkspaceSurfaceCommand(
        WorkspaceSurfaceCommand command, string input, SecurityAuditInitiator initiator,
        ManualCallInput? originalInput)
    {
        if (command.Target == WorkspaceSurfaceTarget.Invalid)
        {
            ReportHostInteractionFailure($"{AssistantName} didn't recognise that. Try one of these: "
                + string.Join(", ", WorkspaceSurfaceCommand.FixedPhrases) + ".");
            return;
        }
        if ((!isAssistantNameAvailable && commandRouter.IsActivationPrefixed(input, AssistantName))
            || (initiator == SecurityAuditInitiator.VoiceCommand
                && !HasCurrentNameActivation(input)))
        {
            ReportHostInteractionFailure($"To open things by voice, start with \"{AssistantName}\". Nothing was opened.");
            return;
        }
        var origin = originalInput?.Origin ?? OriginalOrigin(initiator);
        var typedOpening = command.Target == WorkspaceSurfaceTarget.ActivityHistory && originalInput is null
            && initiator == SecurityAuditInitiator.TypedCommand && origin == RequestOrigin.LocalUi
            ? chatCommandCapture.Value?.TypedActivityOpening : null;
        var captured = typedOpening ?? originalInput ?? CaptureManualCallInput(origin, CallPolicyRevision);
        if (command.Target == WorkspaceSurfaceTarget.NamedConversationChoice)
        {
            var reply = namedConversationReply;
            if (reply is null || !captured.Eligible() || !reply.AcceptInput())
            {
                ReportHostInteractionFailure("That conversation choice is closed or out of date. Open the named conversation again.");
                return;
            }
            reply.Acknowledge(origin);
        }
        var revision = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var chatSource = chatCommandCapture.Value?.SourceCurrent;
        var sourceText = CommandText;
        var owner = captured.NavigationOwnerRevision;
        var name = AssistantName;
        var initiallyAdmitted = typedOpening is not null
            ? captured.Origin == RequestOrigin.LocalUi && captured.InputRevision == revision - 1 && captured.Eligible()
            : captured.NavigationInitiallyAdmitted && captured.Eligible() && !IsProtectedCall;
        bool WaitingInputCurrent() => captured.AssistantNameRevision == assistantNameConfiguration.Get().Revision
            && captured.OwnershipBindingRevision == Interlocked.Read(ref settingsOwnershipBindingRevision)
            && captured.InputRevision == (originalInput is null ? revision : revision - 1);
        var questions = command.Target == WorkspaceSurfaceTarget.OpenNamedConversation && origin == RequestOrigin.ActivatedVoice
            ? new OwnedSkillQuestionContinuation(captured.Eligible, captured.SkillQuestionEligible, () => voiceRecognition.Generation) : null;
        bool Stable() => initiallyAdmitted && (questions?.IsCurrent() ?? captured.Eligible())
            && (typedOpening is not null || !IsProtectedCall)
            && (chatSource is null || chatSource())
            && (command.Target is not (WorkspaceSurfaceTarget.OpenNamedConversation or WorkspaceSurfaceTarget.NamedConversationChoice
                or WorkspaceSurfaceTarget.ObservedResult) || CanEnterRetainedAnswerRead)
            && (command.Target != WorkspaceSurfaceTarget.WaitingQuestions || WaitingInputCurrent())
            && captured.Revision == CallPolicyRevision && owner == auditImpactOwnerRevision()
            && captured.AssistantNameRevision == assistantNameConfiguration.Get().Revision
            && captured.OwnershipBindingRevision == Interlocked.Read(ref settingsOwnershipBindingRevision)
            && string.Equals(name, AssistantName, StringComparison.Ordinal);
        bool InputCurrent() => revision == Interlocked.Read(ref workspaceSurfaceInputRevision)
                && string.Equals(sourceText, CommandText, StringComparison.Ordinal)
            || command.Target == WorkspaceSurfaceTarget.OpenNamedConversation
                && Interlocked.Read(ref workspaceSurfaceInputRevision) <= revision + 1
                && WorkspaceSurfaceCommand.Parse(CommandText, AssistantName)?.Target == WorkspaceSurfaceTarget.NamedConversationChoice;
        var retired = false;
        bool Admitted()
        {
            if (!Stable() || !InputCurrent()) { retired = true; }
            return !retired;
        }
        if (!Admitted())
        {
            if (command.Target == WorkspaceSurfaceTarget.ActivityHistory)
            {
                ReportHostInteractionFailure(!CanRevealPrivatePresentation || !IsHostInputEligible ? ActivityHistoryAccessFailure()
                    : IsProtectedCall && typedOpening is null
                        ? "During a protected call, choose Activity history in the sidebar or type \"open activity history\" in chat."
                        : "The request or app access changed. Choose Activity history in the workbench.");
                return;
            }
            ReportHostInteractionFailure(IsProtectedCall
                ? "That window cannot be opened during a protected call. Wait until the call has ended, then make a new request."
                : "That window was not opened because the original request or app access changed. Make a new request in the unlocked app.");
            return;
        }
        if (WorkspaceSurfaceRequested is not { } handler)
        {
            ReportHostInteractionFailure("That window is not available in this app instance because its window service is not connected. There is no available setup action here.");
            return;
        }
        if (command.Target == WorkspaceSurfaceTarget.WaitingQuestions)
        {
            await ReadWaitingQuestionsAsync(handler, Admitted, origin);
            return;
        }
        if (command.Target != WorkspaceSurfaceTarget.OpenNamedConversation)
        {
            await HostRequestRunner.RunAsync(origin, () => handler(new(command.Target, Admitted, command.SessionPosition,
                command.ConversationName, origin, command.ObservationName, command.ChoiceNumber)));
            return;
        }
        if (namedConversationReply is not null)
        { ReportHostInteractionFailure("Finish or cancel the current conversation choice first."); return; }
        using var binding = new NamedConversationReply(questions)
        {
            AcceptInput = () =>
            {
                if (!Stable() || retired || Interlocked.Read(ref workspaceSurfaceInputRevision) != revision + 1) { return false; }
                revision = Interlocked.Read(ref workspaceSurfaceInputRevision);
                sourceText = CommandText;
                return true;
            },
        };
        namedConversationReply = binding;
        try
        {
            await RunTranscriptOperationAsync(origin, () => handler(new(command.Target, Admitted, command.SessionPosition,
                command.ConversationName, origin, command.ObservationName)
            {
                VoiceChoice = questions is null ? null : (text, current, token) =>
                    ReadNamedConversationChoices(text, () => Admitted() && current(), binding, token),
            }));
        }
        finally { if (ReferenceEquals(namedConversationReply, binding)) { namedConversationReply = null; } }
    }

    private async Task<int?> ReadNamedConversationChoices(string text, Func<bool> current,
        NamedConversationReply binding, CancellationToken token)
    {
        await SpeakExactQuestionAsync(text, current, token);
        if (voiceRecognition is not IQuestionVoiceRecognitionService recognizer)
        { throw new InvalidOperationException("The exact conversation reply capture is unavailable."); }
        if (conversationalReplies?.Get()?.Enabled != true)
        {
            binding.OpenManual(recognizer);
            return null;
        }
        var preference = conversationalReplies.Get();
        var admission = ObserveQuestionVoiceAdmission();
        if (admission is null || sessionRoutingVoiceRequest is not null || !sessionRoutingVoiceRetirement.IsCompletedSuccessfully
            || Volatile.Read(ref pushToTalkHeld) != 0 || Volatile.Read(ref listeningStopRequests) != 0 || listeningStop.IsStopping)
        { throw new InvalidOperationException("Automatic conversation choice capture is unavailable."); }
        bool Current() => current() && conversationalReplies.Get() == preference && ObserveQuestionVoiceAdmission() == admission;
        var original = HostActivity.RequireCurrent();
        var wake = wakeDispatch.Value;
        var request = new SessionRoutingVoiceRequest(string.Empty, original.Request, Current, recognizer,
            wake is null ? null : handsFreeVoice!.CaptureRoutingContinuation(wake.Transcript, wake.Activation.Request),
            routingCaptureRelease);
        var capture = request.Capture;
        if (capture is null || !capture.IsCaptureQuiescent || !request.IsCurrent)
        { request.ReleaseOwner(); throw new InvalidOperationException("Conversation choice capture ownership is unavailable."); }
        await using var cancellation = new ExactReplyCancellation(token);
        var answer = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var joined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sessionRoutingVoiceRetirement = joined.Task;
        sessionRoutingVoiceRequest = request;
        confirmationReplyCancellation = cancellation;
        var generation = -1L;
        var opened = false;
        bool Exact() => Current() && request.IsLive && !cancellation.IsCancellationRequested;
        void Changed(object? sender, PropertyChangedEventArgs args) { if (!Exact()) { cancellation.Cancel(); } }
        void Recognized(object? sender, VoiceTranscriptEventArgs args)
        {
            if (args.Generation != generation || capture.CaptureGeneration != generation) { return; }
            var parsed = Exact() && args.ActivationEvidence is null ? WorkspaceSurfaceCommand.Parse(args.Transcript, AssistantName) : null;
            answer.TrySetResult(parsed?.Target == WorkspaceSurfaceTarget.NamedConversationChoice ? parsed.ChoiceNumber ?? 0 : null);
        }
        void Completed(object? sender, VoiceRecognitionCompletedEventArgs args)
        { if (args.Generation == generation) { answer.TrySetResult(null); } }
        void Failed(object? sender, VoiceRecognitionFailureEventArgs args)
        { if (args.Generation == generation) { answer.TrySetResult(null); } }
        void CaptureChanged(object? sender, VoiceCaptureStateChangedEventArgs args)
        { if (!Exact() || generation >= 0 && capture.CaptureGeneration != generation) { cancellation.Cancel(); } }
        PropertyChanged += Changed;
        capture.TranscriptRecognized += Recognized;
        capture.RecognitionCompleted += Completed;
        capture.RecognitionFailed += Failed;
        capture.CaptureStateChanged += CaptureChanged;
        IDisposable? handover = null;
        ExceptionDispatchInfo? failure = null;
        int? result = null;
        try
        {
            if (!request.BeginHandover() || !Exact()) { throw new OperationCanceledException("Conversation reply source changed."); }
            handover = binding.Questions!.OpenExact(capture);
            opened = true;
            await request.OpenAsync(admission.Microphone, WorkspaceSurfaceCommand.FixedPhrases
                .Where(phrase => phrase.StartsWith("conversation choice ", StringComparison.Ordinal)), Exact, cancellation.Token);
            generation = capture.CaptureGeneration;
            request.Acknowledge(generation);
            if (!Exact() || !capture.AcceptCaptureGeneration(generation))
            { throw new OperationCanceledException("Conversation reply capture was not acknowledged."); }
            binding.Questions.AcknowledgeExact(generation);
#pragma warning disable VSTHRD003 // One owned utterance, bounded by the recognizer and chooser lifetime.
            result = await answer.Task.WaitAsync(cancellation.Token);
#pragma warning restore VSTHRD003
        }
        catch (OperationCanceledException) { ReportHostInteractionFailure("Conversation choice was cancelled or changed. Nothing was opened."); }
        finally
        {
            try
            {
                if (opened) { await request.ReleaseAsync(generation); }
                if (!Current() || !request.IsCurrent || cancellation.IsCancellationRequested) { result = null; }
            }
            catch (Exception exception) { failure = ExceptionDispatchInfo.Capture(exception); }
            finally
            {
                PropertyChanged -= Changed;
                capture.TranscriptRecognized -= Recognized;
                capture.RecognitionCompleted -= Completed;
                capture.RecognitionFailed -= Failed;
                capture.CaptureStateChanged -= CaptureChanged;
                confirmationReplyCancellation = null;
                handover?.Dispose();
                if (ReferenceEquals(sessionRoutingVoiceRequest, request)) { sessionRoutingVoiceRequest = null; }
                request.ReleaseOwner();
                if (failure is null) { joined.TrySetResult(); } else { joined.TrySetException(failure.SourceException); }
            }
        }
        failure?.Throw();
        if (result is null) { ReportHostInteractionFailure("No exact conversation choice was received. Nothing was opened."); }
        return result ?? 0;
    }

    private async Task ReadWaitingQuestionsAsync(Func<WorkspaceSurfaceNavigation, Task> handler,
        Func<bool> admitted, Kora.Core.Hosting.RequestOrigin origin)
    {
        using var activity = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, origin);
        using var cancellation = new CancellationTokenSource();
        void CheckCurrency(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (!admitted()) { cancellation.Cancel(); }
        }
        void ClosePrivacy(object? sender, EventArgs args) => cancellation.Cancel();
        PropertyChanged += CheckCurrency;
        PrivacyClosureRequested += ClosePrivacy;
        var navigation = new WorkspaceSurfaceNavigation(WorkspaceSurfaceTarget.WaitingQuestions, admitted, Origin: origin)
        {
            Request = activity.Request,
            CancellationToken = cancellation.Token,
        };
        try
        {
            await handler(navigation);
            if (!admitted() || cancellation.IsCancellationRequested)
            {
                navigation.Outcome = WorkspaceSurfaceNavigationOutcome.Cancelled;
            }
            activity.Complete(navigation.Outcome switch
            {
                WorkspaceSurfaceNavigationOutcome.Completed => HostOperationOutcome.Completed,
                WorkspaceSurfaceNavigationOutcome.Cancelled => HostOperationOutcome.Cancelled,
                _ => HostOperationOutcome.Failed,
            });
            if (navigation.Outcome != WorkspaceSurfaceNavigationOutcome.Completed)
            {
                ReportHostInteractionFailure(navigation.Outcome == WorkspaceSurfaceNavigationOutcome.Cancelled
                    ? "Access to waiting requests changed. Open Sessions to check its current questions and permission requests."
                    : "The separate work overview has been removed. In Sessions, choose Open next conversation beside a waiting request, or ask to open next request. No saved-session overview was read.");
            }
        }
        catch
        {
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
        finally
        {
            PropertyChanged -= CheckCurrency;
            PrivacyClosureRequested -= ClosePrivacy;
        }
    }
}
