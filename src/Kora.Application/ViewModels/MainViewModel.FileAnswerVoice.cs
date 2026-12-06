using System.Diagnostics;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private LocalFileAnswerVoiceEventArgs? fileAnswerVoiceReview;
    private LocalFileAnswerVoiceEventArgs? fileAnswerVoiceExecuting;
    private Func<bool>? fileAnswerVoiceExecutionCurrent;
    private bool fileAnswerVoiceBusy;
    private TimeProvider fileAnswerVoiceTime = TimeProvider.System;
    public event EventHandler<LocalFileAnswerVoiceEventArgs>? FileAnswerVoiceRequested;

    public sealed class LocalFileAnswerVoiceEventArgs : EventArgs
    {
        private readonly Func<bool> eligible;
        private Func<bool>? nativeCurrent;
        private Func<Task<LocalFileAnswerResult?>>? execute;
        private Action? cancel;

        internal LocalFileAnswerVoiceEventArgs(LocalFileRevision source, string question, Func<bool> eligible,
            long inputRevision, long surfaceRevision)
        {
            Source = source.Reference;
            Question = question;
            this.eligible = eligible;
            InputRevision = inputRevision;
            SurfaceRevision = surfaceRevision;
            var request = new HostRequest(new(Guid.NewGuid()), source.Review.Request.SessionId,
                source.Review.Request.TaskId, RequestOrigin.ActivatedVoice);
            Target = LocalContextSessionTarget.ReviewedFresh(request, HostRequest.Create(RequestOrigin.ActivatedVoice));
        }

        public LocalFileReference Source { get; }
        public string Question { get; }
        public LocalContextSessionTarget Target { get; }
        public bool IsCurrent => eligible() && nativeCurrent?.Invoke() == true;
        internal long InputRevision { get; }
        internal long SurfaceRevision { get; }

        public bool TryBind(Func<bool> current, Func<Task<LocalFileAnswerResult?>> run, Action cancelRequest)
        {
            if (execute is not null || !eligible() || !current()) { return false; }
            nativeCurrent = current;
            execute = run;
            cancel = cancelRequest;
            return true;
        }

        internal Task<LocalFileAnswerResult?> ExecuteAsync() => execute!();
        internal void Cancel() => cancel!();
    }

    private async Task ExecuteFileAnswerVoiceAsync(LocalFileCommand command, bool activationPrefixed)
    {
        const string refused = "File answer not confirmed. Use answer file question with a bounded literal question, "
            + "review the exact open snapshot, then separately say confirm file answer or cancel file answer.";
        Transcript = refused;
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var call = CallPolicyRevision;
        var voice = Volatile.Read(ref voiceRecoveryRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var voiceOwner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var input = Interlocked.Read(ref approvalPreparationRevision);
        var surface = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var source = FileRevision;
        bool Authority() => origin == RequestOrigin.ActivatedVoice && activationPrefixed
            && IsClipboardEligible(origin, call) && CanRevealPrivatePresentation && IsSpeechResponseEnabled
            && isAssistantNameAvailable && name == assistantNameConfiguration.Get().Revision
            && privacy == privacyObservation.Current.TopologyRevision && owner == auditImpactOwnerRevision()
            && IsVoiceEnabled && HasVoiceConsent && voiceOwnershipEligible()
            && voiceOwner == Interlocked.Read(ref voiceOwnershipBindingRevision)
            && voice == Volatile.Read(ref voiceRecoveryRevision)
            && !IsResponseInteractionPending && composerDictation?.IsActive != true
            && promptInputVoice?.IsActive != true && questionVoiceReplies?.IsActive != true
            && activeCustomizationVoice is null
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls)
            && ReferenceEquals(FileRevision, source) && FolderRevision is null;
        bool CurrentInput() => Authority() && input == Interlocked.Read(ref approvalPreparationRevision)
            && surface == Interlocked.Read(ref workspaceSurfaceInputRevision);
        if (fileAnswerVoiceBusy || fileAnswer is null || source is null || !CurrentInput())
        {
            fileAnswerVoiceReview = null;
            return;
        }
        fileAnswerVoiceBusy = true;
        try
        {
            var previous = fileAnswerVoiceReview;
            fileAnswerVoiceReview = null;
            if (command.Operation == LocalFileOperation.CancelAnswer)
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                Transcript = "File answer cancelled. No answer claimed.";
                return;
            }
            LocalFileAnswerVoiceEventArgs reviewed;
            if (command.Operation == LocalFileOperation.AnswerQuestion)
            {
                if (command.Query is null) { return; }
                var opened = fileAnswerVoiceTime.GetUtcNow();
                reviewed = new(source, command.Query, () => Authority() && fileAnswerVoiceTime.GetUtcNow() >= opened
                    && fileAnswerVoiceTime.GetUtcNow() < opened.AddMinutes(2), input, surface);
                await OnFileAnswerUiAsync(() => FileAnswerVoiceRequested?.Invoke(this, reviewed));
                if (!CurrentInput() || !reviewed.IsCurrent) { return; }
                var path = source.Review.Metadata.CanonicalPath;
                var fileName = path[(path.LastIndexOf('\\') + 1)..];
                var readback = $"Answer from file {fileName}: {source.Review.Metadata.ByteLength} bytes. "
                    + "One local model request uses only this exact snapshot and the question shown on screen. "
                    + "The answer is shown on screen. " + LocalContextSessionTarget.FreshSessionDisclosure
                    + " The question is not saved. The question, file content and answer will not be spoken. "
                    + "Say exactly confirm file answer or cancel file answer.";
                var reply = await SpeakExactQuestionAsync(readback, () => CurrentInput() && reviewed.IsCurrent,
                    new("confirm file answer", "cancel file answer"), CancellationToken.None);
                if (!CurrentInput() || !reviewed.IsCurrent) { return; }
                if (reply == false)
                {
                    await OnFileAnswerUiAsync(reviewed.Cancel);
                    Transcript = "File answer cancelled. No answer claimed.";
                    return;
                }
                if (reply is null)
                {
                    if (!AreConversationalRepliesEnabled)
                    {
                        fileAnswerVoiceReview = reviewed;
                        Transcript = "Readback complete. Separately say confirm file answer or cancel file answer.";
                    }
                    return;
                }
            }
            else
            {
                if (previous is null || !previous.IsCurrent || input != previous.InputRevision + 1
                    || surface != previous.SurfaceRevision + 1) { return; }
                reviewed = previous;
            }
            fileAnswerVoiceExecuting = reviewed;
            fileAnswerVoiceExecutionCurrent = CurrentInput;
            LocalFileAnswerResult? result = null;
            await OnFileAnswerUiAsync(async () =>
            {
                using var activity = HostActivity.BeginRoot(reviewed.Target.SourceRequest, HostActivityLayer.Application,
                    HostOperation.Request, [new ActivityLink(source.Review.Cause)]);
                result = await reviewed.ExecuteAsync();
                activity.Complete(result?.Outcome is LocalFileAnswerOutcome.Succeeded or LocalFileAnswerOutcome.Unsupported
                    or LocalFileAnswerOutcome.NoEvidence ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            });
            Transcript = result is not null && CurrentInput() && reviewed.IsCurrent
                ? "Local file answer: " + result.Outcome + ". The one-shot request is consumed; inspect the result on screen."
                : "Local file answer did not complete. No answer claimed.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            Transcript = refused;
        }
        finally
        {
            fileAnswerVoiceExecuting = null;
            fileAnswerVoiceExecutionCurrent = null;
            fileAnswerVoiceBusy = false;
        }
    }

    private Task OnFileAnswerUiAsync(Action action) => OnFileAnswerUiAsync(() =>
    {
        action();
        return Task.CompletedTask;
    });

    private async Task OnFileAnswerUiAsync(Func<Task> action)
    {
        var completion = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        uiDispatcher.Post(() =>
        {
            try { completion.SetResult(action()); }
            catch (Exception exception) { completion.SetException(exception); }
        });
        await await completion.Task;
    }
}
