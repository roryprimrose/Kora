using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using Kora.Core.Commands;

namespace Kora;

internal sealed partial class ChatMemoryView : UserControl
{
    private readonly SessionsViewModel model;
    private readonly Func<bool> presented;
    private Func<bool>? forget;
    private volatile bool retired;
    private bool savingCopy;
    private bool synchronizing;
    internal Task Operation { get; private set; } = Task.CompletedTask;

    public ChatMemoryView() => throw new InvalidOperationException("Memories need a selected conversation.");

    internal ChatMemoryView(SessionsViewModel model, Func<bool> presented, Action close)
    {
        this.model = model;
        this.presented = presented;
        InitializeComponent();
        DataContext = model;
        CloseMemories.Click += (_, _) => close();
        SessionMemories.Click += async (_, _) => await (Operation = ReadAsync(device: false));
        AccountMemories.Click += async (_, _) => await (Operation = ReadAsync(device: true));
        BindBatch();
        BindCopy(KeepSessionMemory, model.KeepSessionMemoryAsync);
        BindCopy(ProposeSessionMemoryCopy, model.ProposeSessionMemoryCopyAsync);
        BindCopy(AcceptSessionMemoryCopy, model.AcceptSessionMemoryCopyAsync);
        BindCopy(AdmitSessionMemoryCopy, model.AdmitSessionMemoryCopyAsync);
        CancelSessionMemoryCopy.Click += (_, _) =>
        {
            if (!Current()) { return; }
            var source = model.CaptureSessionMemoryCopyPresentation();
            model.CancelSessionMemoryCopy(reportCancellation: true);
            if (Operation.IsCompleted)
            {
                try { FocusReadback(SessionMemoryCopyStatus, () => Current() && source()); }
                catch (InvalidOperationException exception) { model.ReportSessionMemoryCopyPresentationFailure(exception); }
            }
        };
        NativeSessionGesture.Bind(DisableMemory, () =>
        {
            var expected = model.CaptureMemoryPresentation();
            bool Live() => expected() && Current();
            return () =>
            {
                if (!Live() || !model.CanDisableMemory) { return Task.CompletedTask; }
                CancelForget();
                CloseCopy();
                model.RetireChatMemoryAnswer();
                return Operation = PresentAsync(MemoryValue, Live, () => model.DisableChatMemoryAsync(Live));
            };
        });
        Forget.Click += (_, _) =>
        {
            if (!Current() || !model.CanEditMemory) { return; }
            CloseCopy();
            model.RetireChatMemoryAnswer();
            forget = model.CaptureMemoryPresentation();
            ForgetReview.IsVisible = true;
            ForgetWarning.BringIntoView();
            ForgetWarning.Focus();
        };
        Keep.Click += (_, _) => CancelForget();
        NativeSessionGesture.Bind(ConfirmForget, () =>
        {
            var expected = forget;
            return () =>
            {
                if (expected is null || expected != forget || !expected() || !Current()) { return Task.CompletedTask; }
                CancelForget();
                return Operation = model.ForgetChatMemoryAsync(() => Current() && expected());
            };
        });
        ReviewQuestion.Click += async (_, _) =>
        {
            if (!Current()) { return; }
            CancelForget();
            CloseCopy();
            await (Operation = model.ReviewMemoryContextAsync());
            if (Current() && model.CanConfirmMemoryContext) { ReviewText.BringIntoView(); ReviewText.Focus(); }
        };
        CancelQuestion.Click += (_, _) => model.RetireChatMemoryAnswer();
        NativeSessionGesture.Bind(ConfirmQuestion, () =>
        {
            var confirm = model.CaptureChatMemoryAnswer();
            return () => Current() ? Operation = confirm() : Task.CompletedTask;
        });
    }

    private bool Current() => !retired && presented();

    private void BindCopy(Button button, Func<Task> action)
    {
        NativeSessionGesture.Bind(button, () =>
        {
            var current = model.CaptureCopyStep();
            return () =>
            {
                if (!Current() || !current() || !button.IsEffectivelyVisible || !button.IsEffectivelyEnabled || !model.CanReadConversation)
                { return Task.CompletedTask; }
                CancelForget();
                model.RetireChatMemoryAnswer();
                SessionMemoryCopyPanel.IsVisible = true;
                return Operation = CopyAsync(action, button == AdmitSessionMemoryCopy);
            };
        });
    }

    private async Task CopyAsync(Func<Task> action, bool save)
    {
        savingCopy = save;
        var source = model.CaptureSessionMemoryCopyPresentation();
        try { await PresentAsync(SessionMemoryCopyPanel, source, action); }
        finally
        {
            savingCopy = false;
            // Leaving Chat retires focus immediately, not a save already admitted by the user.
            if (retired && save && source()) { model.CloseChatMemories(); }
        }
    }

    private void CloseCopy()
    {
        if (!SessionMemoryCopyPanel.IsVisible) { return; }
        SessionMemoryCopyPanel.IsVisible = false;
        model.CancelSessionMemoryCopy();
    }

