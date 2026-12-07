using Avalonia.Threading;
using Kora.Application.Presentation;
using static Kora.Application.Presentation.IPickerOpenerTarget;
using Kora.Application.ViewModels;
using Kora.Core.Context;
using Kora.Core.Diagnostics;

namespace Kora;

public sealed partial class App
{
    private void BindPickerOpeners(MainViewModel main)
    {
        var native = new NativePickerOpeners(main, operation => operation switch
        {
            PickerOpenerCommand.Operation.AttachFile or PickerOpenerCommand.Operation.ExportAnswer =>
                sessionsWindow?.CapturePicker(operation),
            PickerOpenerCommand.Operation.ExportEvidence => evidenceWindow?.CaptureExportPicker(),
            PickerOpenerCommand.Operation.RegisterSkillFolder => sharedSkillSources?.CaptureRegisterPicker(),
            PickerOpenerCommand.Operation.RegisterKnowledgeFolder => CaptureKnowledgePicker(main),
            _ => null,
        });
        main.BindPickerOpeners(native);
        sessionsWindow!.JoinPickerOpenersAsync = native.StopAsync;
        sessionsWindow.PickerOpenersQuiescent = () => native.IsQuiescent;
        sessionsWindow.RetirePickerOpeners = native.Dispose;
    }

    private PickerOpenerTarget? CaptureKnowledgePicker(MainViewModel main)
    {
        var settings = settingsWindow;
        var response = responseWindow;
        bool Current() => settings is not null && response is not null
            && ReferenceEquals(settingsWindow, settings) && ReferenceEquals(responseWindow, response)
            && main.CanRevealPrivatePresentation && !main.IsProtectedCall;
        return Current() ? new("Open the folder picker for a device-local knowledge source. Choose the folder using native controls, "
            + "then enter its name and review its metadata and separate copy consent. No folder path will be spoken.",
            Current, async (admitted, presented, selected, token) =>
            {
                if (!Current() || !admitted()) { throw new InvalidOperationException("Knowledge source registration is unavailable."); }
                settings!.Navigate(SettingsSection.Sessions, admitted);
                var owner = response!.PrepareWorkbenchOwner();
                if (owner.PresentedHostedView is not SettingsView view)
                { throw new InvalidOperationException("The owning native Settings view is unavailable."); }
                await view.OpenKnowledgeRegistrationPickerAsync(admitted, presented, selected, token);
            }) : null;
    }

    internal sealed class NativePickerOpeners(MainViewModel main,
        Func<PickerOpenerCommand.Operation, PickerOpenerTarget?> capture) : IPickerOpenerTarget, IDisposable
    {
        private CancellationTokenSource? active;
        private Task operation = Task.CompletedTask;
        private bool stopping;
        private bool disposed;
        internal bool IsQuiescent => operation.IsCompleted;

        public async Task<PickerOpenerTarget?> CaptureAsync(PickerOpenerCommand.Operation action) =>
            await Dispatcher.UIThread.InvokeAsync(() => !disposed && !stopping && IsQuiescent ? capture(action) : null);

        public async Task<PickerOpenerOutcome> PresentAsync(PickerOpenerTarget target, Func<bool> admitted, Task<bool> openerCompleted)
        {
            if (disposed || stopping || !IsQuiescent) { return PickerOpenerOutcome.Unavailable; }
            var presented = new TaskCompletionSource<PickerOpenerOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            var cancellation = new CancellationTokenSource();
            var resume = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Request);
            active = cancellation;
            operation = RunAsync();
            return await presented.Task;

            async Task RunAsync()
            {
                var terminated = false;
                try
                {
                    await Dispatcher.UIThread.InvokeAsync(async () =>
                    {
                        using var activity = resume();
                        var completed = false;
                        try
                        {
                            bool HostCurrent() => !disposed && !stopping && !cancellation.IsCancellationRequested && admitted();
                            bool Current() => HostCurrent() && target.IsCurrent();
                            async Task<bool> Selected()
                            {
#pragma warning disable VSTHRD003 // Join the original opener's terminal audit before admitting its native selection.
                                return await openerCompleted.WaitAsync(cancellation.Token) && Current();
#pragma warning restore VSTHRD003
                            }
                            if (!Current()) { presented.TrySetResult(PickerOpenerOutcome.Stale); completed = true; return; }
                            await target.OpenAsync(HostCurrent, () =>
                                presented.TrySetResult(Current() ? PickerOpenerOutcome.Presented : PickerOpenerOutcome.Stale),
                                Selected, cancellation.Token);
                            completed = true;
                        }
                        finally { activity.Complete(completed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed); }
                    });
                    presented.TrySetResult(PickerOpenerOutcome.Unavailable);
                    terminated = true;
                }
                catch (OperationCanceledException)
                {
                    terminated = true;
                    presented.TrySetResult(PickerOpenerOutcome.Stale);
                    main.ReportHostInteractionFailure("Folder or file selection was cancelled. The requested operation is not confirmed complete.");
                }
                catch (Exception exception) when (exception is InvalidOperationException or IOException
                    or UnauthorizedAccessException or ArgumentException)
                {
                    terminated = true;
                    presented.TrySetResult(PickerOpenerOutcome.Failed);
                    main.ReportHostInteractionFailure("Folder or file selection could not be completed. The reason is unknown. No completion is confirmed.");
                }
                finally
                {
                    if (!terminated) { main.ReportHostInteractionFailure("Folder or file selection failed unexpectedly. The requested operation is not confirmed complete. Its work must finish stopping before shutdown can continue."); }
                    presented.TrySetResult(PickerOpenerOutcome.Failed);
                    if (ReferenceEquals(active, cancellation)) { active = null; }
                    cancellation.Dispose();
                }
            }
        }

        internal async Task StopAsync()
        {
            stopping = true;
            try
            {
                if (active is { } cancellation) { await cancellation.CancelAsync(); }
#pragma warning disable VSTHRD003 // Join this owner's exact picker and selected native continuation.
                await operation;
#pragma warning restore VSTHRD003
            }
            finally { stopping = false; }
        }

        public void Dispose()
        {
            disposed = true;
            active?.Cancel();
            main.BindPickerOpeners(null);
        }
    }
}
