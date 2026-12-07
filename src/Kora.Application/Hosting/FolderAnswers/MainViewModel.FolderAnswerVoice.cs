using System.Diagnostics;
using Kora.Core.Context;
using Kora.Core.Context.FolderAnswers;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private LocalFolderAnswerVoiceEventArgs? folderAnswerVoiceReview;
    private LocalFolderAnswerVoiceEventArgs? folderAnswerVoiceActive;
    private Func<bool>? folderAnswerVoiceOperationCurrent;
    private bool folderAnswerVoiceBusy;
    public event EventHandler<LocalFolderAnswerVoiceEventArgs>? FolderAnswerVoiceRequested;

    public sealed class LocalFolderAnswerVoiceEventArgs : EventArgs
    {
        private readonly Func<bool> eligible;
        private Func<bool>? nativeCurrent;
        private Func<Task<FolderAnswerPreparation?>>? prepare;
        private Func<IReadOnlyList<int>, Task<FolderAnswerReview?>>? choose;
        private Func<Task<LocalFileAnswerResult?>>? execute;
        private Action? cancel;

        internal LocalFolderAnswerVoiceEventArgs(LocalFolderRevision source, string question, Func<bool> eligible,
            long input, long surface)
        {
            Source = source.Reference;
            Question = question;
            this.eligible = eligible;
            InputRevision = input;
            SurfaceRevision = surface;
            var request = new HostRequest(new(Guid.NewGuid()), source.Review.Request.SessionId,
                source.Review.Request.TaskId, RequestOrigin.ActivatedVoice);
            Target = LocalContextSessionTarget.ReviewedFresh(request, HostRequest.Create(RequestOrigin.ActivatedVoice));
        }

        public LocalFolderReference Source { get; }
        public string Question { get; }
        public LocalContextSessionTarget Target { get; }
        public bool IsCurrent => eligible() && nativeCurrent?.Invoke() == true;
        internal long InputRevision { get; set; }
        internal long SurfaceRevision { get; set; }
        internal FolderAnswerReview? Retrieved { get; set; }
        internal FolderAnswerReview? Selected { get; set; }

        public bool TryBind(Func<bool> current, Func<Task<FolderAnswerPreparation?>> review,
            Func<IReadOnlyList<int>, Task<FolderAnswerReview?>> select, Func<Task<LocalFileAnswerResult?>> run,
            Action cancelRequest)
        {
            if (prepare is not null || !eligible() || !current()) { return false; }
            nativeCurrent = current;
            prepare = review;
            choose = select;
            execute = run;
            cancel = cancelRequest;
            return true;
        }

        internal Task<FolderAnswerPreparation?> PrepareAsync() => prepare!();
        internal Task<FolderAnswerReview?> ChooseAsync(IReadOnlyList<int> numbers) => choose!(numbers);
        internal Task<LocalFileAnswerResult?> ExecuteAsync() => execute!();
        internal void Cancel() => cancel!();
    }

    private async Task ExecuteFolderAnswerVoiceAsync(LocalFileCommand command, bool activationPrefixed)
    {
        const string refused = "Folder answer not confirmed. Open and confirm a folder preview, say answer folder question "
            + "with a single-line question of at most 256 characters and 512 UTF-8 bytes, then choose folder excerpts "
            + "using the displayed numbers. Review the chosen excerpts before separately saying confirm folder answer or cancel folder answer.";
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
        var source = FolderRevision;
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
            && ReferenceEquals(FolderRevision, source) && FileRevision is null;
        bool CurrentInput() => Authority() && input == Interlocked.Read(ref approvalPreparationRevision)
            && surface == Interlocked.Read(ref workspaceSurfaceInputRevision);
        var previous = folderAnswerVoiceReview;
        folderAnswerVoiceReview = null;
        if (folderAnswerVoiceBusy || folderAnswer is null || source is null || !CurrentInput()) { return; }
        folderAnswerVoiceBusy = true;
        try
        {
            if (command.Operation == LocalFileOperation.CancelFolderAnswer)
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                Transcript = "Folder answer cancelled. No answer claimed.";
                return;
            }
            LocalFolderAnswerVoiceEventArgs reviewed;
            if (command.Operation == LocalFileOperation.FolderAnswerQuestion)
            {
                await OnFileAnswerUiAsync(() => previous?.Cancel());
                if (command.Query is null) { return; }
                reviewed = new(source, command.Query, Authority, input, surface);
                await SpeakExactQuestionAsync("Search only the confirmed folder snapshot for the question shown on screen. "
                    + "No model request will run. The question, paths and excerpts will not be spoken.", CurrentInput, CancellationToken.None);
                if (!CurrentInput()) { return; }
                folderAnswerVoiceActive = reviewed;
                folderAnswerVoiceOperationCurrent = () => CurrentInput() && reviewed.IsCurrent;
                FolderAnswerPreparation? preparation = null;
                await OnFileAnswerUiAsync(async () =>
                {
                    using var activity = HostActivity.BeginRoot(reviewed.Target.SourceRequest, HostActivityLayer.Application,
                        HostOperation.Request, [new ActivityLink(source.Review.Cause)]);
                    FolderAnswerVoiceRequested?.Invoke(this, reviewed);
                    if (CurrentInput() && reviewed.IsCurrent) { preparation = await reviewed.PrepareAsync(); }
                    activity.Complete(preparation?.Review is not null ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                });
                if (!CurrentInput() || !reviewed.IsCurrent) { return; }
                if (preparation?.Review is not { } retrieved)
                {
                    Transcript = "Folder excerpt review: " + (preparation?.Outcome ?? LocalFileAnswerOutcome.Unavailable)
                        + ". No model was invoked. Check the question and open folder preview before reviewing again.";
                    return;
                }
                if (!ReferenceEquals(retrieved.Source, source) || !ReferenceEquals(retrieved.Target, reviewed.Target)
                    || !string.Equals(retrieved.Question, reviewed.Question, StringComparison.Ordinal) || retrieved.IsUserSelected) { return; }
                reviewed.Retrieved = retrieved;
                folderAnswerVoiceReview = reviewed;
                Transcript = $"Folder excerpts ready: {retrieved.Search.Citations.Count} retrieved excerpts. None is chosen. "
                    + "Say choose folder excerpts followed by the displayed numbers separated by commas, or cancel folder answer.";
                return;
            }
            var revisionStep = command.Operation == LocalFileOperation.ChooseFolderExcerpts ? 0 : 1;
            if (previous is null || !previous.IsCurrent || input != previous.InputRevision + revisionStep
                || surface != previous.SurfaceRevision + revisionStep
                || !(previous.Selected ?? previous.Retrieved!).IsCurrent(DateTimeOffset.UtcNow)) { return; }
            var raw = previous.Retrieved!;
            reviewed = previous;
            reviewed.InputRevision = input;
            reviewed.SurfaceRevision = surface;
            folderAnswerVoiceActive = reviewed;
            folderAnswerVoiceOperationCurrent = () => CurrentInput() && reviewed.IsCurrent;
            if (command.Operation == LocalFileOperation.ChooseFolderExcerpts)
            {
                if (command.ExcerptNumbers is not { } numbers || numbers.Any(number => number > raw.RetrievedSearch.Citations.Count))
                { return; }
                FolderAnswerReview? chosen = null;
                await OnFileAnswerUiAsync(async () => chosen = await reviewed.ChooseAsync(numbers));
                if (!CurrentInput() || !reviewed.IsCurrent || chosen is null || !chosen.IsUserSelected
                    || !chosen.IsCurrent(DateTimeOffset.UtcNow) || !ReferenceEquals(chosen.Source, source)
                    || !ReferenceEquals(chosen.Target, reviewed.Target)
                    || !string.Equals(chosen.Question, reviewed.Question, StringComparison.Ordinal)
                    || !ReferenceEquals(chosen.RetrievedSearch, raw.RetrievedSearch)
                    || !chosen.Search.Citations.SequenceEqual(numbers.Select(number => raw.RetrievedSearch.Citations[number - 1])))
                { return; }
                reviewed.Selected = chosen;
                var path = source.Review.Metadata.CanonicalPath;
                var folderName = path[(path.LastIndexOf('\\') + 1)..];
                var readback = $"Answer from folder {folderName}: {source.Files.Count} files, "
                    + $"{chosen.Search.Citations.Count} chosen excerpts and "
                    + $"{chosen.RetrievedSearch.Citations.Count - chosen.Search.Citations.Count} omitted retrieved excerpts. "
                    + "One local-only, tool-free model request uses only the chosen excerpts and the question shown on screen. "
                    + "The answer is shown on screen. " + LocalContextSessionTarget.FreshSessionDisclosure
                    + " The question is not saved. The question, excerpts and answer will not be spoken. "
                    + "Say exactly confirm folder answer or cancel folder answer.";
                bool ChosenCurrent() => CurrentInput() && reviewed.IsCurrent && chosen.IsCurrent(DateTimeOffset.UtcNow);
                var reply = await SpeakExactQuestionAsync(readback, ChosenCurrent,
                    new("confirm folder answer", "cancel folder answer"), CancellationToken.None);
                if (!ChosenCurrent()) { return; }
                if (reply == false)
                {
                    await OnFileAnswerUiAsync(reviewed.Cancel);
                    Transcript = "Folder answer cancelled. No answer claimed.";
                    return;
                }
                if (reply is null)
                {
                    if (!AreConversationalRepliesEnabled)
                    {
                        folderAnswerVoiceReview = reviewed;
                        Transcript = "Readback complete. Separately say confirm folder answer or cancel folder answer.";
                    }
                    return;
                }
            }
            if (reviewed.Selected is not { } exact || !exact.IsCurrent(DateTimeOffset.UtcNow)) { return; }
            LocalFileAnswerResult? result = null;
            await OnFileAnswerUiAsync(async () =>
            {
                using var activity = HostActivity.BeginRoot(reviewed.Target.SourceRequest, HostActivityLayer.Application,
                    HostOperation.Request, [new ActivityLink(source.Review.Cause)]);
                if (CurrentInput() && reviewed.IsCurrent) { result = await reviewed.ExecuteAsync(); }
                activity.Complete(result?.Outcome is LocalFileAnswerOutcome.Succeeded or LocalFileAnswerOutcome.Unsupported
                    ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            });
            Transcript = result is not null && CurrentInput() && reviewed.IsCurrent && exact.IsCurrent(DateTimeOffset.UtcNow)
                ? "Local folder answer: " + result.Outcome + ". The one-shot request is consumed; inspect the result on screen."
                : "Local folder answer did not complete. No answer claimed.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            Transcript = refused;
        }
        finally
        {
            folderAnswerVoiceActive = null;
            folderAnswerVoiceOperationCurrent = null;
            folderAnswerVoiceBusy = false;
        }
    }
}
