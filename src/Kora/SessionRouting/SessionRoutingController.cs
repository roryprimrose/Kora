using Avalonia.Threading;

using Kora.Application.Hosting;
using Kora.Application.Hosting.SessionRouting;
using Kora.Application.ViewModels;
using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed class SessionRoutingController : IDisposable
{
    private readonly MainViewModel main;
    private readonly SessionWorkspaceService workspace;
    private readonly SessionRoutingService routing;
    private SessionRoutingView? window;
    private SessionRoutingAdviceView? adviceWindow;
    private SessionRoutingReadbackView? readbackView;
    private Func<Avalonia.Controls.Window>? getWorkbench;
    internal void BindWorkbench(Func<Avalonia.Controls.Window> owner) => getWorkbench = owner;
    private bool adviceCancelled;
    private bool busy;
    private bool disposed;
    private Task<SessionRoutingReceipt?>? active;
    private readonly Lock inferenceGate = new();
    private CancellationTokenSource? inference;
    private readonly Func<SessionRoutingPresentationLease?>? retainPresentation;
    private SessionRoutingPresentationLease? presentation;

    internal SessionRoutingController(MainViewModel main, SessionWorkspaceService workspace,
        SessionConversationService conversation, ISessionWorkspaceAccess access, TimeProvider time,
        ISessionRelatednessMatcher? matcher = null, SessionRoutingControlAdmission? admission = null,
        Func<SessionRoutingPresentationLease?>? retainPresentation = null)
    {
        this.main = main;
        this.workspace = workspace;
        this.retainPresentation = retainPresentation;
        routing = new(workspace, conversation, access, time, matcher, admission, ReviewAdviceAsync);
    }

    internal void Bind()
    {
        main.BindDestinationSessionRouting(RouteAsync, () => presentation = retainPresentation?.Invoke());
        main.PrivacyClosureRequested += PrivacyClosed;
        workspace.SessionMetadataChanging += SourceChanged;
        workspace.SessionLifecycleChanged += SourceChanged;
        workspace.SessionRetired += SourceChanged;
    }

    internal Task<SessionRoutingReceipt?> RouteAsync(string body, RequestOrigin origin, Func<bool> admitted,
        ForegroundConversationTarget? foreground = null, ForegroundConversationTarget? lastSelected = null)
    {
        if (disposed || busy) { throw new InvalidOperationException("An exact destination review already owns routing input, or routing is closed."); }
        busy = true;
        active = RouteCoreAsync(body, origin, admitted, foreground, lastSelected);
        return active;
    }

    internal async Task<bool> PrepareShutdown()
    {
        Revoke();
        if (active is { } operation)
        {
            try { await operation; }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                main.ReportHostInteractionFailure($"Choosing a session for your request stopped because {AssistantNameDisplay.Current.Name} is closing. Check whether your request was sent.");
            }
        }
        return !busy;
    }

    internal Func<bool> CaptureShutdownEligibility()
    {
        var operation = active;
        return () => !busy && ReferenceEquals(active, operation);
    }

    private async Task<SessionRoutingReceipt?> RouteCoreAsync(string body, RequestOrigin origin, Func<bool> admitted,
        ForegroundConversationTarget? foreground, ForegroundConversationTarget? lastSelected)
    {
        using var cancellation = new CancellationTokenSource();
        lock (inferenceGate) { inference = cancellation; }
        adviceCancelled = false;
        try
        {
            var defaults = main.PromptSubmissionDefaults
                ?? throw new InvalidOperationException("Prompt submission defaults are unavailable. Inspect Settings before routing; nothing was submitted.");
            var submission = origin == RequestOrigin.ActivatedVoice ? defaults.ResolveVoice(body) : new(defaults.Send, body);
            var review = await routing.PrepareAsync(submission.Body, origin, () => !disposed && admitted(), cancellation.Token, foreground,
                lastSelected, main.CaptureRoutingAdviceConsent(), submission.Mode!.Value, main.CaptureVoiceRoutingPreferences());
            if (!routing.IsCurrent(review)) { throw new OperationCanceledException("Original routing admission changed."); }
            var permission = await routing.ReadReadbackPermissionAsync(review, cancellation.Token);
            if (permission is not null)
            {
                var readback = new SessionRoutingReadbackView(getWorkbench?.Invoke()
                    ?? new Avalonia.Controls.Window { Title = "Approve all request readback" }, review,
                    () => !disposed && admitted() && routing.IsCurrent(review));
                readbackView = readback;
                readback.Show();
                var reply = main.CreateApproveAllReadbackReply(review, () => readback.IsCurrent);
                if (reply is not null)
                {
                    void Cancel(object? sender, EventArgs args) => reply.Cancel();
                    readback.Closed += Cancel;
                    SessionRoutingVoiceReply.SessionRoutingVoiceAnswer? answer;
                    try { answer = await reply.StartAsync(); }
                    finally
                    {
                        await reply.DisposeAsync();
                        main.ReleaseSessionRoutingVoiceReply(reply);
                        readback.Closed -= Cancel;
                    }
                    if (!readback.IsCurrent || answer?.Choice != SessionRoutingVoiceReply.SessionRoutingVoiceChoice.Submit)
                    { return null; }
                    var automatic = await routing.SubmitReadbackAsync(review, permission, cancellation.Token);
                    if (automatic is not null) { return automatic; }
                }
                readback.Withdraw();
                readbackView = null;
            }
            var result = new TaskCompletionSource<SessionRoutingSelection?>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Failure(Exception exception) => main.ReportHostInteractionFailure(
                "Choosing a session for your request stopped, and it wasn't sent again. Check the session before trying again.");
            var opened = getWorkbench is not null
                ? new SessionRoutingView(getWorkbench(), routing, review, () => !disposed && admitted(), Failure,
                    main.CreateSessionRoutingVoiceReply, main.ReleaseSessionRoutingVoiceReply, main.CreateSessionRoutingSpokenSendReply)
                : new SessionRoutingWindow(routing, review, () => !disposed && admitted(), Failure,
                    main.CreateSessionRoutingVoiceReply, main.ReleaseSessionRoutingVoiceReply, main.CreateSessionRoutingSpokenSendReply).View;
            window = opened;
            opened.Closed += (_, _) => result.TrySetResult(opened.Result);
            if (getWorkbench is not null) { opened.Show(); } else { Show(opened.Owner); }
#pragma warning disable VSTHRD003 // Exact native close completion; awaiting leaves the dispatcher responsive.
            var selection = await result.Task;
#pragma warning restore VSTHRD003
            await opened.JoinAsync();
            if (opened.Failure is { } failure) { throw new InvalidOperationException("The exact destination review failed; no submission.", failure); }
            if (selection is null) { return null; }
            return await routing.SubmitAsync(selection, CancellationToken.None);
        }
        catch (OperationCanceledException) when (adviceCancelled) { return null; }
        finally
        {
            routing.Retire();
            lock (inferenceGate) { inference = null; }
            if (window is { } destination)
            {
                Withdraw(destination.Owner);
                await destination.JoinAsync();
            }
            window = null;
            readbackView?.Withdraw();
            readbackView = null;
            if (adviceWindow is { } advice) { Withdraw(advice.Owner); }
            adviceWindow = null;
            presentation = null;
            busy = false;
        }
    }

    private async Task<bool> ReviewAdviceAsync(SessionRoutingAdvice advice, Func<bool> admitted, CancellationToken token) =>
        await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            token.ThrowIfCancellationRequested();
            if (disposed || !admitted()) { throw new OperationCanceledException("Local advice disclosure admission changed."); }
            var result = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var opened = getWorkbench is not null ? new SessionRoutingAdviceView(getWorkbench(), advice, () => !disposed && admitted())
                : new SessionRoutingAdviceWindow(advice, () => !disposed && admitted()).View;
            adviceWindow = opened;
            opened.Closed += (_, _) => result.TrySetResult(opened.Result);
            if (getWorkbench is not null) { opened.Show(); } else { Show(opened.Owner); }
            try
            {
                var choice = await result.Task.WaitAsync(token);
                if (choice is { } allow) { return allow; }
                adviceCancelled = true;
                throw new OperationCanceledException("Local advice disclosure cancelled. Nothing submitted.");
            }
            finally
            {
                Withdraw(opened.Owner);
                adviceWindow = null;
            }
        });

    private void Show(Avalonia.Controls.Window opened)
    {
        if (presentation is { } retained) { retained.Show(opened); }
        else { opened.Show(); }
    }

    private void Withdraw(Avalonia.Controls.Window opened)
    {
        if (opened is ResponseWindow)
        {
            if (window is { } destination && ReferenceEquals(destination.Owner, opened)) { destination.Withdraw(); }
            if (adviceWindow is { } advice && ReferenceEquals(advice.Owner, opened)) { advice.Withdraw(); }
            return;
        }
        if (presentation is { } retained) { retained.Withdraw(opened); }
        else if (opened is SessionRoutingAdviceWindow advice) { advice.Withdraw(); }
        else if (opened is SessionRoutingWindow destination) { destination.Withdraw(); }
        else { throw new InvalidOperationException("Only exact routing windows are owned."); }
    }

    private void PrivacyClosed(object? sender, EventArgs args) => Revoke();
    private void SourceChanged(HostId<SessionIdentity> session) => Revoke();

    private void Revoke()
    {
        routing.Retire();
        lock (inferenceGate) { inference?.Cancel(); }
        void Withdraw() { adviceWindow?.Withdraw(); window?.Withdraw(); readbackView?.Withdraw(); }
        if (Dispatcher.UIThread.CheckAccess()) { Withdraw(); }
        else { Dispatcher.UIThread.Invoke(Withdraw); }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.BindSessionRouting(null);
        main.PrivacyClosureRequested -= PrivacyClosed;
        workspace.SessionMetadataChanging -= SourceChanged;
        workspace.SessionLifecycleChanged -= SourceChanged;
        workspace.SessionRetired -= SourceChanged;
        Revoke();
    }
}
