using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

using Kora.Application.ViewModels;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Context;

namespace Kora;

internal sealed partial class EvidenceView : UserControl, IDisposable
{
    private readonly Window owner;
    private readonly NativeViewLifetime lifetime;
    private EvidenceViewModel? boundModel;
    private bool disposed;
    internal event EventHandler? Closed;
    internal event EventHandler? CloseRequested;
    internal bool IsNativePresented => lifetime.IsPresented;
    internal bool IsBoundTo(EvidenceViewModel model) => ReferenceEquals(Volatile.Read(ref boundModel), model);
    internal Func<bool> CapturePresentation() => lifetime.Capture();
    internal void RefreshPresentation() => lifetime.Refresh();
    private bool IsActive => lifetime.IsActive;

    public EvidenceView() => throw new InvalidOperationException("Evidence requires an explicit host-owned view.");

    internal async Task<bool> PrepareTraceAsync(string traceId, Func<bool> admitted)
    {
        if (!admitted() || !IsNativePresented || DataContext is not EvidenceViewModel model || model.IsClosed)
        {
            return false;
        }
        var revision = model.FilterRevision;
        bool Current() => admitted() && ReferenceEquals(DataContext, model) && !model.IsClosed
            && model.FilterRevision == revision;
        var activation = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnActivated(object? sender, EventArgs args) => activation.TrySetResult(true);
        void OnClosed(object? sender, EventArgs args) => activation.TrySetResult(false);
        owner.Activated += OnActivated;
        Closed += OnClosed;
        try
        {
            owner.Activate();
            if (!IsActive && !await activation.Task.WaitAsync(TimeSpan.FromSeconds(5))) { return false; }
            UpdateLayout();
            if (!Current() || !IsActive || !TraceId.Focus() || !Current()) { return false; }
            model.PrepareTraceFilter(traceId);
            return admitted() && ReferenceEquals(DataContext, model) && !model.IsClosed
                && model.FilterRevision == revision + 1 && IsActive && TraceId.IsFocused
                && string.Equals(model.TraceFilter, traceId, StringComparison.Ordinal)
                && string.Equals(TraceId.Text, traceId, StringComparison.Ordinal);
        }
        catch (TimeoutException) { return false; }
        finally
        {
            owner.Activated -= OnActivated;
            Closed -= OnClosed;
        }
    }

