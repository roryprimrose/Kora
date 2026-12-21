using Avalonia.Controls;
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
        Forget.Click += (_, _) =>
        {
            if (!Current() || !model.CanEditMemory) { return; }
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

    internal async Task ReadAsync(bool device)
    {
        if (!Current()) { return; }
        CancelForget();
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
        await (Operation = model.InspectChatMemoryAsync(row, Current));
        if (!Current() || model.SelectedMemory != row || !model.CanAskAboutMemory && !model.CanEditMemory) { return; }
        if (model.CanAskAboutMemory) { model.SelectMemoryContext([row]); }
        MemoryValue.BringIntoView();
        MemoryValue.Focus();
    }

    private void CancelForget()
    {
        forget = null;
        ForgetReview.IsVisible = false;
    }

    internal void Retire()
    {
        retired = true;
        DataContext = null;
        model.CloseChatMemories();
    }
}
