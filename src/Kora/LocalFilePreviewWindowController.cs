using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Kora.Application.ViewModels;
using Kora.Application.Presentation;
using Kora.Core.Context;

namespace Kora;

internal sealed class LocalFilePreviewWindowController : IUserFilePicker, IUserFolderPicker, IDisposable
{
    private readonly MainViewModel host;
    private readonly Func<Window> getOwner;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private LocalFilePreviewView? window;
    private Func<Window>? getWorkbench;
    internal LocalFilePreviewView? View => window;
    internal void BindWorkbench(Func<Window> owner) => getWorkbench = owner;
    private Guid showing;
    private bool disposed;
    private bool selecting;
    internal bool IsOwnerInUse => selecting || window is not null;

    internal LocalFilePreviewWindowController(MainViewModel host, Window owner)
        : this(host, () => owner)
    {
    }

    internal LocalFilePreviewWindowController(MainViewModel host, Func<Window> getOwner)
    {
        this.host = host;
        this.getOwner = getOwner;
        host.FilePreviewChanged += OnChanged;
        host.FileInspectionRequested += OnInspectionRequested;
        host.FileSearchRequested += OnSearchRequested;
        host.FileAnswerRequested += OnAnswerRequested;
        host.FileAnswerVoiceRequested += OnAnswerVoiceRequested;
        host.FolderAnswerVoiceRequested += OnFolderAnswerVoiceRequested;
        host.LocalSearchPreparationRequested += OnSearchPreparationRequested;
        timer.Tick += OnChanged;
        timer.Start();
    }