    internal EvidenceView(EvidenceViewModel model, Window owner, Func<bool> admitted, MainViewModel? typographyHost = null)
    {
        this.owner = owner;
        typographyHost?.EnsureReaderTypographyAvailable();
        typographyHostForEvidenceAnswers = typographyHost;
        InitializeComponent();
        SizeChanged += (_, _) => EvidenceLayoutRoot.Height = Math.Max(EvidenceLayoutRoot.MinHeight, Bounds.Height - 48);
        DataContextChanged += OnDataContextChanged;
        DataContext = model;
        lifetime = new(this, owner, admitted);
        lifetime.PresentationChanged += OnPresentationChanged;
        owner.Closed += OnOwnerClosed;
        BindEvidenceAnswers(model);
        BindExport(model);
        var scaleBody = NativeReaderTypography.Capture(EvidenceBody);
        var scaleMatch = NativeReaderTypography.Capture(LiteralMatch);
        var retired = false;
        var updatingTypography = false;
        model.PropertyChanged += OnPageChanged;
        if (typographyHost is not null) { typographyHost.PropertyChanged += OnPreferenceChanged; }
        Closed += (_, _) =>
        {
            retired = true;
            model.PropertyChanged -= OnPageChanged;
            if (typographyHost is not null) { typographyHost.PropertyChanged -= OnPreferenceChanged; }
            scaleBody(ReaderTextScaleSettings.DefaultPercent);
            scaleMatch(ReaderTextScaleSettings.DefaultPercent);
        };
        UpdateTypography();
        if (typographyHost is not null)
        {
            model.BindLiteralFindVoice(typographyHost,
                () => !disposed && lifetime.IsActive && IsEffectivelyVisible && IsKeyboardFocusWithin
                    && ReferenceEquals(DataContext, model), () => LiteralQuery.Focus(), Find);
            Closed += (_, _) => typographyHost.UnbindLiteralFindVoice(model);
        }
        FindFirst.Click += (_, _) => Find(SnapshotFindDirection.First);
        FindNext.Click += (_, _) => Find(SnapshotFindDirection.Next);
        FindPrevious.Click += (_, _) => Find(SnapshotFindDirection.Previous);
        ClearLiteral.Click += (_, _) => { if (model.EnsureFindAdmission()) { model.ClearFind(); } };
        lifetime.ActivationChanged += (_, _) => { model.EnsureFindAdmission(); UpdateTypography(); };
        Search.Click += async (_, _) => await model.SearchAsync();
        IssueScope.Click += async (_, _) => await RunIssueOperationAsync(model.SwitchIssueAsync);
        Next.Click += async (_, _) => await RunIssueOperationAsync(model.NextAsync);
        ClearAdvanced.Click += (_, _) => model.ClearAdvancedFilters();
        Trace.Click += async (_, _) => await model.ReadTraceAsync();
        ExceptionReportWindow? reportWindow = null;
        ReportException.Click += (_, _) =>
        {
            try
            {
                reportWindow?.Close();
                reportWindow = new ExceptionReportWindow(model.PrepareExceptionReport(), typographyHost);
                reportWindow.Show(owner);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                typographyHost?.ReportHostInteractionFailure("The problem report couldn't be prepared, and nothing was sent. Choose an error from the list and try again.");
            }
        };
        Closed += (_, _) => reportWindow?.Close();
        ReadRequest.Click += async (_, _) => await model.ReadRequestAsync();
        ReadActivity.Click += async (_, _) => await model.ReadActivityAsync();
        OpenSegment.Click += async (_, _) =>
        {
            if (Segments.SelectedItem is EvidenceSegment segment) { await model.NavigateAsync(segment); }
        };
        Records.SelectionChanged += (_, _) => model.Select(Records.SelectedItem as EvidenceRecord);
        CloseView.Click += (_, _) => Close();
        Closed += (_, _) => model.Close();
        foreach (var input in this.GetLogicalDescendants().OfType<TextBox>())
        {
            input.CopyingToClipboard += (_, args) => args.Handled = true;
            input.CuttingToClipboard += (_, args) => args.Handled = true;
        }
        LiteralQuery.PastingFromClipboard += (_, args) => args.Handled = true;
        AddHandler(ContextRequestedEvent, (_, args) =>
        {
            if (ReferenceEquals(args.Source, LiteralQuery) || ReferenceEquals(args.Source, LiteralMatch))
            {
                args.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.KeyModifiers.HasFlag(KeyModifiers.Control) && args.Key is Key.C or Key.X or Key.Insert
                || args.KeyModifiers.HasFlag(KeyModifiers.Shift) && args.Key == Key.Delete
                || ReferenceEquals(args.Source, LiteralQuery) && (
                    args.KeyModifiers.HasFlag(KeyModifiers.Control) && args.Key == Key.V
                    || args.KeyModifiers.HasFlag(KeyModifiers.Shift) && args.Key == Key.Insert))
            {
                args.Handled = true;
                return;
            }
            if (args.KeyModifiers.HasFlag(KeyModifiers.Control) && args.Key == Key.F)
            {
                args.Handled = true;
                if (model.EnsureFindAdmission() && model.CanFind) { LiteralQuery.Focus(); }
                return;
            }
            if (args.Key == Key.F3 || args.Key == Key.Enter && ReferenceEquals(args.Source, LiteralQuery))
            {
                args.Handled = true;
                Find(args.Key == Key.F3
                    ? args.KeyModifiers.HasFlag(KeyModifiers.Shift) ? SnapshotFindDirection.Previous : SnapshotFindDirection.Next
                    : SnapshotFindDirection.First);
                return;
            }
            if (args.Key == Key.Escape) { Close(); args.Handled = true; }
        }, RoutingStrategies.Tunnel);

        void OnPageChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (string.Equals(args.PropertyName, nameof(EvidenceViewModel.CanFind), StringComparison.Ordinal)) { UpdateTypography(); }
        }

