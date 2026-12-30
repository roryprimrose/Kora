using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using Kora.Core.Diagnostics;

namespace Kora;

internal sealed partial class EvidenceView
{
    internal Task RecordActionOperation { get; private set; } = Task.CompletedTask;

    private void BindRecordActions(EvidenceViewModel model, Func<string, Task>? transfer, Func<Task> reviewReport)
    {
        Func<bool>? copyCurrent = null;
        EvidenceRecord? copyRecord = null;
        ListBoxItem? copyRow = null;
        ContextMenu? openMenu = null;
        Func<bool>? menuCurrent = null;
        var copying = false;
        transfer ??= text => NativeDetailClipboard.WriteDataAsync(
            (TopLevel.GetTopLevel(this)?.Clipboard ?? throw new InvalidOperationException("The native clipboard is unavailable.")).SetDataAsync,
            text, null);
        Records.AddHandler(PointerPressedEvent, (_, args) =>
        {
            if (FindRow(args.Source) is not { } row) { return; }
            if (args.GetCurrentPoint(row).Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed) { args.Handled = true; }
        }, RoutingStrategies.Tunnel);
        Records.AddHandler(PointerReleasedEvent, (_, args) =>
        {
            if (args.InitialPressMouseButton != MouseButton.Right || FindRow(args.Source) is not { } row) { return; }
            args.Handled = true;
            OpenMenu(row, PlacementMode.Pointer);
        }, RoutingStrategies.Tunnel);
        Records.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key != Key.F10 || args.KeyModifiers != KeyModifiers.Shift || FindRow(args.Source) is not { } row) { return; }
            args.Handled = true;
            OpenMenu(row, PlacementMode.BottomEdgeAlignedLeft);
        }, RoutingStrategies.Tunnel);
        Records.AddHandler(KeyUpEvent, (_, args) =>
        {
            if (args.Key != Key.Apps || FindRow(args.Source) is not { } row) { return; }
            args.Handled = true;
            OpenMenu(row, PlacementMode.BottomEdgeAlignedLeft);
        }, RoutingStrategies.Tunnel);
        Records.AddHandler(Button.ClickEvent, (_, args) =>
        {
            if (args.Source is not Button { Name: "RecordMenu", Tag: EvidenceRecord record } button
                || FindRow(button) is not { } row || !ReferenceEquals(row.DataContext, record)) { return; }
            args.Handled = true;
            OpenMenu(row, PlacementMode.BottomEdgeAlignedRight, button);
        });
        ConfirmRecordCopy.Click += async (_, _) => await (RecordActionOperation = CopyAsync());
        CancelRecordCopy.Click += (_, _) => { ClearReview(); Report("Copy cancelled. The clipboard was not changed."); };
        model.PropertyChanged += OnModelChanged;
        lifetime.PresentationChanged += OnPresentationChanged;
        Closed += (_, _) =>
        {
            model.PropertyChanged -= OnModelChanged;
            lifetime.PresentationChanged -= OnPresentationChanged;
            openMenu?.Close();
            ClearReview();
        };

        static ListBoxItem? FindRow(object? source) =>
            (source as Visual)?.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();

        Func<bool> Capture(ListBoxItem row, EvidenceRecord record)
        {
            var presented = CapturePresentation();
            var current = model.CaptureRowAdmission(record);
            return () => !disposed && IsBoundTo(model) && presented() && current()
                && row.IsAttachedToVisualTree() && ReferenceEquals(row.DataContext, record);
        }

        void OpenMenu(ListBoxItem row, PlacementMode placement, Control? anchor = null)
        {
            openMenu?.Close();
            if (row.DataContext is not EvidenceRecord record) { return; }
            var current = Capture(row, record);
            if (!current()) { Report("This record is no longer available. Choose Refresh to load current records."); return; }
            var menu = new ContextMenu { Placement = placement, PlacementTarget = anchor ?? row };
            menuCurrent = current;
            openMenu = menu;
            Add("Copy details...", () =>
            {
                ClearReview();
                copyRecord = record;
                copyRow = row;
                var statement = model.RecordStatement(record);
                copyCurrent = () => current() && string.Equals(statement, model.RecordStatement(record), StringComparison.Ordinal);
                RecordCopyStatement.Text = statement;
                RecordCopyReview.IsVisible = true;
                ConfirmRecordCopy.Focus();
                return Task.CompletedTask;
            });
            if (model.OffersRequest(record)) { Add("Matching request records", model.ReadRequestAsync, select: true); }
            if (model.OffersDiagnostics(record)) { Add("View application logs", model.ReadActivityAsync, select: true); }
            if (model.OffersTrace(record)) { Add("View events for this operation", model.ReadTraceAsync, select: true); }
            if (model.OffersExceptionReport(record)) { Add("Review problem report", reviewReport, select: true); }
            row.ContextMenu = menu;
            menu.Closed += (_, _) =>
            {
                row.ContextMenu = null;
                if (ReferenceEquals(openMenu, menu)) { openMenu = null; menuCurrent = null; }
            };
            menu.Open(row);

            void Add(string label, Func<Task> action, bool select = false)
            {
                var item = new MenuItem { Header = label };
                menu.Items.Add(item);
                item.Click += async (_, args) =>
                {
                    args.Handled = true;
                    menu.Close();
                    await (RecordActionOperation = InvokeAsync());
                };
                async Task InvokeAsync()
                {
                    try
                    {
                        if (!current()) { Report("This record changed or is no longer available. Choose Refresh before using its actions."); return; }
                        if (select)
                        {
                            Records.SelectedItem = record;
                            if (!current() || !ReferenceEquals(Records.SelectedItem, record)) { return; }
                        }
                        var revision = model.FilterRevision;
                        await action();
                        if (select && !disposed && revision == model.FilterRevision && model.IsLinked && model.CanQuery)
                        {
                            UpdateLayout();
                            Back.Focus();
                            Back.BringIntoView();
                        }
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        model.ReportRecordActionFailure(exception);
                        Report("The record action failed. No complete result was confirmed. Choose Refresh before another attempt.");
                    }
                }
            }
        }

        async Task CopyAsync()
        {
            if (copying) { return; }
            var record = copyRecord;
            var current = copyCurrent;
            ClearReview();
            if (record is null || current?.Invoke() != true)
            { Report("Copy blocked because this record changed or is no longer available. Choose Refresh and review it again."); return; }
            copying = true;
            try
            {
                var text = ActivityDisplay.CopyDetails(record, model.RecordStatement(record));
                if (!current()) { Report("Copy blocked because access to this record changed. Choose Refresh and review it again."); return; }
                await transfer(text);
                Report(current() ? "Record details copied as a labelled text list outside Kora."
                    : "The clipboard write completed, but access to the record changed. Other apps may retain the copied details.");
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                model.ReportRecordActionFailure(exception);
                Report("The clipboard copy failed. No successful copy is confirmed. Check the clipboard before another copy.");
            }
            finally { copying = false; }
        }

        void ClearReview()
        {
            if (RecordCopyReview.IsKeyboardFocusWithin && copyCurrent?.Invoke() == true) { copyRow?.Focus(); }
            copyRecord = null;
            copyRow = null;
            copyCurrent = null;
            RecordCopyStatement.Text = null;
            RecordCopyReview.IsVisible = false;
        }

        void Report(string message)
        {
            if (disposed || !IsBoundTo(model)) { return; }
            RecordActionStatus.Text = message;
            RecordActionStatus.IsVisible = true;
        }

        void OnModelChanged(object? sender, PropertyChangedEventArgs args) => RetireStaleActions();
        void OnPresentationChanged(object? sender, EventArgs args) => RetireStaleActions();
        void RetireStaleActions()
        {
            if (menuCurrent?.Invoke() == false) { openMenu?.Close(); }
            if (copyCurrent?.Invoke() == false)
            {
                ClearReview();
                Report("Copy review closed because the record or access changed. Choose Refresh and review it again.");
            }
            if (!IsNativePresented) { RecordActionStatus.Text = null; RecordActionStatus.IsVisible = false; }
        }
    }
}
