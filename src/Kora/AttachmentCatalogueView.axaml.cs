using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Context;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class AttachmentCatalogueView : UserControl, IDisposable
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime presentation;
    private bool disposed;
    private MainViewModel? findVoiceHost;
    private string? findVoiceSource;
    private Action<SnapshotFindDirection, Func<bool>>? voiceFind;
    internal bool IsNativePresented => presentation.IsPresented;
    internal event EventHandler? Closed;
    internal event EventHandler? PresentationLost;
    internal void RefreshPresentation() => presentation.Refresh();
    internal void Activate() => Owner.Activate();
    internal void Close() => Dispose();
    internal Task Operation { get; private set; } = Task.CompletedTask;
    internal AttachmentCatalogueView(Window owner, AttachmentCatalogueViewModel model, Func<bool> admitted)
    {
        Owner = owner;
        InitializeComponent();
        DataContext = model;
        presentation = new(this, owner, () => !disposed && admitted());
        presentation.PresentationChanged += (_, _) =>
        {
            if (presentation.IsPresented)
            {
                model.SynchronizeAuthority();
                return;
            }
            model.Revoke();
            PresentationLost?.Invoke(this, EventArgs.Empty);
        };
        owner.Closed += OnOwnerClosed;
        SizeChanged += (_, _) => LayoutPanes(model);
        MetadataFindFirst.Click += (_, _) => FindMetadata(SnapshotFindDirection.First);
        MetadataFindNext.Click += (_, _) => FindMetadata(SnapshotFindDirection.Next);
        MetadataFindPrevious.Click += (_, _) => FindMetadata(SnapshotFindDirection.Previous);
        MetadataFindClear.Click += (_, _) => model.ClearMetadataFind();
        SearchClear.Attach(MetadataFindQuery, "Clear Find in details", model.ClearMetadataFind);
        SearchClear.Attach(AttachmentQueryText, "Clear session ID");
        model.PropertyChanged += OnFindChanged;
        voiceFind = FindMetadata;
        MetadataFindPanel.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                model.ClearMetadataFind();
                args.Handled = true;
            }
            else if (args.Key == Key.F3 || args.Key == Key.Enter && MetadataFindQuery.IsFocused)
            {
                FindMetadata(args.Key == Key.Enter ? SnapshotFindDirection.First
                    : args.KeyModifiers.HasFlag(KeyModifiers.Shift) ? SnapshotFindDirection.Previous : SnapshotFindDirection.Next);
                args.Handled = true;
            }
            else if (args.KeyModifiers.HasFlag(KeyModifiers.Control) && args.Key is Key.C or Key.X or Key.V or Key.Insert
                || args.KeyModifiers.HasFlag(KeyModifiers.Shift) && args.Key is Key.Insert or Key.Delete
                || args.Key == Key.Apps || args.KeyModifiers.HasFlag(KeyModifiers.Shift) && args.Key == Key.F10)
            { args.Handled = true; }
        }, RoutingStrategies.Tunnel);
        MetadataFindPanel.AddHandler(ContextRequestedEvent, (_, args) => args.Handled = true, RoutingStrategies.Tunnel);
        MetadataFindPanel.AddHandler(TextBox.CopyingToClipboardEvent, BlockTransfer, RoutingStrategies.Direct | RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
        MetadataFindPanel.AddHandler(TextBox.CuttingToClipboardEvent, BlockTransfer, RoutingStrategies.Direct | RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
        MetadataFindPanel.AddHandler(TextBox.PastingFromClipboardEvent, BlockTransfer, RoutingStrategies.Direct | RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
        RefreshPage.Click += async (_, _) => await (Operation = model.Refresh());
        NextPage.Click += async (_, _) => await (Operation = model.Refresh(next: true));
        CancelRead.Click += (_, _) => model.Cancel();
        ClearQuery.Click += (_, _) => model.ClearQuery();
        ClearAttachmentPageOrder.Click += (_, _) => model.ClearPageOrder();
        SlotRecords.SelectionChanged += (_, _) => model.Select(SlotRecords.SelectedItem as SessionAttachmentSummary);
        OpenExact.Click += async (_, _) => await (Operation = model.Navigate());
        CloseView.Click += (_, _) => Close();
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter && (AttachmentQueryText.IsFocused
                || AttachmentMinimumBytes.IsFocused || AttachmentMaximumBytes.IsFocused) && model.CanSearch)
            {
                Operation = model.Refresh();
                args.Handled = true;
            }
            if (args.Key == Key.Escape && !args.Handled) { Close(); args.Handled = true; }
        };

        void FindMetadata(SnapshotFindDirection direction, Func<bool>? admitted = null)
        {
            if (admitted?.Invoke() == false) { return; }
            model.FindMetadata(direction);
            if (admitted?.Invoke() == false || !model.HasMetadataFindMatch) { return; }
            UpdateLayout();
            model.SynchronizeAuthority();
            if (admitted?.Invoke() == false || !model.HasMetadataFindMatch) { return; }
            MetadataFindSpan.BringIntoView();
            model.SynchronizeAuthority();
            if (admitted?.Invoke() == false || !model.HasMetadataFindMatch) { return; }
            if (!MetadataFindSpan.Focus())
            { model.MetadataFindFocusUnavailable(); }
            model.SynchronizeAuthority();
        }
    }

    internal void BindLiteralFindVoice(MainViewModel host)
    {
        findVoiceHost?.UnbindLiteralFindVoice(this);
        findVoiceSource = null;
        findVoiceHost = host;
        RefreshFindVoice();
    }

    private void OnFindChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (string.Equals(args.PropertyName, nameof(AttachmentCatalogueViewModel.CanFindMetadata), StringComparison.Ordinal))
        { RefreshFindVoice(); }
        else if (string.Equals(args.PropertyName, nameof(AttachmentCatalogueViewModel.HasRecords), StringComparison.Ordinal)
            && sender is AttachmentCatalogueViewModel model)
        { LayoutPanes(model); }
    }

    private void LayoutPanes(AttachmentCatalogueViewModel model)
    {
        var narrow = Bounds.Width < 900;
        CataloguePanes.ColumnDefinitions = new(narrow ? "*" : "430,*");
        CataloguePanes.RowDefinitions = new(narrow ? "*,*" : "*");
        // Collapse rather than hide, so the details pane stays laid out and focusable once rows arrive.
        CataloguePanes.Height = !model.HasRecords ? 0 : narrow ? 500 : 300;
        Grid.SetColumn(MetadataDetailsPane, narrow ? 0 : 1);
        Grid.SetRow(MetadataDetailsPane, narrow ? 1 : 0);
    }

    private void RefreshFindVoice()
    {
        if (findVoiceHost is not { } host || DataContext is not AttachmentCatalogueViewModel model) { return; }
        var source = model.CanFindMetadata ? model.SelectedDetails : null;
        if (ReferenceEquals(source, findVoiceSource)) { return; }
        host.UnbindLiteralFindVoice(this);
        findVoiceSource = source;
        if (source is null) { return; }
        host.BindLiteralFindVoice(this, new LiteralFindVoiceTarget(
            () => !disposed && IsNativePresented && MetadataDetailsPane.IsKeyboardFocusWithin
                && Owner.IsActive && ReferenceEquals(model.SelectedDetails, source) && model.CanFindMetadata,
            (command, admitted) =>
            {
                if (!admitted() || !MetadataFindQuery.Focus() || !admitted()) { return Task.FromResult(false); }
                if (command.Action == LiteralFindVoiceCommand.Operation.Clear) { model.ClearMetadataFind(); }
                else
                {
                    if (command.Action == LiteralFindVoiceCommand.Operation.First) { model.MetadataFindQuery = command.Literal!; }
                    if (!admitted()) { return Task.FromResult(false); }
                    voiceFind!(command.Action switch
                    {
                        LiteralFindVoiceCommand.Operation.First => SnapshotFindDirection.First,
                        LiteralFindVoiceCommand.Operation.Next => SnapshotFindDirection.Next,
                        _ => SnapshotFindDirection.Previous,
                    }, admitted);
                }
                return Task.FromResult(admitted());
            }));
    }

    private static void BlockTransfer(object? sender, RoutedEventArgs args) => args.Handled = true;

    internal void PrepareExactSession(Guid sessionId, Func<bool> admitted)
    {
        if (!IsNativePresented || !admitted() || DataContext is not AttachmentCatalogueViewModel model)
        { throw new InvalidOperationException("The original native catalogue is unavailable."); }
        model.PrepareExactSession(sessionId);
        ShowAttachmentFilters.IsChecked = true;
        UpdateLayout();
        AttachmentQueryText.BringIntoView();
        if (!IsNativePresented || !admitted() || !AttachmentQueryText.Focus() || !AttachmentQueryText.IsFocused
            || !ReferenceEquals(DataContext, model) || model.Mode != AttachmentCatalogueMode.ExactId
            || !string.Equals(model.QueryText, sessionId.ToString("D"), StringComparison.Ordinal)
            || !string.Equals(AttachmentQueryText.Text, model.QueryText, StringComparison.Ordinal) || !admitted())
        {
            model.PreparationUnavailable();
            throw new InvalidOperationException("Native exact-session query focus was not acknowledged.");
        }
    }

    private void OnOwnerClosed(object? sender, EventArgs args) => Dispose();
    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        findVoiceHost?.UnbindLiteralFindVoice(this);
        findVoiceHost = null;
        findVoiceSource = null;
        voiceFind = null;
        Owner.Closed -= OnOwnerClosed;
        presentation.Dispose();
        if (DataContext is AttachmentCatalogueViewModel model)
        {
            model.PropertyChanged -= OnFindChanged;
            model.Dispose();
        }
        Closed?.Invoke(this, EventArgs.Empty);
        if (Owner is ResponseWindow primary) { primary.RemoveHostedView(this); }
        else if (Owner is AttachmentCatalogueWindow) { Owner.Close(); }
    }
}