    public async Task<string?> SelectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (disposed || selecting || !Dispatcher.UIThread.CheckAccess())
        {
            throw new InvalidOperationException("Trusted native file selection is unavailable.");
        }
        var owner = getOwner();
        if (!owner.StorageProvider.CanOpen) { throw new InvalidOperationException("Trusted native file selection is unavailable."); }
        selecting = true;
        try
        {
            var selected = await owner.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "Select one UTF-8 text or Markdown file for local review",
                AllowMultiple = false,
                FileTypeFilter = [new("Plain text / Markdown") { Patterns = ["*.txt", "*.md", "*.markdown"] }],
            });
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (selected.Count == 0) { return null; }
                if (selected.Count != 1) { throw new InvalidOperationException("Exactly one local file must be selected."); }
                return selected[0].TryGetLocalPath()
                    ?? throw new InvalidOperationException("Only a native fixed-drive local selection is supported.");
            }
            finally
            {
                foreach (var file in selected) { file.Dispose(); }
            }
        }
        finally
        {
            selecting = false;
        }
    }

    public async Task<string?> SelectFolderAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (disposed || selecting || !Dispatcher.UIThread.CheckAccess())
        {
            throw new InvalidOperationException("Trusted native folder selection is unavailable.");
        }
        var owner = getOwner();
        if (!owner.StorageProvider.CanPickFolder) { throw new InvalidOperationException("Trusted native folder selection is unavailable."); }
        selecting = true;
        try
        {
            var selected = await owner.StorageProvider.OpenFolderPickerAsync(new()
            {
                Title = "Select one folder of immediate UTF-8 text/Markdown files (no subdirectories)",
                AllowMultiple = false,
            });
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (selected.Count == 0) { return null; }
                if (selected.Count != 1) { throw new InvalidOperationException("Exactly one local folder must be selected."); }
                return selected[0].TryGetLocalPath()
                    ?? throw new InvalidOperationException("Only a native fixed-drive local folder selection is supported.");
            }
            finally
            {
                foreach (var folder in selected) { folder.Dispose(); }
            }
        }
        finally
        {
            selecting = false;
        }
    }

    private void OnChanged(object? sender, EventArgs args)
    {
        try { Refresh(); }
        catch (InvalidOperationException)
        {
            CloseView();
            host.ClearFilePreview();
            host.ReportHostInteractionFailure("The file preview closed because something changed. Choose the file again.");
        }
    }

    private void Refresh()
    {
        if (disposed) { return; }
        var revision = host.FileRevision;
        var review = host.FileReview;
        var folderRevision = host.FolderRevision;
        var folderReview = host.FolderReview;
        var id = revision?.RevisionId ?? review?.ReviewId ?? folderRevision?.Reference.RevisionId ?? folderReview?.ReviewId ?? Guid.Empty;
        if (id == showing) { return; }
        CloseView();
        if (id == Guid.Empty) { return; }
        showing = id;
        var view = getWorkbench is not null ? new LocalFilePreviewView(getWorkbench(), host.ReportHostInteractionFailure, host)
            : new LocalFilePreviewWindow(host.ReportHostInteractionFailure, host).View;
        window = view;
        view.Closed += OnClosed;
        if (revision is not null)
        {
            var exactSource = revision.Reference;
            view.ShowRevision(revision, (query, mode, token) => host.SearchFileAsync(exactSource, query, mode, token),
                () => !disposed && ReferenceEquals(window, view) && ReferenceEquals(host.FileRevision, revision),
                () => !disposed && ReferenceEquals(window, view) && host.FileRevision?.Reference == exactSource
                    ? host.RefreshFilePreviewAsync(exactSource)
                    : Task.FromException(new InvalidOperationException("The exact file preview is stale; no refresh was authorized.")),
                (question, target, current, token) => host.AnswerFileAsync(exactSource, question, target, current, token));
        }
        else if (folderRevision is not null)
        {
            var exactSource = folderRevision.Reference;
            view.ShowFolderRevision(folderRevision, (query, mode, token) => host.SearchFolderAsync(exactSource, query, mode, token),
                () => !disposed && ReferenceEquals(window, view) && ReferenceEquals(host.FolderRevision, folderRevision),
                () => !disposed && ReferenceEquals(window, view) && host.FolderRevision?.Reference == exactSource
                    ? host.RefreshFolderPreviewAsync(exactSource)
                    : Task.FromException(new InvalidOperationException("The exact folder preview is stale; no refresh was authorized.")),
                (question, current, token) => host.PrepareFolderAnswerAsync(exactSource, question, current, token),
                (reviewed, current, token) => host.AnswerFolderAsync(reviewed, current, token));
        }
        else if (folderReview is not null)
        {
            var exactId = folderReview.ReviewId;
            view.ShowFolderReview(folderReview, () => !disposed && host.FolderReview?.ReviewId == exactId
                ? host.ConfirmFilePreviewAsync(exactId)
                : Task.FromException(new InvalidOperationException("The exact folder review is stale; no read was authorized.")));
        }
        else
        {
            var exactId = review!.ReviewId;
            view.ShowReview(review, () => !disposed && host.FileReview?.ReviewId == exactId
                ? host.ConfirmFilePreviewAsync(exactId)
                : Task.FromException(new InvalidOperationException("The exact file review is stale; no read was authorized.")));
        }
        if (getWorkbench is not null) { view.Show(); }
        else { view.Owner.Show(getOwner()); }
        view.Activate();
        if (disposed || (host.FileRevision?.RevisionId ?? host.FileReview?.ReviewId
            ?? host.FolderRevision?.Reference.RevisionId ?? host.FolderReview?.ReviewId ?? Guid.Empty) != id) { CloseView(); }
    }

    private void OnClosed(object? sender, EventArgs args)
    {
        CloseView();
        host.ClearFilePreview();
    }

    private void OnInspectionRequested(object? sender, EventArgs args)
    {
        Refresh();
        window?.FocusSearch();
    }

    private void OnAnswerRequested(object? sender, EventArgs args)
    {
        Refresh();
        window?.FocusAnswer();
    }

    private void OnAnswerVoiceRequested(object? sender, MainViewModel.LocalFileAnswerVoiceEventArgs request)
    {
        if (disposed || !Dispatcher.UIThread.CheckAccess()) { return; }
        Refresh();
        var view = window;
        if (view is null || showing != request.Source.RevisionId) { return; }
        view.PrepareVoiceAnswer(request);
    }

    private void OnFolderAnswerVoiceRequested(object? sender, MainViewModel.LocalFolderAnswerVoiceEventArgs request)
    {
        if (disposed || !Dispatcher.UIThread.CheckAccess()) { return; }
        Refresh();
        var view = window;
        if (view is null || showing != request.Source.RevisionId) { return; }
        view.PrepareVoiceFolderAnswer(request);
    }

    private void OnSearchRequested(object? sender, MainViewModel.LocalFileSearchEventArgs request)
    {
        if (disposed || !Dispatcher.UIThread.CheckAccess() || !request.IsCurrent) { return; }
        Refresh();
        var view = window;
        if (view is null || showing != (request.File?.RevisionId ?? request.Folder!.RevisionId)) { return; }
        request.TryExecute((query, current) => view.SearchPreparedAsync(query,
            () => !disposed && ReferenceEquals(window, view) && current()));
    }

    private void OnSearchPreparationRequested(object? sender, PreparedLocalSearchEventArgs request)
    {
        if (disposed || !Dispatcher.UIThread.CheckAccess() || !request.IsCurrent) { return; }
        Refresh();
        var view = window;
        if (view is null || showing != (request.File?.RevisionId ?? request.Folder!.RevisionId)) { return; }
        request.TryPrepare(query => ReferenceEquals(window, view) && view.PrepareSearch(query));
    }

    private void CloseView()
    {
        var view = window;
        window = null;
        showing = Guid.Empty;
        if (view is null) { return; }
        view.Closed -= OnClosed;
        view.ClearAndClose();
    }

    public void Dispose()
    {
        disposed = true;
        host.FilePreviewChanged -= OnChanged;
        host.FileInspectionRequested -= OnInspectionRequested;
        host.FileSearchRequested -= OnSearchRequested;
        host.FileAnswerRequested -= OnAnswerRequested;
        host.FileAnswerVoiceRequested -= OnAnswerVoiceRequested;
        host.FolderAnswerVoiceRequested -= OnFolderAnswerVoiceRequested;
        host.LocalSearchPreparationRequested -= OnSearchPreparationRequested;
        timer.Stop();
        timer.Tick -= OnChanged;
        CloseView();
        host.ClearFilePreview();
    }
}
