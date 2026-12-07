using System.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Auditing;
using Kora.Tools.Files;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private LocalFilePreview? filePreview;
    private IUserFilePicker? filePicker;
    private IUserFolderPicker? folderPicker;
    private LocalFileSearch? fileSearch;
    private LocalFileRefresh? fileRefresh;
    private SessionFileAttachmentService? sessionFiles;
    public void BindSessionAttachments(SessionFileAttachmentService service)
    {
        if (sessionFiles is not null) { throw new InvalidOperationException("Session attachment service is already bound."); }
        sessionFiles = service;
    }
    public LocalFileReview? FileReview => filePreview?.Review;
    public LocalFileRevision? FileRevision => filePreview?.Current;
    public LocalFolderReview? FolderReview => filePreview?.FolderReview;
    public LocalFolderRevision? FolderRevision => filePreview?.CurrentFolder;
    public event EventHandler? FilePreviewChanged;
    public event EventHandler? FileInspectionRequested;
    public event EventHandler<LocalFileSearchEventArgs>? FileSearchRequested;
    private Func<bool>? fileSearchVoiceAdmission;

    private async Task ExecuteFileSearchCommandAsync(LocalFileCommand command, SecurityAuditInitiator initiator,
        bool activationPrefixed)
    {
        if (command.Operation is LocalFileOperation.FolderAnswerQuestion or LocalFileOperation.ChooseFolderExcerpts)
        {
            await ExecuteFolderAnswerVoiceAsync(command, activationPrefixed);
            return;
        }
        folderAnswerVoiceReview = null;
        if (command.Operation == LocalFileOperation.AnswerQuestion)
        {
            await ExecuteFileAnswerVoiceAsync(command, activationPrefixed);
            return;
        }
        fileAnswerVoiceReview = null;
        Transcript = "Local preview search requested. Search text and matches will not be spoken.";
        var origin = OriginalOrigin(initiator);
        var call = CallPolicyRevision;
        var voice = Volatile.Read(ref voiceRecoveryRevision);
        var input = Interlocked.Read(ref approvalPreparationRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var file = FileRevision;
        var folder = FolderRevision;
        bool Current() => IsClipboardEligible(origin, call) && CanRevealPrivatePresentation
            && isAssistantNameAvailable && name == assistantNameConfiguration.Get().Revision
            && input == Interlocked.Read(ref approvalPreparationRevision)
            && privacy == privacyObservation.Current.TopologyRevision && owner == auditImpactOwnerRevision()
            && ReferenceEquals(FileRevision, file) && ReferenceEquals(FolderRevision, folder)
            && (origin != RequestOrigin.ActivatedVoice || (activationPrefixed && IsVoiceEnabled && HasVoiceConsent
                && voiceOwnershipEligible() && voice == Volatile.Read(ref voiceRecoveryRevision)));
        if (command.Query is null || fileSearch is null || fileSearchVoiceAdmission is not null || !Current()
            || (command.IsFolder ? folder is null || file is not null : file is null || folder is not null))
        {
            PresentFileSearchOutcome("Search did not run. Open and confirm a preview of the requested file or folder, "
                + "then use search file or search folder with a single-line query of at most 256 characters and 512 UTF-8 bytes.");
            return;
        }
        using var request = new LocalFileSearchEventArgs(file?.Reference, folder?.Reference, command.Query, Current);
        try
        {
            if (origin == RequestOrigin.ActivatedVoice)
            {
                await SpeakExactQuestionAsync(command.IsFolder
                    ? "Search only the open, confirmed folder preview. Search text, paths and matches will not be spoken."
                    : "Search only the open, confirmed file preview. Search text, paths and matches will not be spoken.",
                    Current, CancellationToken.None);
                fileSearchVoiceAdmission = Current;
            }
            var delivery = new TaskCompletionSource<Task<LocalFileSearchResult?>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var begin = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation, origin);
            uiDispatcher.Post(() =>
            {
                using var activity = begin();
                try
                {
                    if (request.IsCurrent)
                    {
                        FileInspectionRequested?.Invoke(this, EventArgs.Empty);
                        if (request.IsCurrent) { FileSearchRequested?.Invoke(this, request); }
                    }
                    delivery.SetResult(request.Execution ?? Task.FromResult<LocalFileSearchResult?>(null));
                    activity.Complete(request.Execution is null ? HostOperationOutcome.Failed : HostOperationOutcome.Completed);
                }
                catch (Exception exception) when (exception is InvalidOperationException or IOException or ArgumentException)
                {
                    activity.Complete(HostOperationOutcome.Failed);
                    delivery.SetException(exception);
                }
            });
            var result = await await delivery.Task;
            var outcome = result is not null && Current() ? result.Outcome : LocalFileSearchOutcome.Denied;
            var text = outcome switch
            {
                LocalFileSearchOutcome.Matched => $"Search found {result!.MatchingChunks} matching chunks"
                    + (result.Truncated ? ". Only the bounded results are shown." : "."),
                LocalFileSearchOutcome.NoMatch => "Search found no matches.",
                _ => "Search did not complete. Open and confirm the file or folder preview, then search again.",
            };
            PresentFileSearchOutcome(text, outcome);
            if (origin == RequestOrigin.ActivatedVoice && Current())
            { await SpeakExactQuestionAsync(text, Current, CancellationToken.None); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            // Native exceptions may contain query or source text; disclose only a fixed recovery message.
            PresentFileSearchOutcome("Search did not complete. Check the open preview and speech output settings, then search again.");
        }
        finally { fileSearchVoiceAdmission = null; }
    }

    private void PresentFileSearchOutcome(string text, LocalFileSearchOutcome outcome = LocalFileSearchOutcome.Denied)
    {
        if (disposed || !IsHostInputEligible) { return; }
        Transcript = text;
        ShowInformation("Local preview search: " + outcome, text);
    }

    private bool IsLocalFileSearchEligible(RequestOrigin origin, long call, Func<bool>? voiceAdmission) =>
        IsClipboardEligible(origin, call) && (origin != RequestOrigin.ActivatedVoice
            || (voiceAdmission is not null && ReferenceEquals(voiceAdmission, fileSearchVoiceAdmission) && voiceAdmission()));

    public void BindFilePreview(LocalFilePreview service, IUserFilePicker picker, LocalFileSearch? search = null,
        IUserFolderPicker? folders = null, LocalFileRefresh? refresh = null)
    {
        if (filePreview is not null) { throw new InvalidOperationException("File preview is already bound."); }
        filePreview = service;
        filePicker = picker;
        fileSearch = search;
        folderPicker = folders;
        fileRefresh = refresh;
        service.Changed += OnFilePreviewChanged;
    }

    private void OnFilePreviewChanged(object? sender, EventArgs args) => uiDispatcher.Post(() =>
    {
        OnPropertyChanged(nameof(IsCancelTaskVisible));
        FilePreviewChanged?.Invoke(this, EventArgs.Empty);
    });

    public Task PreviewFileAsync() => HostRequestRunner.RunAsync(HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi,
        () => RouteTranscriptAsync("preview file", 1, Kora.Core.Auditing.SecurityAuditInitiator.LocalUser,
            Interlocked.Read(ref manualCallSpeechRevision)));

    public Task PreviewFolderAsync() => HostRequestRunner.RunAsync(HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi,
        () => RouteTranscriptAsync("preview folder", 1, Kora.Core.Auditing.SecurityAuditInitiator.LocalUser,
            Interlocked.Read(ref manualCallSpeechRevision)));

    public async Task ConfirmFilePreviewAsync(Guid reviewId)
    {
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        var reviewed = FileReview;
        var folder = FolderReview;
        var original = reviewed?.Request ?? folder?.Request;
        var cause = reviewed?.Cause ?? folder?.Cause;
        if (origin != RequestOrigin.LocalUi || filePreview is null || original is null
            || (reviewed?.ReviewId ?? folder!.ReviewId) != reviewId)
        {
            PresentFileOutcome(LocalFileOutcome.Stale);
            return;
        }
        var request = new HostRequest(new(Guid.NewGuid()), original.SessionId, original.TaskId, origin);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request,
            [new ActivityLink(cause!.Value)]);
        var callRevision = CallPolicyRevision;
        var outcome = reviewed is not null
            ? await filePreview.ConfirmAsync(reviewId, () => IsClipboardEligible(RequestOrigin.LocalUi, callRevision), CancellationToken.None)
            : await filePreview.ConfirmFolderAsync(reviewId, () => IsClipboardEligible(RequestOrigin.LocalUi, callRevision), CancellationToken.None);
        PresentFileOutcome(outcome);
        activity.Complete(outcome == LocalFileOutcome.Admitted ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
    }

    public void ClearFilePreview()
    {
        fileAnswerVoiceReview = null;
        fileReadVoiceReview = null;
        filePreview?.Clear();
        sessionFiles?.Revoke();
    }

    public Task RefreshFilePreviewAsync(LocalFileReference exactSource)
    {
        if (FileRevision is not { } admitted || admitted.Reference != exactSource)
        {
            PresentFileOutcome(LocalFileOutcome.Stale);
            return Task.CompletedTask;
        }
        return RefreshPreviewAsync(admitted.Review.Request, admitted.Review.Cause,
            gate => fileRefresh!.ExecuteAsync(exactSource, gate, CancellationToken.None));
    }

    public Task RefreshFolderPreviewAsync(LocalFolderReference exactSource)
    {
        if (FolderRevision is not { } admitted || admitted.Reference != exactSource)
        {
            PresentFileOutcome(LocalFileOutcome.Stale);
            return Task.CompletedTask;
        }
        return RefreshPreviewAsync(admitted.Review.Request, admitted.Review.Cause,
            gate => fileRefresh!.ExecuteAsync(exactSource, gate, CancellationToken.None));
    }

    private async Task RefreshPreviewAsync(HostRequest original, ActivityContext cause,
        Func<Func<bool>, Task<LocalFileOutcome>> refresh)
    {
        if (HostActivity.HasScope && HostActivity.Current is null)
        {
            PresentFileOutcome(LocalFileOutcome.Stale);
            return;
        }
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        var callRevision = CallPolicyRevision;
        var voiceRevision = Volatile.Read(ref voiceRecoveryRevision);
        bool Eligible() => IsClipboardEligible(origin, callRevision)
            && (origin != RequestOrigin.ActivatedVoice || (IsVoiceEnabled && HasVoiceConsent
                && Volatile.Read(ref voiceRecoveryRevision) == voiceRevision));
        if (fileRefresh is null || !Eligible())
        {
            PresentFileOutcome(LocalFileOutcome.Stale);
            return;
        }
        // The host-held admission, not command text or incoming trace headers, selects this continuation.
        var request = new HostRequest(new(Guid.NewGuid()), original.SessionId, original.TaskId, origin);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request,
            [new ActivityLink(cause)]);
        ShowInformation("Explicit local preview refresh requested",
            "Starting a fresh metadata review of the exact admitted physical source. The old immutable preview and citations "
            + "are retired when this operation starts; no content is read until a separate new confirmation in the review or by voice after readback. "
            + "If refresh fails or is cancelled, use the native picker for a fresh review. Original files are never modified.");
        var outcome = await refresh(Eligible);
        PresentFileOutcome(outcome);
        activity.Complete(outcome == LocalFileOutcome.Reviewed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
    }

    public Task<LocalFileSearchResult> SearchFileAsync(LocalFileReference exactSource, string query) =>
        SearchFileAsync(exactSource, query, LocalFileRetrievalMode.LexicalLines, CancellationToken.None);

    public async Task<LocalFileSearchResult> SearchFileAsync(LocalFileReference exactSource, string query,
        LocalFileRetrievalMode mode, CancellationToken cancellationToken)
    {
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        var callRevision = CallPolicyRevision;
        var voiceAdmission = fileSearchVoiceAdmission;
        if ((HostActivity.HasScope && HostActivity.Current is null) || fileSearch is null || FileRevision is not { } admitted
            || admitted.Reference != exactSource || !IsLocalFileSearchEligible(origin, callRevision, voiceAdmission))
        {
            return LocalFileSearchResult.Empty(LocalFileSearchOutcome.Stale, DateTimeOffset.UtcNow, mode);
        }
        var request = new HostRequest(new(Guid.NewGuid()), admitted.Review.Request.SessionId, admitted.Review.Request.TaskId, origin);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request,
            [new ActivityLink(admitted.Review.Cause)]);
        var result = await fileSearch.ExecuteAsync(exactSource, query, mode,
            () => IsLocalFileSearchEligible(origin, callRevision, voiceAdmission), cancellationToken);
        result = FileRevision?.Reference == exactSource && IsLocalFileSearchEligible(origin, callRevision, voiceAdmission)
            ? result : LocalFileSearchResult.Empty(LocalFileSearchOutcome.Stale, result.ObservedAt, mode);
        activity.Complete(result.Outcome is LocalFileSearchOutcome.Matched or LocalFileSearchOutcome.NoMatch
            ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
        return result;
    }

    public Task<LocalFileSearchResult> SearchFolderAsync(LocalFolderReference exactSource, string query) =>
        SearchFolderAsync(exactSource, query, LocalFileRetrievalMode.LexicalLines, CancellationToken.None);

    public async Task<LocalFileSearchResult> SearchFolderAsync(LocalFolderReference exactSource, string query,
        LocalFileRetrievalMode mode, CancellationToken cancellationToken)
    {
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        var callRevision = CallPolicyRevision;
        var voiceAdmission = fileSearchVoiceAdmission;
        if ((HostActivity.HasScope && HostActivity.Current is null) || fileSearch is null || FolderRevision is not { } admitted
            || admitted.Reference != exactSource || !IsLocalFileSearchEligible(origin, callRevision, voiceAdmission))
        {
            return LocalFileSearchResult.Empty(LocalFileSearchOutcome.Stale, DateTimeOffset.UtcNow, mode);
        }
        var request = new HostRequest(new(Guid.NewGuid()), admitted.Review.Request.SessionId, admitted.Review.Request.TaskId, origin);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request,
            [new ActivityLink(admitted.Review.Cause)]);
        var result = await fileSearch.ExecuteAsync(exactSource, query, mode,
            () => IsLocalFileSearchEligible(origin, callRevision, voiceAdmission), cancellationToken);
        result = FolderRevision?.Reference == exactSource && IsLocalFileSearchEligible(origin, callRevision, voiceAdmission)
            ? result : LocalFileSearchResult.Empty(LocalFileSearchOutcome.Stale, result.ObservedAt, mode);
        activity.Complete(result.Outcome is LocalFileSearchOutcome.Matched or LocalFileSearchOutcome.NoMatch
            ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
        return result;
    }

    public sealed class LocalFileSearchEventArgs : EventArgs, IDisposable
    {
        private string? query;
        private bool disposed;
        private readonly Func<bool> current;
        internal LocalFileSearchEventArgs(LocalFileReference? file, LocalFolderReference? folder, string query, Func<bool> current)
        {
            File = file;
            Folder = folder;
            this.query = query;
            this.current = current;
        }
        public LocalFileReference? File { get; }
        public LocalFolderReference? Folder { get; }
        public bool IsCurrent => !disposed && current();
        internal Task<LocalFileSearchResult?>? Execution { get; private set; }
        public bool TryExecute(Func<string, Func<bool>, Task<LocalFileSearchResult?>> execute)
        {
            if (query is null || !IsCurrent) { return false; }
            var literal = query;
            query = null;
            Execution = execute(literal, () => IsCurrent);
            return true;
        }
        public void Dispose() { disposed = true; query = null; }
    }

    private async Task ExecuteFileCommandAsync(LocalFileCommand command, bool activationPrefixed)
    {
        if (command.Operation is LocalFileOperation.ConfirmFolderAnswer or LocalFileOperation.CancelFolderAnswer)
        {
            await ExecuteFolderAnswerVoiceAsync(command, activationPrefixed);
            return;
        }
        folderAnswerVoiceReview = null;
        if (command.Operation is LocalFileOperation.ConfirmAnswer or LocalFileOperation.CancelAnswer)
        {
            await ExecuteFileAnswerVoiceAsync(command, activationPrefixed);
            return;
        }
        fileAnswerVoiceReview = null;
        if (command.Operation is LocalFileOperation.ConfirmRead or LocalFileOperation.ConfirmFolderRead or LocalFileOperation.CancelRead)
        {
            await ExecuteFileReadVoiceAsync(command.Operation, activationPrefixed);
            return;
        }
        fileReadVoiceReview = null;
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var callRevision = CallPolicyRevision;
        var voiceRevision = Volatile.Read(ref voiceRecoveryRevision);
        bool Eligible() => IsClipboardEligible(origin, callRevision)
            && (origin != RequestOrigin.ActivatedVoice || (IsVoiceEnabled && HasVoiceConsent
                && Volatile.Read(ref voiceRecoveryRevision) == voiceRevision));
        if (filePreview is null || filePicker is null || !Eligible())
        {
            PresentFileOutcome(LocalFileOutcome.Denied);
            return;
        }
        if (command.Operation == LocalFileOperation.Invalid)
        {
            PresentFileOutcome(LocalFileOutcome.Denied);
            return;
        }
        if (command.Operation == LocalFileOperation.Clear)
        {
            filePreview.Clear();
            PresentFileOutcome(LocalFileOutcome.Cleared);
            return;
        }
        if (command.Operation == LocalFileOperation.Inspect)
        {
            if (FileRevision is null && FolderRevision is null) { PresentFileOutcome(LocalFileOutcome.Stale); return; }
            FileInspectionRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (command.Operation == LocalFileOperation.Answer)
        {
            if (FileRevision is null) { PresentFileOutcome(LocalFileOutcome.Stale); return; }
            FileAnswerRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (command.Operation == LocalFileOperation.Refresh)
        {
            if (FileRevision is not { } exact) { PresentFileOutcome(LocalFileOutcome.Stale); return; }
            await RefreshFilePreviewAsync(exact.Reference);
            return;
        }
        if (command.Operation == LocalFileOperation.RefreshFolder)
        {
            if (FolderRevision is not { } exact) { PresentFileOutcome(LocalFileOutcome.Stale); return; }
            await RefreshFolderPreviewAsync(exact.Reference);
            return;
        }
        if (command.Operation == LocalFileOperation.SelectFolder && folderPicker is null)
        {
            PresentFileOutcome(LocalFileOutcome.Unavailable);
            return;
        }
        var outcome = command.Operation == LocalFileOperation.SelectFolder
            ? await filePreview.SelectFolderAsync(folderPicker!, Eligible, CancellationToken.None)
            : await filePreview.SelectAsync(filePicker, Eligible, CancellationToken.None);
        PresentFileOutcome(outcome);
    }

    private void PresentFileOutcome(LocalFileOutcome outcome)
    {
        if (disposed || !IsHostInputEligible) { return; }
        ShowInformation("Local file preview: " + outcome,
            "Select one fixed-drive UTF-8 .txt, .md or .markdown file (256 KiB maximum). "
            + "The native metadata review requires exact confirmation before content is read. "
            + "Paths supplied in speech/text are proposals only: use the native picker. "
            + "Untrusted plain text may contain secrets; preview alone grants no rendering, execution, clipboard, model, egress, persistence or automatic refresh. "
            + "A failed selection admits nothing: resolve access/policy and select a fresh supported file. Unverified native release blocks clean handoff/exit and requires restart. "
            + "Close, clear, cancel, privacy closure or ownership loss discards the preview. "
            + "Search/inspect file opens bounded native lexical search of this exact admitted revision only. "
            + $"Preview folder reviews all immediate files only: {LocalFolderPolicy.MaximumFiles} files / "
            + $"{LocalFolderPolicy.MaximumCombinedBytes} combined bytes maximum; 256 KiB per file. "
            + "Any subdirectory, unsupported file or failed item rejects the whole selection. Search/inspect folder focuses native lexical search. "
            + PreparedLocalSearchCommand.Syntax + " "
            + "Refresh file/folder reopens only the exact admitted physical source for a fresh metadata review; confirm again before reads. "
            + "Starting refresh retires the old preview and citations. Failure/cancel leaves no preview; use the native picker again. "
            + "Missing/replaced or aliased original roots cannot be rebound by refresh. Original files are never modified. "
            + "Durable single-file Session attachment requires separate native metadata/durable-copy consent in Sessions; this preview never persists. "
            + "Answer file opens a separate native single-file question and explicit local-model-use request. "
            + "Preview consent alone never admits model use; source-use policy and qualified local runtime are separately required. "
            + "Managed knowledge sources, durable folders/versions and persistent/vector indexes are unavailable.");
    }

    private void DisposeFilePreview()
    {
        fileReadVoiceReview = null;
        sessionFiles?.Revoke();
        if (filePreview is null) { return; }
        filePreview.Changed -= OnFilePreviewChanged;
        filePreview.Dispose();
    }
}
