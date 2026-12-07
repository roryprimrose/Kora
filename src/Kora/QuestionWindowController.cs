using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Application;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class QuestionWindowController : IDisposable, IPendingQuestionNavigation
{
    private readonly MainViewModel main;
    private readonly NativeQuestionHost host;
    private readonly DurableVersionQuery query;
    private readonly IApplicationInfo info;
    private readonly NativeDetailRenderer renderer;
    private readonly ILogger<QuestionWindowController> logger;
    private INativeQuestionPresentation? window;
    private NativeQuestionViewModel? state;
    private bool running;
    private bool disposed;
    private int ownerUsers;
    internal bool IsOwnerInUse => running || ownerUsers > 0 || window is not null || sessionQuestions.Count != 0;

    internal QuestionWindowController(MainViewModel main, NativeQuestionHost host, DurableVersionQuery query,
        IApplicationInfo info, NativeDetailRenderer renderer, Func<bool> ownsDesktop,
        ILogger<QuestionWindowController> logger, Func<long>? admissionRevision = null)
    {
        this.main = main;
        this.host = host;
        this.query = query;
        this.info = info;
        this.renderer = renderer;
        this.logger = logger;
        host.BindGate(() => !disposed && ownsDesktop() && main.CanRevealPrivatePresentation);
        if (admissionRevision is not null) { host.BindAdmissionRevision(admissionRevision); }
        host.BindCallObservation(() => main.CallObservation);
        main.BindResponseReadDecisionGate(() => !disposed && !IsOwnerInUse);
        main.PrivacyClosureRequested += OnPrivacyClosure;
        main.BindPendingQuestionNavigation(this);
    }

    internal async Task ReviewVersionAsync(Window owner)
    {
        if (disposed) { return; }
        if (!main.CanRevealPrivatePresentation)
        {
            main.ReportPrivateWindowUnavailable("The question", true);
            return;
        }
        if (running) { await ReturnToCurrentQuestionAsync(owner); return; }
        window?.Close();
        main.RetireCurrentResponseSpeech();
        running = true;
        main.NotifyResponseReadDecisionAvailability();
        try
        {
            var version = string.Empty;
            var receipt = await query.RunAsync(RequestOrigin.LocalUi, () =>
            {
                if (!main.CanRevealPrivatePresentation) { throw new InvalidOperationException("Privacy closed before the local query."); }
                version = info.Version;
                return Task.CompletedTask;
            }, CancellationToken.None, async _ =>
                await host.AskVersionAsync(model =>
                {
                    OpenExact(owner, model);
                    return Task.CompletedTask;
                }, CancellationToken.None));
            if (!disposed && main.CanRevealPrivatePresentation)
            {
                window?.ReportOutcome(receipt.State == HostTaskState.Cancelled
                    ? "The exact local-version task and question were cancelled before dispatch. Their final record and audit were committed; no effect ran."
                    : $"Local version: {version}\n{DurableVersionQuery.StorageDisclosure}"
                    + $"\nVerified durable receipt: {receipt.State}. No model, grant or external effect was used."
                    + " Optional explicit question voice input is processed locally within its limits.");
            }
        }
        catch (OperationCanceledException)
        {
            const string ended = "The question was cancelled or ended before an answer came back. It won't be asked again automatically.";
            if (!disposed)
            {
                if (window is not null) { window.ReportOutcome(ended); }
                else { main.ReportHostInteractionFailure(ended); }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            const string failure = "The question couldn't be completed. Close it and ask again. Nothing will be retried automatically.";
            if (!disposed)
            {
                if (window is not null) { window.ReportOutcome(failure); }
                else { main.ReportHostInteractionFailure(failure); }
            }
            QueryFailure(logger, exception.GetType().FullName);
        }
        finally
        {
            running = false;
            if (window is null) { state = null; }
            main.NotifyResponseReadDecisionAvailability();
        }
    }

    internal async Task ReturnToCurrentQuestionAsync(Window owner)
    {
        if (disposed) { return; }
        ownerUsers++;
        main.NotifyResponseReadDecisionAvailability();
        try
        {
            var model = await host.ReturnToCurrentQuestionAsync(CancellationToken.None);
            if (disposed) { return; }
            if (model is null)
            {
                main.ReportHostInteractionFailure("There's no open question to go back to. Start a new one if you still need it.");
                return;
            }
            OpenExact(owner, model);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (!disposed)
            {
                main.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} couldn't reopen the current question. Check its status and start a new one if needed.");
            }
            QueryFailure(logger, exception.GetType().FullName);
        }
        finally
        {
            ownerUsers--;
            main.NotifyResponseReadDecisionAvailability();
        }
    }

    private void OpenExact(Window? owner, NativeQuestionViewModel model)
    {
        model.RefreshEligibility();
        if (disposed || !model.IsEditable) { return; }
        if (window is not null)
        {
            if (ReferenceEquals(state, model)) { window.Activate(); }
            return;
        }

        state = model;
        window = owner is ResponseWindow primary
            ? new QuestionView(model, renderer, primary, logger)
            : new QuestionWindow(model, renderer);
        main.NotifyResponseReadDecisionAvailability();
        var opened = window;
        opened.Closed += (_, _) =>
        {
            if (ReferenceEquals(window, opened))
            {
                window = null;
                if (!running) { state = null; }
                main.NotifyResponseReadDecisionAvailability();
            }
        };
        if (owner is ResponseWindow workbench && window is QuestionView question)
        { workbench.ShowInlineQuestion(question); }
        else if (window is QuestionWindow standalone)
        {
            if (owner is null) { standalone.Show(); }
            else { standalone.Show(owner); }
        }
        window.Activate();
    }

    public IPendingQuestionFocus? CaptureFocus(Guid sessionId, Guid taskId)
    {
        if (sessionQuestions.TryGetValue(new(sessionId), out var pending)
            && pending.Model is { } model && pending.View is { } view
            && model.Key.Request.TaskId.Value == taskId)
        {
            return CaptureSessionQuestionFocus(pending, model, view,
                () => pending.Host.ValidateFocusAsync(model), static () => true);
        }
        var original = state;
        var native = window;
        if (disposed || original is null || native is null
            || original.Key.Request.SessionId.Value != sessionId || original.Key.Request.TaskId.Value != taskId)
        { return null; }
        return CaptureExactFocus(original, native, () => host.ValidateFocusAsync(original), static () => true);
    }

    private PendingFocus? CaptureExactFocus(NativeQuestionViewModel original, INativeQuestionPresentation native,
        Func<Task<bool>> validate, Func<bool> originalInput)
    {
        var eligible = host.CaptureFocusEligibility(original);
        if (eligible is null) { return null; }
        var nativeLifetime = native.CaptureFocusLifetime();
        bool Exact() => !disposed && ReferenceEquals(state, original) && ReferenceEquals(window, native)
            && eligible() && nativeLifetime() && main.CanRevealPrivatePresentation && originalInput();
        return new PendingFocus(async admitted =>
        {
            if (!admitted() || !Exact() || !await validate() || !admitted() || !Exact()) { return false; }
            return await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (!admitted() || !Exact() || !await validate() || !admitted() || !Exact())
                { return false; }
                if (!await native.FocusExistingAsync(() => admitted() && Exact()) || !admitted() || !Exact()) { return false; }
                return await validate() && admitted() && Exact();
            });
        });
    }

    private sealed class PendingFocus(Func<Func<bool>, Task<bool>> focus) : IPendingQuestionFocus
    {
        private int used;
        public Task<bool> FocusAsync(Func<bool> isAdmitted) =>
            Interlocked.Exchange(ref used, 1) == 0 ? focus(isAdmitted) : Task.FromResult(false);
    }

    private void OnPrivacyClosure(object? sender, EventArgs args)
    {
        foreach (var pending in sessionQuestions.Values.ToArray())
        {
            pending.Model?.Close("Privacy closed. This session question cannot be answered.");
            pending.View?.Close();
        }
        state?.Close("Privacy closed. The original question cannot be answered through this window.");
        window?.Close();
        window = null;
        state = null;
        main.NotifyResponseReadDecisionAvailability();
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.BindPendingQuestionNavigation(null);
        main.PrivacyClosureRequested -= OnPrivacyClosure;
        host.BindGate(static () => false);
        OnPrivacyClosure(this, EventArgs.Empty);
        host.Dispose();
    }
}
