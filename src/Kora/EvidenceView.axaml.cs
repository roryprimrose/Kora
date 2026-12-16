using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Application.ViewModels;
using Kora.Controls;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Context;
using Kora.Core.Presentation;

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
            if (!Current() || !model.ShowSearch) { return false; }
            UpdateLayout();
            if (!Current() || !IsActive || !SearchText.Focus() || !Current()) { return false; }
            model.PrepareTraceFilter(traceId);
            UpdateLayout();
            return admitted() && ReferenceEquals(DataContext, model) && !model.IsClosed
                && model.FilterRevision == revision + 1 && IsActive && SearchText.IsFocused && Scope.IsEffectivelyVisible
                && string.Equals(model.TraceFilter, traceId, StringComparison.Ordinal)
                && string.Equals(Scope.Text, model.SearchScope, StringComparison.Ordinal);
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
        HistoryTabs.SizeChanged += (_, args) =>
        {
            // Keep the native keyboard navigation panel and leave room for its tab margins.
            AuditHeader.MaxWidth = LogHeader.MaxWidth = Math.Max(0, args.NewSize.Width / 2 - 16);
        };
        SearchRow.SizeChanged += (_, args) =>
        {
            var width = args.NewSize.Width;
            var wrapFilters = width < 660;
            var wrapActions = width < 440;
            Grid.SetColumnSpan(SearchFilters, wrapFilters ? 3 : 1);
            Grid.SetRow(SearchInput, wrapFilters ? 1 : 0);
            Grid.SetColumn(SearchInput, wrapFilters ? 0 : 1);
            Grid.SetColumnSpan(SearchInput, wrapActions ? 3 : wrapFilters ? 2 : 1);
            Grid.SetRow(SearchActions, wrapActions ? 2 : wrapFilters ? 1 : 0);
            Grid.SetColumn(SearchActions, wrapActions ? 0 : 2);
            Grid.SetColumnSpan(SearchActions, wrapActions ? 3 : 1);
        };
        DataContextChanged += OnDataContextChanged;
        DataContext = model;
        lifetime = new(this, owner, admitted);
        lifetime.PresentationChanged += OnPresentationChanged;
        BindAutomaticRefresh(model);
        owner.Closed += OnOwnerClosed;
        ExceptionReportWindow? reportWindow = null;
        Closed += (_, _) => reportWindow?.Close();
        Records.ItemTemplate = new FuncDataTemplate<EvidenceRecord>((record, _) =>
            record is null ? null : CreateRecordRow(record));
        BindEvidenceAnswers(model);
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
                    && ReferenceEquals(DataContext, model) && model.RawDataOpen, FocusFind, Find);
            Closed += (_, _) => typographyHost.UnbindLiteralFindVoice(model);
        }
        FindFirst.Click += (_, _) => Find(SnapshotFindDirection.First);
        FindNext.Click += (_, _) => Find(SnapshotFindDirection.Next);
        FindPrevious.Click += (_, _) => Find(SnapshotFindDirection.Previous);
        ClearLiteral.Click += (_, _) => { if (model.EnsureFindAdmission()) { model.ClearFind(); } };
        lifetime.ActivationChanged += (_, _) => { model.EnsureFindAdmission(); UpdateTypography(); };
        HistoryTabs.SelectedItem = model.IsAudit ? AuditTab : LogsTab;
        HistoryTabs.SelectionChanged += (_, args) =>
        {
            if (!ReferenceEquals(args.Source, HistoryTabs) || disposed || !IsBoundTo(model)) { return; }
            var audit = ReferenceEquals(HistoryTabs.SelectedItem, AuditTab);
            if (audit != model.IsAudit) { model.SwitchHistory(audit ? EvidenceSource.AuthorityAudit : EvidenceSource.Log); }
        };
        Back.Click += (_, _) => ReturnToResults();
        ResetFilters.Click += (_, args) =>
        {
            args.Handled = true;
            model.SafeText = string.Empty;
            SearchText.Focus();
        };
        RestoreFilters.Click += (_, _) => model.ResetSearch(model.IsAudit ? EvidenceSource.AuthorityAudit : EvidenceSource.Log);
        MoreScopes.Click += async (_, _) => await model.LoadScopesAsync();
        Search.Click += async (_, _) => await model.SearchAsync();
        SearchText.KeyDown += async (_, args) =>
        {
            if (!ReferenceEquals(args.Source, SearchText) || args.Key != Key.Enter || !model.CanQuery) { return; }
            args.Handled = true;
            await model.SearchAsync();
        };
        IssueScope.Click += async (_, _) => await RunIssueOperationAsync(model.SwitchIssueAsync);
        Next.Click += async (_, _) => await RunIssueOperationAsync(model.NextAsync);

        Task ReviewReport()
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
            return Task.CompletedTask;
        }
        var restoring = false;
        Records.SelectionChanged += (_, _) =>
        {
            if (!restoring) { model.Select(Records.SelectedItem as EvidenceRecord); }
        };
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
            if (args.Key == Key.Left && args.KeyModifiers == KeyModifiers.Alt && model.IsLinked)
            {
                args.Handled = true;
                ReturnToResults();
                return;
            }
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
                if (model.EnsureFindAdmission() && model.HasRawData && model.CanFind) { FocusFind(); }
                return;
            }
            if (model.RawDataOpen && (args.Key == Key.F3 || args.Key == Key.Enter && ReferenceEquals(args.Source, LiteralQuery)))
            {
                args.Handled = true;
                Find(args.Key == Key.F3
                    ? args.KeyModifiers.HasFlag(KeyModifiers.Shift) ? SnapshotFindDirection.Previous : SnapshotFindDirection.Next
                    : SnapshotFindDirection.First);
                return;
            }
            if (args.Key == Key.Escape && owner is EvidenceWindow) { Close(); args.Handled = true; }
        }, RoutingStrategies.Tunnel);

        Control CreateRecordRow(EvidenceRecord record)
        {
            var original = model.Records;
            var revision = model.FilterRevision;
            var row = new StackPanel { Spacing = 2 };
            var summary = ActivityDisplay.Summary(record);
            row.Children.Add(new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap });
            var links = new WrapPanel();
            if (model.OffersRequest(record)) { Link("Request outcomes", model.ReadRequestAsync); }
            if (model.OffersDiagnostics(record)) { Link("Supporting diagnostics", model.ReadActivityAsync); }
            if (model.OffersTrace(record)) { Link("Follow this trace", model.ReadTraceAsync); }
            if (model.OffersExceptionReport(record)) { Link("Review problem report", ReviewReport); }
            var number = 0;
            var missing = 0;
            foreach (var segment in record.RelatedSegments)
            {
                number++;
                if (segment.Record is null)
                {
                    missing++;
                    continue;
                }
                var label = record.RelatedSegments.Count == 1 ? "Linked record" : $"Linked record {number}";
                if (segment.Status == EvidenceSegmentStatus.ExpiredButPresent) { label += " (past deletion date)"; }
                Link(label, () => model.NavigateAsync(segment));
            }
            if (links.Children.Count > 0) { row.Children.Add(links); }
            if (missing != 0)
            { row.Children.Add(new TextBlock { Text = $"Unavailable linked records: {missing}", TextWrapping = TextWrapping.Wrap }); }
            return row;

            void Link(string label, Func<Task> read)
            {
                var link = new HyperlinkButton { Content = label, Margin = new(0, 0, 12, 0), Padding = new(0) };
                Avalonia.Automation.AutomationProperties.SetName(link, label + ": " + summary);
                links.Children.Add(link);
                bool Current() => !disposed && IsBoundTo(model) && IsNativePresented && link.IsAttachedToVisualTree()
                    && ReferenceEquals(link.DataContext, record) && model.IsCurrentRow(record, original, revision);
                link.Click += async (_, args) =>
                {
                    args.Handled = true;
                    if (!Current()) { return; }
                    Records.SelectedItem = record;
                    if (!Current() || !ReferenceEquals(Records.SelectedItem, record)) { return; }
                    await read();
                    if (disposed || !model.IsLinked || !model.CanQuery || ReferenceEquals(original, model.Records)) { return; }
                    UpdateLayout();
                    Back.Focus();
                    Back.BringIntoView();
                };
            }
        }

        void ReturnToResults()
        {
            restoring = true;
            try
            {
                if (model.BackToResults() is not { } original) { return; }
                Records.SelectedItem = original;
                Records.ScrollIntoView(original);
                UpdateLayout();
                if (Records.ContainerFromItem(original) is { } row)
                {
                    row.Focus();
                    row.BringIntoView();
                }
                else { Records.Focus(); }
            }
            finally { restoring = false; }
        }

        void OnPageChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(EvidenceViewModel.Source))
            { HistoryTabs.SelectedItem = model.IsAudit ? AuditTab : LogsTab; }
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

        bool FocusFind()
        {
            model.RawDataOpen = true;
            UpdateLayout();
            return model.EnsureFindAdmission() && model.CanFind && LiteralQuery.Focus();
        }

        void Find(SnapshotFindDirection direction)
        {
            if (!model.RawDataOpen) { return; }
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

    internal void BindSearchMotion(EvidenceViewModel model, MainViewModel main, IMotionPreferenceSource source)
    {
        var motion = new PresenceMotionBinding(enabled =>
        {
            SearchProgress.IsIndeterminate = enabled;
            SearchProgress.IsVisible = enabled;
        }, source, action => Dispatcher.UIThread.Post(action), model.ReportMotionFailure);
        motion.SetReducedMotion(main.IsReducedMotionEnabled);
        model.PropertyChanged += OnSearchChanged;
        main.PropertyChanged += OnMotionChanged;
        Closed += (_, _) =>
        {
            model.PropertyChanged -= OnSearchChanged;
            main.PropertyChanged -= OnMotionChanged;
            motion.Dispose();
        };

        void OnSearchChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(EvidenceViewModel.IsSearching))
            { motion.SetEligible(IsNativePresented && IsBoundTo(model) && model.IsSearching); }
        }

        void OnMotionChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(MainViewModel.IsReducedMotionEnabled))
            { motion.SetReducedMotion(main.IsReducedMotionEnabled); }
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
