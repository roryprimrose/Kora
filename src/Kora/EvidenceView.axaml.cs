using System.ComponentModel;

using Avalonia;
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
    internal event EventHandler? DestinationChanged;
    internal bool IsNativePresented => lifetime.IsPresented;
    internal bool IsBoundTo(EvidenceViewModel model) => ReferenceEquals(Volatile.Read(ref boundModel), model);
    internal Func<bool> CapturePresentation() => lifetime.Capture();
    internal void RefreshPresentation() => lifetime.Refresh();
    private bool IsActive => lifetime.IsActive;

    public EvidenceView() => throw new InvalidOperationException("Evidence requires an explicit host-owned view.");

    internal async Task<bool> PrepareTraceAsync(string traceId, Func<bool> admitted)
    {
        refreshTimer.Stop();
        refreshRequested = false;
        suppressRefresh = true;
        try { return await PrepareTraceCoreAsync(traceId, admitted); }
        finally { suppressRefresh = false; }
    }

    private async Task<bool> PrepareTraceCoreAsync(string traceId, Func<bool> admitted)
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

    internal EvidenceView(EvidenceViewModel model, Window owner, Func<bool> admitted, MainViewModel? typographyHost = null,
        Func<string, Task>? writeRecordDetails = null)
    {
        this.owner = owner;
        typographyHost?.EnsureReaderTypographyAvailable();
        InitializeComponent();
        SearchRow.SizeChanged += (_, args) =>
        {
            var width = args.NewSize.Width;
            var wrapFilters = width < 920;
            var wrapActions = width < 440;
            Grid.SetColumnSpan(SearchFilters, wrapFilters ? 3 : 1);
            Grid.SetRow(SearchInput, wrapFilters ? 1 : 0);
            Grid.SetColumn(SearchInput, wrapFilters ? 0 : 1);
            Grid.SetColumnSpan(SearchInput, wrapActions ? 3 : wrapFilters ? 2 : 1);
            Grid.SetRow(SearchActions, wrapActions ? 2 : wrapFilters ? 1 : 0);
            Grid.SetColumn(SearchActions, wrapActions ? 0 : 2);
            Grid.SetColumnSpan(SearchActions, wrapActions ? 3 : 1);
            SearchActions.Margin = wrapActions ? new(0, 0, 0, 6) : new(10, 0, 0, 6);
        };
        DataContextChanged += OnDataContextChanged;
        DataContext = model;
        SizeChanged += (_, _) => UpdatePaneLayout();
        LayoutUpdated += UpdateVisibleRecords;
        lifetime = new(this, owner, admitted);
        lifetime.PresentationChanged += OnPresentationChanged;
        BindScopePicker(model);
        ExceptionReportWindow? reportWindow = null;
        BindRecordActions(model, writeRecordDetails, ReviewReport);
        BindAutomaticRefresh(model);
        owner.Closed += OnOwnerClosed;
        Closed += (_, _) => reportWindow?.Close();
        Records.ItemTemplate = new FuncDataTemplate<EvidenceRecord>((record, _) =>
            record is null ? null : CreateRecordRow(record));
        Records.ContainerPrepared += (_, args) =>
        {
            if (args.Container is ListBoxItem container) { NameRecordContainer(container, model); }
            RefreshFailureReports(model);
        };
        Records.ContainerClearing += (_, args) => args.Container.ClearValue(Avalonia.Automation.AutomationProperties.NameProperty);
        var recordFontSize = Records.FontSize;
        void ScaleRecords(int percent) => Records.FontSize = recordFontSize * percent / ReaderTextScaleSettings.DefaultPercent;
        var retired = false;
        var updatingTypography = false;
        model.PropertyChanged += OnPageChanged;
        if (typographyHost is not null) { typographyHost.PropertyChanged += OnPreferenceChanged; }
        Closed += (_, _) =>
        {
            retired = true;
            failureReportPage = null;
            supportingReports.Clear();
            expandedReports.Clear();
            LayoutUpdated -= UpdateVisibleRecords;
            model.PropertyChanged -= OnPageChanged;
            if (typographyHost is not null) { typographyHost.PropertyChanged -= OnPreferenceChanged; }
            ScaleRecords(ReaderTextScaleSettings.DefaultPercent);
        };
        UpdateTypography();
        lifetime.ActivationChanged += (_, _) => { model.EnsurePresentationAdmission(); UpdateTypography(); };
        Back.Click += (_, _) => ReturnToResults();
        CancelSearch.Click += (_, _) => ReturnToResults(cancel: true);
        SearchClear.Attach(SearchText, "Clear search text", () => model.SafeText = string.Empty, ResetFilters);
        SearchClear.Attach(ScopeSearch, "Clear session search");
        RestoreFilters.Click += (_, _) =>
        {
            model.ResetSearch(model.IsAudit ? EvidenceSource.AuthorityAudit : EvidenceSource.Log);
            SearchText.Focus();
        };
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
        Closed += (_, _) =>
        {
            RetiredReads = model.ReadCompletion;
            model.Close();
        };
        foreach (var input in this.GetLogicalDescendants().OfType<TextBox>().Append(ScopeSearch).Distinct())
        {
            input.CopyingToClipboard += (_, args) => args.Handled = true;
            input.CuttingToClipboard += (_, args) => args.Handled = true;
        }
        AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key == Key.Left && args.KeyModifiers == KeyModifiers.Alt && model.IsLinked)
            {
                args.Handled = true;
                ReturnToResults();
                return;
            }
            if (IsClipboardShortcut(args))
            {
                args.Handled = true;
                return;
            }
            if (args.Key == Key.Escape && ScopePopup.IsOpen) { CloseScopePicker(restoreFocus: true); args.Handled = true; }
            else if (args.Key == Key.Escape && owner is EvidenceWindow) { Close(); args.Handled = true; }
        }, RoutingStrategies.Tunnel);

        Control CreateRecordRow(EvidenceRecord record)
        {
            var original = model.Records;
            var revision = model.FilterRevision;
            var row = new StackPanel { Spacing = 2 };
            var summary = model.RecordStatement(record);
            var heading = new Grid { ColumnDefinitions = new("Auto,*") };
            var statement = new TextBlock { Name = "RecordStatement", Text = summary,
                FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(statement, 1);
            heading.Children.Add(statement);
            var icon = new Avalonia.Controls.Shapes.Path { Name = "RecordContextIcon", Width = 16, Height = 16,
                Margin = new(0, 2, 8, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
                Stretch = Stretch.Uniform, StrokeThickness = 1.5,
                Data = Geometry.Parse(record.Host is null
                    ? "M 1,2 L 15,2 L 15,11 L 1,11 Z M 8,11 L 8,14 M 5,14 L 11,14"
                    : "M 2,2 L 14,2 L 14,11 L 7,11 L 3,14 L 3,11 L 2,11 Z") };
            icon.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, icon.GetResourceObservable("KoraMutedForegroundBrush"));
            Avalonia.Automation.AutomationProperties.SetName(icon, ActivityDisplay.Context(record));
            heading.Children.Add(icon);
            var time = new TextBlock { Name = "RecordTime", Text = ActivityDisplay.Time(record),
                [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11), TextWrapping = TextWrapping.Wrap };
            time.IsVisible = !string.IsNullOrEmpty(time.Text);
            time.Bind(TextBlock.ForegroundProperty, time.GetResourceObservable("KoraMutedForegroundBrush"));
            row.Children.Add(heading);
            var metadata = new WrapPanel();
            if (ActivityDisplay.Category(record) is { } category)
            {
                metadata.Children.Add(new TextBlock { Name = "RecordCategory", Text = category, [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11),
                    Margin = new(0, 0, 12, 0), TextWrapping = TextWrapping.Wrap });
            }
            var (level, result) = ActivityDisplay.RowLabels(record);
            if (level is not null)
            {
                metadata.Children.Add(new TextBlock { Name = "RecordLevel", Text = level, [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11),
                    Margin = new(0, 0, 12, 0), TextWrapping = TextWrapping.Wrap });
            }
            metadata.Children.Add(new TextBlock { Name = "RecordResult", Text = result, [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11),
                Margin = new(0, 0, 12, 0), TextWrapping = TextWrapping.Wrap });
            time.Margin = new(0, 0, 12, 0);
            metadata.Children.Add(time);
            row.Children.Add(metadata);
            if (record.Audit is not null)
            {
                foreach (var section in AuditRecordDetails.Create(record).Sections.Where(section =>
                    !string.Equals(section.Heading, "Reason", StringComparison.Ordinal)
                    && !string.Equals(section.Heading, "Source", StringComparison.Ordinal)))
                { row.Children.Add(new TextBlock { Text = section.Text, TextWrapping = TextWrapping.Wrap }); }
            }
            if (model.ShowRowSource(record))
            {
                var source = new TextBlock { Name = "RecordSource", Text = ActivityDisplay.SourceName(record.Reference.Source),
                    TextWrapping = TextWrapping.Wrap, [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11) };
                source.Bind(TextBlock.ForegroundProperty, source.GetResourceObservable("KoraMutedForegroundBrush"));
                metadata.Children.Add(source);
            }
            if (model.IsStartingRecord(record))
            { row.Children.Add(new TextBlock { Text = "Starting record", FontWeight = FontWeight.SemiBold }); }
            model.PropertyChanged += UpdateStatement;
            row.DetachedFromVisualTree += (_, _) => model.PropertyChanged -= UpdateStatement;
            void UpdateStatement(object? sender, PropertyChangedEventArgs args)
            {
                if (!string.Equals(args.PropertyName, nameof(EvidenceViewModel.ScopeChoices), StringComparison.Ordinal)) { return; }
                summary = model.RecordStatement(record);
                statement.Text = summary;
                if (row.FindAncestorOfType<ListBoxItem>() is { } container) { NameRecordContainer(container, model); }
            }
            var content = new Grid { ColumnDefinitions = new("*,68") };
            content.Children.Add(row);
            var actions = new StackPanel { Name = "RecordActions", Orientation = Avalonia.Layout.Orientation.Horizontal,
                Spacing = 4, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            actions.Classes.Add("record-actions");
            Grid.SetColumn(actions, 1);
            content.Children.Add(actions);
            if (ActivityDisplay.SupportingFailureReports(record, original).Count == 2)
            {
                var disclosure = new HyperlinkButton { Name = "SupportingFailureReports", Content = "Show supporting reports (2)",
                    MinHeight = 28, Padding = new(0), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
                disclosure.Click += (_, _) =>
                {
                    if (disposed || !IsBoundTo(model) || !IsNativePresented || !model.IsCurrentRow(record, original, revision)) { return; }
                    if (!expandedReports.Add(record.Reference)) { expandedReports.Remove(record.Reference); }
                    disclosure.Content = expandedReports.Contains(record.Reference) ? "Hide supporting reports (2)" : "Show supporting reports (2)";
                    RefreshFailureReports(model);
                };
                row.Children.Add(new TextBlock { Text = "Three reports describe this interrupted activity search.", TextWrapping = TextWrapping.Wrap });
                row.Children.Add(disclosure);
            }
            if (model.OffersDiagnostics(record))
            {
                var logs = IconButton("RecordLogs", "View application logs", WorkbenchIcons.Logs);
                logs.Click += async (_, args) =>
                {
                    args.Handled = true;
                    await (RecordActionOperation = NavigateAsync(logs, model.ReadActivityAsync));
                };
                actions.Children.Add(logs);
            }
            var more = IconButton("RecordMenu", "More record actions", Geometry.Parse(
                "M 3,7 A 1,1 0 1 1 3,9 A 1,1 0 1 1 3,7 M 8,7 A 1,1 0 1 1 8,9 A 1,1 0 1 1 8,7 M 13,7 A 1,1 0 1 1 13,9 A 1,1 0 1 1 13,7"));
            more.Tag = record;
            actions.Children.Add(more);
            var missing = record.RelatedSegments.Count(segment => segment.Record is null);
            if (missing != 0)
            { row.Children.Add(new TextBlock { Text = $"Unavailable linked records: {missing}", TextWrapping = TextWrapping.Wrap }); }
            var resultBorder = new Border { Name = "RecordResultBorder", Child = content, BorderThickness = new(3, 0, 0, 0),
                Padding = new(8, 0, 0, 0), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
            resultBorder.Bind(Border.BorderBrushProperty, resultBorder.GetResourceObservable(ActivityDisplay.RowBandBrush(record)));
            return resultBorder;

            static Button IconButton(string name, string label, Geometry geometry)
            {
                var button = new Button { Name = name };
                button.Classes.Add("record-icon");
                Avalonia.Automation.AutomationProperties.SetName(button, label);
                ToolTip.SetTip(button, label);
                var path = new Avalonia.Controls.Shapes.Path { Data = geometry, Width = 16, Height = 16,
                    Stretch = string.Equals(name, "RecordMenu", StringComparison.Ordinal) ? Stretch.None : Stretch.Uniform,
                    StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round };
                path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, button.GetObservable(ForegroundProperty));
                button.Content = path;
                return button;
            }

            async Task NavigateAsync(Button button, Func<Task> read)
            {
                bool Current() => !disposed && IsBoundTo(model) && IsNativePresented && button.IsAttachedToVisualTree()
                    && ReferenceEquals(button.DataContext, record) && model.IsCurrentRow(record, original, revision);
                if (!Current()) { return; }
                Records.SelectedItem = record;
                if (!Current() || !ReferenceEquals(Records.SelectedItem, record)) { return; }
                await read();
                if (disposed || revision != model.FilterRevision || !model.IsLinked || !model.CanQuery
                    || ReferenceEquals(original, model.Records)) { return; }
                UpdateLayout();
                Back.Focus();
                Back.BringIntoView();
            }
        }

        void ReturnToResults(bool cancel = false)
        {
            restoring = true;
            try
            {
                var original = cancel ? model.CancelSearch() : model.BackToResults();
                if (original is null)
                {
                    if (model.HasPage) { Records.Focus(); }
                    else if (model.CanQuery) { SearchText.Focus(); }
                    return;
                }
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
            if (args.PropertyName is nameof(EvidenceViewModel.Records) or nameof(EvidenceViewModel.SelectedRecord))
            { RefreshFailureReports(model, args.PropertyName is nameof(EvidenceViewModel.SelectedRecord)); }
            if (string.Equals(args.PropertyName, nameof(EvidenceViewModel.HasPage), StringComparison.Ordinal)) { UpdateTypography(); }
            if (args.PropertyName is nameof(EvidenceViewModel.HasSelection) or nameof(EvidenceViewModel.HasPage))
            { UpdatePaneLayout(); }
        }

        void UpdatePaneLayout()
        {
            HeaderViewport.MaxHeight = Math.Max(96, Bounds.Height * 0.45);
        }

        void UpdateVisibleRecords(object? sender, EventArgs args)
        {
            var count = model.Records.Count;
            VisibleRecords.IsVisible = count != 0;
            if (count == 0) { VisibleRecords.Text = string.Empty; return; }
            var visible = Records.GetVisualDescendants().OfType<ListBoxItem>().Count(item => item.IsEffectivelyVisible
                && item.TranslatePoint(default, Records) is { } point
                && point.Y < Records.Bounds.Height && point.Y + item.Bounds.Height > 0);
            var text = $"Showing {visible} of {count} loaded records."
                + (visible < count - GroupedReportCount ? " Scroll to see the rest." : string.Empty)
                + (GroupedReportCount == 0 ? string.Empty
                    : $" {GroupedReportCount} supporting reports are grouped; use Show supporting reports to read them.");
            if (!string.Equals(VisibleRecords.Text, text, StringComparison.Ordinal)) { VisibleRecords.Text = text; }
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
                    if (!model.EnsurePresentationAdmission() || !model.HasPage)
                    {
                        ScaleRecords(ReaderTextScaleSettings.DefaultPercent);
                    }
                    return;
                }
                try { typographyHost?.EnsureReaderTypographyAvailable(); }
                catch (InvalidOperationException)
                {
                    retired = true;
                    model.Close();
                    ScaleRecords(ReaderTextScaleSettings.DefaultPercent);
                    Close();
                    typographyHost!.ReportEvidencePresentationUnavailable();
                    return;
                }
                var admitted = model.EnsurePresentationAdmission();
                var percent = admitted && model.HasPage && typographyHost is not null
                    ? typographyHost.ReaderTextScalePercent : ReaderTextScaleSettings.DefaultPercent;
                ScaleRecords(percent);
                if (!model.EnsurePresentationAdmission() || !model.HasPage)
                {
                    ScaleRecords(ReaderTextScaleSettings.DefaultPercent);
                }
            }
            finally { updatingTypography = false; }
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

    private static void NameRecordContainer(ListBoxItem container, EvidenceViewModel model)
    {
        if (container.DataContext is EvidenceRecord record)
        {
            Avalonia.Automation.AutomationProperties.SetName(container,
                ActivityDisplay.RowName(record, model.RecordStatement(record), model.IsStartingRecord(record)));
        }
        else { container.ClearValue(Avalonia.Automation.AutomationProperties.NameProperty); }
    }
    internal Task RetiredReads { get; private set; } = Task.CompletedTask;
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