        async Task RunIssueOperationAsync(Func<Task> operation)
        {
            try
            {
                await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi,
                    () => typographyHost is null ? operation() : typographyHost.RunNativeSettingsFeedbackOperationAsync(operation));
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { model.IssueNavigationFailed(exception); }
        }

        void OnPreferenceChanged(object? sender, PropertyChangedEventArgs args)
        {
            lifetime.Refresh();
            model.RefreshIssueAdmission();
            if (string.Equals(args.PropertyName, nameof(MainViewModel.ReaderTextScalePercent), StringComparison.Ordinal)) { UpdateTypography(); }
        }

        void UpdateTypography()
        {
            if (retired || updatingTypography) { return; }
            updatingTypography = true;
            try
            {
                if (typographyHost?.IsReaderTypographyUpdatePending == true)
                {
                    // Existing content keeps its last confirmed typography during an owned write.
                    // New windows still require confirmed evidence at constructor admission.
                    if (!model.EnsureFindAdmission() || !model.CanFind)
                    {
                        scaleBody(ReaderTextScaleSettings.DefaultPercent);
                        scaleMatch(ReaderTextScaleSettings.DefaultPercent);
                    }
                    return;
                }
                try { typographyHost?.EnsureReaderTypographyAvailable(); }
                catch (InvalidOperationException)
                {
                    retired = true;
                    model.Close();
                    scaleBody(ReaderTextScaleSettings.DefaultPercent);
                    scaleMatch(ReaderTextScaleSettings.DefaultPercent);
                    Close();
                    typographyHost!.ReportEvidencePresentationUnavailable();
                    return;
                }
                var admitted = model.EnsureFindAdmission();
                var percent = admitted && model.CanFind && typographyHost is not null
                    ? typographyHost.ReaderTextScalePercent : ReaderTextScaleSettings.DefaultPercent;
                scaleBody(percent);
                scaleMatch(model.HasFindSelection ? percent : ReaderTextScaleSettings.DefaultPercent);
                if (!model.EnsureFindAdmission() || !model.CanFind)
                {
                    scaleBody(ReaderTextScaleSettings.DefaultPercent);
                    scaleMatch(ReaderTextScaleSettings.DefaultPercent);
                }
                else if (!model.HasFindSelection) { scaleMatch(ReaderTextScaleSettings.DefaultPercent); }
            }
            finally { updatingTypography = false; }
        }

        void Find(SnapshotFindDirection direction)
        {
            model.FindLiteral(direction);
            var revision = model.FindRevision;
            if (!model.IsFindCurrent(revision) || !model.HasFindSelection) { return; }
            UpdateLayout();
            if (!model.IsFindCurrent(revision) || !model.HasFindSelection) { return; }
            LiteralMatch.BringIntoView();
            if (!model.IsFindCurrent(revision) || !model.HasFindSelection) { return; }
            if (!LiteralMatch.Focus()) { model.FindFocusFailed(); }
            model.IsFindCurrent(revision);
        }
    }

    private void OnPresentationChanged(object? sender, EventArgs args)
    {
        if (!disposed && DataContext is EvidenceViewModel model)
        {
            if (!lifetime.IsPresented) { model.RetirePresentation(); }
            else { model.RefreshPresentationAdmission(); }
        }
    }
    private void OnDataContextChanged(object? sender, EventArgs args) =>
        Volatile.Write(ref boundModel, DataContext as EvidenceViewModel);
    private void OnOwnerClosed(object? sender, EventArgs args) => Dispose();
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        Volatile.Write(ref boundModel, null);
        DataContextChanged -= OnDataContextChanged;
        owner.Closed -= OnOwnerClosed;
        lifetime.PresentationChanged -= OnPresentationChanged;
        lifetime.Dispose();
        Closed?.Invoke(this, EventArgs.Empty);
        DataContext = null;
    }
}
