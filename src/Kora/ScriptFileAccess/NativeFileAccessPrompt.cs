using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Application.Interaction.FileAccess;

namespace Kora.ScriptFileAccess;

/// <summary>Hosts one native file-access card until it is answered, closed or cancelled.</summary>
internal sealed class NativeFileAccessPrompt : IFileAccessPrompt
{
    private FileAccessCardWindow? window;

    /// <summary>The open card window, so a spoken "choose another folder" can own the folder dialog.</summary>
    internal TopLevel? CurrentWindow => window;

    public Task PresentAsync(FileAccessCardViewModel card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var shown = new FileAccessCardWindow(card);
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            shown.Closed += (_, _) => closed.TrySetResult();
            window = shown;
            try
            {
                using var cancellation = cancellationToken.Register(() => Dispatcher.UIThread.Post(shown.Close));
                _ = card.Completion.ContinueWith(_ => Dispatcher.UIThread.Post(shown.Close), CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                shown.Show();
                await closed.Task;
            }
            finally { window = null; }
        });
    }
}
