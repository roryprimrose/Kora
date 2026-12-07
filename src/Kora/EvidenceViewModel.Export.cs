using Avalonia.Controls;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    private EvidencePageExportWindowController? export;
    private Action<Task>? trackExport;
    private Action<Task>? releaseExport;
    private CancellationTokenSource? exportCancellation;
    private Task exportOperation = Task.CompletedTask;

    internal bool CanExportPage => export is not null && CanQuery && page is not null
        && query.CanExport(page) && exportOperation.IsCompleted;
    internal Func<bool>? CaptureExportEligibility()
    {
        if (!CanExportPage) { return null; }
        var original = page;
        var revision = filterRevision;
        return () => !closed && !busy && canInspect() && filterRevision == revision
            && ReferenceEquals(page, original) && query.CanExport(original!);
    }
    internal void BindExport(EvidencePageExportWindowController controller, Action<Task> track, Action<Task> release)
    {
        export = controller;
        trackExport = track;
        releaseExport = release;
    }

    internal async Task ExportPageAsync(Window owner, string? selectedDestination = null, Func<bool>? openerAdmission = null)
    {
        if (!CanExportPage)
        {
            Failure(logger, nameof(InvalidOperationException));
            if (!closed) { status = "The original evidence page export is unavailable. Search a permitted page and start a fresh review."; }
            Notify();
            return;
        }
        var original = page!;
        var exportSource = query.CaptureExportSource(original);
        var revision = filterRevision;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        exportCancellation = cancellation;
        exportOperation = RunExport();
        trackExport!(exportOperation);
        Notify();
        await exportOperation;
        releaseExport!(exportOperation);
        Notify();

        bool Live() => !closed && !busy && canInspect() && openerAdmission?.Invoke() != false && filterRevision == revision
            && ReferenceEquals(page, original) && !cancellation.IsCancellationRequested;

        async Task RunExport()
        {
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Storage);
            activity.Complete(HostOperationOutcome.Failed);
            try
            {
                var result = await export!.ShowAsync(owner, exportSource, Live, cancellation.Token, selectedDestination);
                if (Live()) { status = result.Message; }
                activity.Complete(result.Outcome switch
                {
                    EvidencePageExportOutcome.Saved => HostOperationOutcome.Completed,
                    EvidencePageExportOutcome.Cancelled => HostOperationOutcome.Cancelled,
                    _ => HostOperationOutcome.Failed,
                });
            }
            catch (OperationCanceledException)
            {
                if (Live()) { status = "Evidence export cancelled. It will not repeat automatically; undo is not confirmed."; }
                activity.Complete(HostOperationOutcome.Cancelled);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Failure(logger, exception.GetType().Name);
                if (Live()) { status = "Evidence export unavailable or unconfirmed. It will not repeat automatically; undo is not confirmed; inspect any selected destination before a fresh review."; }
            }
            finally
            {
                if (ReferenceEquals(exportCancellation, cancellation)) { exportCancellation = null; }
                cancellation.Dispose();
                Notify();
            }
        }
    }

    private void RetireExport() => exportCancellation?.Cancel();
}
