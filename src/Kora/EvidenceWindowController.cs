using Avalonia.Threading;
using Avalonia.Controls;

using Kora.Application.Diagnostics;
using Kora.Application.Diagnostics.EvidenceAnswers;
using Kora.Application.Presentation;
using static Kora.Application.Presentation.IPickerOpenerTarget;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Storage;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed class EvidenceWindowController(
    MainViewModel main, DurableEvidenceQuery query, IEvidenceQueryAccess access,
    ILogger<EvidenceViewModel> logger, ISessionWorkspaceAccess workspaceAccess,
    EvidenceAnswerWorkflow? answers = null, TimeProvider? time = null,
    GitHubIssueReportWorkflow? problemReports = null, Kora.Core.Hosting.IApplicationInfo? applicationInfo = null,
    EvidencePageExportWindowController? exports = null, Kora.Core.Presentation.IMotionPreferenceSource? motionSource = null,
    Kora.Application.Hosting.SessionWorkspaceService? sessions = null) : IDisposable
{
    private EvidenceWindow? window;
    private EvidenceView? view;
    private Window? viewOwner;
    private Func<Window>? getWorkbench;
    private Action<EvidenceView>? presentWorkbench;
    private bool disposed;
    private long windowRevision;
    internal SettingsFeedbackActions? OpenFailureFeedback { get; private set; }
    private readonly List<Task> exportOperations = [];
    private readonly List<Task> retiredViewOperations = [];
    internal Task OpeningOperation => view?.RefreshOperation ?? Task.CompletedTask;

    internal void BindExports(EvidenceViewModel model)
    {
        if (exports is not null)
        {
            model.BindExport(exports, exportOperations.Add, operation => exportOperations.Remove(operation));
        }
    }

    internal async Task PrepareShutdownAsync()
    {
        CloseView();
        await Task.WhenAll(exportOperations);
        await Task.WhenAll(retiredViewOperations);
        exportOperations.RemoveAll(operation => operation.IsCompleted);
        retiredViewOperations.RemoveAll(operation => operation.IsCompleted);
    }

    internal Func<bool> CaptureShutdownEligibility()
    {
        var revision = windowRevision;
        return () => view is null && revision == windowRevision && exportOperations.All(operation => operation.IsCompleted);
    }

    internal void BindWorkbench(Func<Window> owner, Action<EvidenceView> present)
    {
        getWorkbench = owner;
        presentWorkbench = present;
    }

    internal void Bind()
    {
        main.PrivacyClosureRequested += OnPrivacyClosure;
        main.EvidenceTracePreparationRequested += PrepareTraceAsync;
        main.EvidenceVoiceRequested += PrepareEvidenceVoiceAsync;
        main.DiagnosticsRequested += OpenDiagnosticsAsync;
    }

    internal void Open() => OpenManual(EvidenceSource.AuthorityAudit);
    internal void OpenLogs() => OpenManual(EvidenceSource.Log);

    private void OpenManual(EvidenceSource source)
    {
        if (Open(static () => true, source) is { } failure) { ReportOpenFailure(failure); }
        else if (view is { DataContext: EvidenceViewModel model } target)
        {
            model.ResetSearch(source);
            _ = target.RefreshNowAsync();
        }
    }

    private async Task<bool> OpenDiagnosticsAsync(DiagnosticNavigationRequest request)
    {
        if (!request.IsCurrent) { return false; }
        if (getWorkbench is null || presentWorkbench is null)
        {
            ReportOpenFailure("Activity history is not available in this app view. No related records were read.",
                request.Issue, offerRecovery: false);
            return false;
        }
        var failure = Open(() => request.IsCurrent, request.Issue?.PreferChoice == false
            ? EvidenceSource.Log : EvidenceSource.AuthorityAudit);
        if (failure is not null)
        {
            ReportOpenFailure(failure, request.Issue, request.OfferRecovery);
            return false;
        }
        if (!request.IsCurrent || view is not { DataContext: EvidenceViewModel model } target)
        { return false; }
        if (request.Issue is not { } issue)
        {
            await target.RefreshNowAsync();
            return request.IsCurrent;
        }
        var revision = windowRevision;
        var control = workspaceAccess.ControlRevision;
        var native = target.CapturePresentation();
        bool Current() => !disposed && issue.IsCurrent && native() && revision == windowRevision
            && control == workspaceAccess.ControlRevision && access.CanInspect && main.CanRevealPrivatePresentation
            && ReferenceEquals(view, target) && target.IsBoundTo(model);
        await model.ReadIssueAsync(issue, Current, request.Token);
        if (request.Token.IsCancellationRequested || !Current())
        {
            model.RetirePresentation();
            return false;
        }
        return true;
    }

    internal PickerOpenerTarget? CaptureExportPicker()
    {
        var original = view;
        var owner = viewOwner;
        var model = original?.DataContext as EvidenceViewModel;
        var pageCurrent = model?.CaptureExportEligibility();
        var revision = windowRevision;
        var native = original?.CapturePresentation();
        bool Current() => !disposed && exports is not null && owner is not null && model is not null
            && native?.Invoke() == true && ReferenceEquals(original, view) && revision == windowRevision
            && ReferenceEquals(original?.DataContext, model) && pageCurrent?.Invoke() == true
            && access.CanInspect && main.CanRevealPrivatePresentation;
        return Current() ? new("Open the save dialog for the currently displayed permitted evidence page. "
            + "Choose a new file using native controls, then review the separate export disclosure. No evidence or destination will be spoken.",
            Current, async (admitted, presented, selectionAdmitted, token) =>
            {
                if (!Current() || !admitted()) { throw new InvalidOperationException("The original evidence page is stale."); }
                owner!.Activate();
                var selecting = exports!.SelectAsync(owner, token);
                presented();
                var path = await selecting;
                token.ThrowIfCancellationRequested();
                if (path is null) { return; }
                if (!await selectionAdmitted()) { throw new InvalidOperationException("The evidence picker opener did not complete."); }
                if (!Current() || !admitted()) { throw new InvalidOperationException("The original evidence page changed during selection."); }
                await model!.ExportPageAsync(owner, path, admitted);
            }) : null;
    }

    private string? Open(Func<bool> admitted, EvidenceSource initialSource = EvidenceSource.AuthorityAudit)
    {
        OpenFailureFeedback = null;
        if (disposed) { return "This Activity history view has closed. Choose Activity history in the current workbench."; }
        if (!access.CanInspect)
        { return access is DesktopEvidenceAccess desktop ? desktop.OpenFailure() : main.ActivityHistoryAccessFailure(); }
        if (!admitted()) { return "The request changed. Open Activity history again from the workbench."; }
        if (view is null)
        {
            EvidenceViewModel? model = null;
            model = new EvidenceViewModel(query, () => !disposed && access.CanInspect && main.CanRevealPrivatePresentation
                && view?.IsNativePresented == true && model is not null && view.IsBoundTo(model), logger, time, initialSource,
                () => workspaceAccess.ControlRevision);
            BindExports(model);
            if (sessions is not null) { model.BindScopes(sessions); }
            if (problemReports is not null && applicationInfo is not null)
            {
                model.BindProblemReporting(problemReports, signature => new(signature, applicationInfo.Version,
                    Environment.OSVersion.Version.ToString(), System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString()));
            }
            if (answers is not null)
            {
                model.BindEvidenceAnswers(answers, main.CaptureEvidenceAnswerAdmission,
                    () => workspaceAccess.ControlRevision, time ?? TimeProvider.System);
            }
            try
            {
                if (getWorkbench is not null && presentWorkbench is not null)
                {
                    viewOwner = getWorkbench();
                    view = new EvidenceView(model, viewOwner,
                        () => !disposed && access.CanInspect && main.CanRevealPrivatePresentation, main);
                    view.CloseRequested += OnViewCloseRequested;
                }
                else
                {
                    window = new EvidenceWindow(model, main);
                    view = window.View;
                    viewOwner = window;
                }
                if (motionSource is not null) { view.BindSearchMotion(model, main, motionSource); }
                view.DestinationChanged += OnDestinationChanged;
            }
            catch (InvalidOperationException exception)
            {
                model.Close();
                main.LogSettingsFeedbackFailure(exception);
                if (main.IsReaderTypographyUpdatePending)
                { return "Wait for Reading text size to finish saving, then open Activity history from the workbench."; }
                var revision = windowRevision;
                SettingsFeedbackActions? feedback = null;
                feedback = new([new(ResponseActionKind.OpenSettings, "Check Reading text size",
                    "settings.appearance.theme-and-reading.reader-text-scale")],
                    () => !disposed && admitted() && access.CanInspect && main.CanRevealPrivatePresentation
                        && revision == windowRevision && ReferenceEquals(OpenFailureFeedback, feedback));
                OpenFailureFeedback = feedback;
                return "Activity history couldn't open. Check Reading text size in Settings > Appearance before opening Activity history again.";
            }
            if (!admitted()) { CloseView(); return "The request changed. Open Activity history again from the workbench."; }
            viewOwner.Closed += OnOwnerClosed;
            windowRevision++;
            if (presentWorkbench is not null) { presentWorkbench(view); }
            else { window!.Show(); }
        }
        else if (presentWorkbench is not null) { presentWorkbench(view); }
        if (view is not { } target || viewOwner is null || disposed || !admitted())
        {
            return "The request changed. Open Activity history again from the workbench.";
        }
        viewOwner.Activate();
        viewOwner.UpdateLayout();
        target.RefreshPresentation();
        if (!target.IsNativePresented)
        { return "Activity history couldn't be shown. Check that the workbench is visible and not minimized."; }
        if (target.DataContext is EvidenceViewModel presented) { presented.RefreshPresentationAdmission(); }
        return null;
    }

    internal async Task<bool> ShowActivityAsync(WorkspaceSurfaceTarget operation, RequestOrigin origin, Func<bool> admitted,
        MainViewModel.EvidenceConversationCapture? conversation)
    {
        var failure = Open(admitted, operation is WorkspaceSurfaceTarget.RecentDiagnostics or WorkspaceSurfaceTarget.LogsHistory
            or WorkspaceSurfaceTarget.SessionLogs
            ? EvidenceSource.Log : EvidenceSource.AuthorityAudit);
        if (failure is not null)
        { ReportOpenFailure(failure); return false; }
        if (operation == WorkspaceSurfaceTarget.ActivityHistory && main.IsProtectedCall) { return admitted(); }
        var target = view ?? throw new InvalidOperationException("The native audit view is unavailable.");
        var model = target.DataContext as EvidenceViewModel
            ?? throw new InvalidOperationException("The native audit query owner is unavailable.");
        var revision = windowRevision;
        var native = target.CapturePresentation();
        bool Current() => !disposed && admitted() && native() && revision == windowRevision
            && ReferenceEquals(view, target) && ReferenceEquals(target.DataContext, model);
        var withdrawn = false;
        var observing = true;
        void OnInputChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (Dispatcher.UIThread.CheckAccess()) { RetireIfChanged(); }
            else { Dispatcher.UIThread.Post(RetireIfChanged); }
        }
        void RetireIfChanged()
        {
            if (!Volatile.Read(ref observing)) { return; }
            if (withdrawn || Current()) { return; }
            withdrawn = true;
            model.RetirePresentation();
        }
        main.PropertyChanged += OnInputChanged;
        try { return await model.ReadHistoryAsync(operation, origin, Current, conversation?.Target.Authority.SessionId, conversation?.IsCurrent); }
        finally { Volatile.Write(ref observing, false); main.PropertyChanged -= OnInputChanged; }
    }

    internal async Task<bool> PrepareEvidenceVoiceAsync(MainViewModel.EvidenceVoiceCapture request)
    {
        var failure = Open(() => request.IsAdmitted, EvidenceSource.Log);
        if (failure is not null) { ReportOpenFailure(failure); return false; }
        var target = view!;
        var model = (EvidenceViewModel)target.DataContext!;
        var revision = windowRevision;
        var native = target.CapturePresentation();
        bool Presented() => !disposed && request.IsAdmitted && native() && revision == windowRevision
            && ReferenceEquals(view, target) && ReferenceEquals(target.DataContext, model);
        if (request.Command.Operation == Kora.Core.Commands.EvidenceVoiceCommand.OperationKind.Question)
        { return model.ReviewEvidenceAnswerVoice(request, Presented); }
        var read = await model.ReadLogAsync(request.Command.Operation == Kora.Core.Commands.EvidenceVoiceCommand.OperationKind.Next,
            request.Conversation.Target.Authority.SessionId, Presented, request.Conversation.IsCurrent);
        var filters = model.FilterRevision;
        var page = model.ResultText;
        return read && request.TryBindPage(model.Records.Count, model.CanNext,
            () => Presented() && filters == model.FilterRevision && ReferenceEquals(page, model.ResultText));
    }

    private void ReportOpenFailure(string detail, DiagnosticIssueContext? issue = null, bool offerRecovery = true)
    {
        var feedback = OpenFailureFeedback;
        if (feedback is null && offerRecovery && !disposed && access.CanInspect && main.CanRevealPrivatePresentation
            && (issue?.IsCurrent ?? true))
        {
            feedback = new([ResponseAction.Diagnostics(issue)],
                () => !disposed && access.CanInspect && main.CanRevealPrivatePresentation && (issue?.IsCurrent ?? true));
        }
        main.ReportHostInteractionFailure("Activity history", detail, feedback?.Actions,
            feedback is null ? null : () => feedback.IsCurrent);
    }

    internal async Task<bool> PrepareTraceAsync(EvidenceTracePreparation request)
    {
        var revision = windowRevision;
        var existing = view;
        var model = existing?.DataContext as EvidenceViewModel;
        var filters = model?.FilterRevision;
        var control = workspaceAccess.ControlRevision;
        bool Admitted() => !disposed && request.IsCurrent && main.CanRevealPrivatePresentation
            && access.CanInspect && workspaceAccess.CanInspect && control == workspaceAccess.ControlRevision;
        bool OriginalView() => revision == windowRevision && ReferenceEquals(existing, view)
            && (model is null || !model.IsClosed && model.FilterRevision == filters
                && ReferenceEquals(existing!.DataContext, model));
        if (!Admitted() || !OriginalView()) { return false; }
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Presentation);
        var opened = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            using var activity = continuation();
            if (!Admitted() || !OriginalView())
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                return null;
            }
            var failure = Open(Admitted, EvidenceSource.All);
            var target = view;
            if (failure is not null || target is null || !Admitted()
                || model is not null && (model.IsClosed || model.FilterRevision != filters
                    || !ReferenceEquals(target.DataContext, model)))
            {
                activity.Complete(HostOperationOutcome.Failed);
                return null;
            }
            activity.Complete(HostOperationOutcome.Completed);
            return target;
        });
        if (opened is null) { return false; }
        var openedRevision = windowRevision;
        var openedModel = opened.DataContext as EvidenceViewModel;
        var expectedFilters = filters ?? 0;
        bool Current() => Admitted() && windowRevision == openedRevision && ReferenceEquals(view, opened)
            && openedModel is not null && !openedModel.IsClosed && ReferenceEquals(opened.DataContext, openedModel);
        async Task<bool> PrepareOpenedTrace()
        {
            using var activity = continuation();
            if (!Current() || openedModel!.FilterRevision != expectedFilters)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                return false;
            }
            var prepared = await opened.PrepareTraceAsync(request.TraceId, Current);
            activity.Complete(prepared ? HostOperationOutcome.Completed : HostOperationOutcome.Cancelled);
            return prepared;
        }
        var preparation = await Dispatcher.UIThread.InvokeAsync<Task<bool>>(PrepareOpenedTrace, DispatcherPriority.Loaded);
        return await preparation;
    }

    private void OnViewCloseRequested(object? sender, EventArgs args) => CloseView();
    private void OnDestinationChanged(object? sender, EventArgs args)
    {
        if (view is { IsNativePresented: true } current && ReferenceEquals(sender, current))
        { presentWorkbench?.Invoke(current); }
    }
    private void OnOwnerClosed(object? sender, EventArgs args) => CloseView();
    private void OnPrivacyClosure(object? sender, EventArgs args) => CloseView();

    private void CloseView()
    {
        var oldView = view;
        var oldOwner = viewOwner;
        var oldWindow = window;
        view = null;
        viewOwner = null;
        window = null;
        windowRevision++;
        if (oldOwner is not null) { oldOwner.Closed -= OnOwnerClosed; }
        if (oldView is not null)
        {
            if (!oldView.RefreshOperation.IsCompleted) { retiredViewOperations.Add(oldView.RefreshOperation); }
            oldView.CloseRequested -= OnViewCloseRequested;
            oldView.DestinationChanged -= OnDestinationChanged;
            oldView.Dispose();
            if (oldOwner is ResponseWindow workbench) { workbench.RemoveHostedView(oldView); }
        }
        if (oldWindow is { IsVisible: true }) { oldWindow.Close(); }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.PrivacyClosureRequested -= OnPrivacyClosure;
        main.EvidenceTracePreparationRequested -= PrepareTraceAsync;
        main.EvidenceVoiceRequested -= PrepareEvidenceVoiceAsync;
        main.DiagnosticsRequested -= OpenDiagnosticsAsync;
        CloseView();
    }
}