    private async Task PresentAsync(Control surface, Func<bool> source, Func<Task> operation)
    {
        try
        {
            using var fence = new ReplyPresentationFence(surface);
            var visible = fence.Capture();
            var ancestors = surface.GetVisualAncestors().ToArray();
            void Changed(object? sender, AvaloniaPropertyChangedEventArgs args)
            {
                if (args.Property == Window.IsActiveProperty || args.Property == Visual.IsVisibleProperty) { fence.Retire(); }
            }
            foreach (var ancestor in ancestors) { ancestor.PropertyChanged += Changed; }
            try
            {
                await operation();
                bool Live() => Current() && visible() && source() && surface.IsEffectivelyVisible
                    && TopLevel.GetTopLevel(this) is Window { IsActive: true };
                if (!Live()) { return; }
                var destination = surface == SessionMemoryCopyPanel
                    ? string.IsNullOrEmpty(model.ChatMemoryCopyReview) ? SessionMemoryCopyStatus : SessionMemoryCopyReview
                    : surface == MemoryBatchDetail ? MemoryBatchDetail : MemoryValue;
                FocusReadback(destination, Live);
            }
            finally { foreach (var ancestor in ancestors) { ancestor.PropertyChanged -= Changed; } }
        }
        catch (InvalidOperationException exception)
        {
            if (surface == SessionMemoryCopyPanel) { model.ReportSessionMemoryCopyPresentationFailure(exception); }
            else { model.ReportMemoryPresentationFailure(exception); }
        }
    }

    private void FocusReadback(TextBox destination, Func<bool> current)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) { return; }
        bool Live() => current() && owner.IsActive && destination.IsEffectivelyVisible
            && ReferenceEquals(destination.DataContext, model) && ReferenceEquals(TopLevel.GetTopLevel(destination), owner)
            && ReferenceEquals(destination.FindAncestorOfType<ChatMemoryView>(), this);
        if (!Live()) { return; }
        // A newly revealed review can otherwise defer its scroll callback until after focus.
        destination.UpdateLayout();
        if (!Live() || !destination.IsArrangeValid) { return; }
        destination.BringIntoView();
        if (!Live()) { return; }
        if (!destination.Focus()) { throw new InvalidOperationException("The memory result could not receive focus."); }
        if (!Live()) { return; }
        destination.SelectionStart = destination.SelectionEnd = destination.CaretIndex = 0;
    }

    private void BindBatch()
    {
        SelectMemories.Click += (_, _) =>
        {
            if (!Current() || !model.CanReadMemories || model.DeviceProfileMemory) { return; }
            CancelForget();
            CloseCopy();
            model.SelectMemoryBatch([]);
            BatchPanel.IsVisible = true;
            SynchronizeBatch();
            MemoryBatchOperationChoice.Focus();
        };
        MemoryBatchRecords.SelectionChanged += (_, _) =>
        {
            if (!synchronizing && Current() && BatchPanel.IsEffectivelyVisible)
            { model.SelectMemoryBatch(MemoryBatchRecords.SelectedItems?.OfType<MemorySummary>().ToArray() ?? []); }
        };
        model.PropertyChanged += OnBatchChanged;
        NativeSessionGesture.Bind(ReviewMemoryBatch, () => CaptureBatch(false));
        NativeSessionGesture.Bind(ConfirmMemoryBatch, () => CaptureBatch(true));
        CancelMemoryBatch.Click += (_, _) => CancelBatch();
        BatchPanel.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) { return; }
            args.Handled = true;
            CancelBatch();
        };
    }

    private void CancelBatch()
    {
        if (!Current()) { return; }
        if (model.CanCancelMemoryBatch) { model.CancelMemoryBatch(); }
        if (!Operation.IsCompleted) { return; }
        BatchPanel.IsVisible = false;
        SelectMemories.Focus();
    }

    private void OnBatchChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (string.Equals(args.PropertyName, nameof(SessionsViewModel.MemoryBatchSelection), StringComparison.Ordinal)
            && BatchPanel.IsVisible) { SynchronizeBatch(); }
    }

    private void SynchronizeBatch()
    {
        synchronizing = true;
        try
        {
            var rows = model.ChatMemoryRows;
            if (MemoryBatchRecords.ItemsSource is not IReadOnlyList<MemorySummary> previous || !previous.SequenceEqual(rows))
            { MemoryBatchRecords.ItemsSource = rows; }
            if (model.MemoryBatchSelection.Count == 0) { MemoryBatchRecords.SelectedItems?.Clear(); }
        }
        finally { synchronizing = false; }
    }

    private Func<Task> CaptureBatch(bool confirm)
    {
        var execute = model.CaptureChatBatch(confirm, Current);
        return () => Current() && BatchPanel.IsEffectivelyVisible && !model.DeviceProfileMemory
            ? Operation = PresentAsync(MemoryBatchDetail, () => !string.IsNullOrEmpty(model.ChatBatchReadback), execute)
            : Task.CompletedTask;
    }

    internal async Task ReadAsync(bool device)
    {
        if (!Current()) { return; }
        CancelForget();
        CloseCopy();
        BatchPanel.IsVisible = false;
        MemoryScope.Text = device ? "Memories for all conversations on this Windows account" : "Memories for this conversation";
        await model.ReadChatMemoriesAsync(device, Current);
        if (Current()) { MemoryScope.BringIntoView(); }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia click boundary. The session model reports failed inspection.")]
    private async void OnReadMemory(object? sender, RoutedEventArgs args)
    {
        if (!Current() || sender is not Button { DataContext: MemorySummary row }) { return; }
        CancelForget();
        CloseCopy();
        await (Operation = PresentAsync(MemoryValue, () => model.SelectedMemory == row, async () =>
        {
            await model.InspectChatMemoryAsync(row, Current);
            if (Current() && model.SelectedMemory == row && model.CanAskAboutMemory) { model.SelectMemoryContext([row]); }
        }));
    }

    private void CancelForget()
    {
        forget = null;
        ForgetReview.IsVisible = false;
    }

    internal void Retire()
    {
        retired = true;
        model.PropertyChanged -= OnBatchChanged;
        DataContext = null;
        if (!savingCopy) { model.CloseChatMemories(); }
    }
}
