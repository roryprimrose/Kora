using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Kora.Application.Definitions;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Artifacts;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class PromptParameterController(
    MainViewModel main, ArtifactCatalogue catalogue,
    PromptConversationSubmission submission,
    Func<bool> ownsHost, Func<long> ownershipRevision, ILogger<PromptParameterController> logger,
    PromptInputVoiceController? inputVoice = null, Func<bool>? nativeFocus = null) : IDisposable, IAsyncDisposable
{
    private readonly PromptInputVoiceController? voice = inputVoice;
    private Task voiceOperation = Task.CompletedTask;
    private long voiceFocusRevision;
    private int promptWindowFocused;
    private PromptParameterView? window;
    private PromptParameterWindow? adapter;
    private Func<Window>? getWorkbench;
    private Action<PromptParameterView>? presentWorkbench;
    internal PromptParameterView? View => window;
    internal void BindWorkbench(Func<Window> owner, Action<PromptParameterView> present)
    { getWorkbench = owner; presentWorkbench = present; }
    private PromptParameterDraft? draft;
    private CancellationTokenSource? lifetime;
    private long ownership;
    private bool busy;
    private bool disposed;
    private bool closing;
    private Task activeOperation = Task.CompletedTask;
    private SessionWorkspaceEntry? target;
    private Guid? nextTarget;
    private long targetRevision;
    private long reviewRevision;
    private PreparedPromptConversation? reviewed;
    private bool submissionHeld;
    private FormControl? reviewControl;
    private DateTimeOffset reviewExpires;
    private sealed record FormControl(RequestOrigin Origin, Func<bool> Admitted,
        Func<string, Func<bool>, CancellationToken, Task> Speak);
#pragma warning disable VSTHRD003 // Exposes this controller's owned operation for asynchronous observation without duplicating submission.
    internal Task ActiveOperation => activeOperation;
    internal Task ActiveVoiceOperation => voiceOperation;
#pragma warning restore VSTHRD003

    internal void Bind()
    {
        if (voice is not null) { voice.Changed += VoiceChanged; }
        main.PromptPreparationRequested += Open;
        main.PromptPreparationSuperseded += OnPrivacyClosed;
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.PropertyChanged += OnInputChanged;
        catalogue.Changed += OnCatalogueChanged;
        catalogue.ReloadFailed += OnReloadFailed;
        main.BindPromptPreparationShutdown(CloseAndWait);
        main.BindPromptFormCommands(new(OwnsFormInput, ExecuteFormCommand));
        BindAnswerReadDecisionGate();
    }

    private bool OwnsFormInput() => !disposed && !closing && window is { IsNativePresented: true }
        && ownsHost() && ownershipRevision() == ownership && draft?.Source.OwnedInstructionRevision is not null;

    private async Task<string> ExecuteFormCommand(PromptFormVoiceCommand command, RequestOrigin origin,
        Func<bool> admitted, Func<string, Func<bool>, CancellationToken, Task> speak)
    {
        if (busy || !OwnsFormInput() || !admitted() || command.Action is null)
        { return "Prompt form command refused. The exact form is unavailable or busy."; }
        var opened = window!;
        var action = command.Action.Value switch
        {
            PromptFormVoiceCommand.Operation.Preview => "Preview",
            PromptFormVoiceCommand.Operation.Target => "SelectTarget",
            PromptFormVoiceCommand.Operation.Review => "ReviewSubmit",
            PromptFormVoiceCommand.Operation.Confirm => "ConfirmSubmit",
            _ => "CancelReview",
        };
        activeOperation = Run(action, new(origin, admitted, speak), command.TargetName);
#pragma warning disable VSTHRD003 // Joins only the exact command just admitted by this controller.
        await activeOperation;
#pragma warning restore VSTHRD003
        return opened.Status.Text ?? "The prompt form operation could not be confirmed. Inspect this exact form before any new request; nothing is repeated automatically.";
    }

    private Task Open(PromptParameterDraft proposed)
    {
        Close();
        if (disposed || closing || !ownsHost() || !proposed.IsCurrent)
        {
            proposed.Dispose();
            main.ReportHostInteractionFailure("The prompt form couldn't open because something changed. Choose the prompt again.");
            return Task.CompletedTask;
        }
        ownership = ownershipRevision();
        draft = proposed;
        BindAnswerReadDecisionGate();
        lifetime = new();
        void RunAction(string action)
        {
            if (!busy) { activeOperation = Run(action); }
        }
        if (getWorkbench is not null && presentWorkbench is not null)
        {
            window = new(getWorkbench(), proposed, Edit, RunAction, () => !disposed && main.CanRevealPrivatePresentation,
                SelectTarget, voice is null ? null : SpeakInput, CancelVoice);
        }
        else
        {
            adapter = new(proposed, Edit, RunAction, SelectTarget, voice is null ? null : SpeakInput, CancelVoice);
            window = adapter.View;
        }
        window.VoiceStatus.Text = voice?.Status ?? "Voice input unavailable. Current activated reply capture is not supported; native inputs remain available.";
        window.Deactivated += (_, _) => { Volatile.Write(ref promptWindowFocused, 0); CancelVoice(); RetireReview(); };
        window.Activated += (_, _) => { Volatile.Write(ref promptWindowFocused, 1); EnableReview(); };
        var opened = window;
        window.Closed += (_, _) => { if (ReferenceEquals(window, opened)) { Clear(); } };
        window.CloseRequested += (_, _) => Close();
        window.PresentationLost += (_, _) =>
        {
            if (!ReferenceEquals(window, opened)) { return; }
            Clear();
            Dispatcher.UIThread.Post(opened.Dispose);
        };
        if (presentWorkbench is not null) { presentWorkbench(window); }
        else { adapter!.Show(); }
        Volatile.Write(ref promptWindowFocused, (nativeFocus?.Invoke() ?? window.IsNativeActive) && window.IsNativePresented ? 1 : 0);
        return Task.CompletedTask;
    }

    private bool Eligible(PromptParameterDraft captured) => !disposed && window is { IsNativePresented: true } && ownsHost()
        && ownershipRevision() == ownership && ReferenceEquals(draft, captured) && captured.IsCurrent;

    private void Edit(string name, string value)
    {
        CancelVoice();
        RetireReview();
        window?.RetirePreview();
        if (draft is null) { return; }
        try { draft.SetValue(name, value); window!.Status.Text = "Input changed. Preview the whole expanded request again."; }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException)
        { window!.Status.Text = "That input is invalid. Use the displayed field format and limits, then preview the complete expanded request again. Nothing was submitted."; }
    }

    private void SelectTarget(SessionWorkspaceEntry? selected)
    {
        CancelVoice();
        RetireReview();
        Volatile.Write(ref target, selected);
        Interlocked.Increment(ref targetRevision);
        EnableReview();
    }

    private void RetireReview()
    {
        Interlocked.Increment(ref reviewRevision);
        Volatile.Write(ref reviewed, null);
        reviewControl = null;
        window?.RetireReview();
    }

    private void EnableReview()
    {
        if (window is { } opened)
        { opened.ReviewSubmit.IsEnabled = !busy && !submissionHeld && draft?.CanUse == true && target?.Authority.IsActive == true; }
    }

    private async Task Run(string action, FormControl? control = null, string? targetName = null)
    {
        if (busy || draft is not { } captured || window is not { } opened || lifetime is null) { return; }
        var token = lifetime.Token;
        var origin = control?.Origin ?? RequestOrigin.LocalUi;
        bool Admitted() => Eligible(captured) && (control?.Admitted() ?? true);
        async Task Readback(string text, Func<bool> current)
        {
            if (origin == RequestOrigin.ActivatedVoice) { await control!.Speak(text, current, token); }
            if (!current()) { throw new InvalidOperationException("The exact prompt form admission changed during review."); }
        }
        busy = true;
        main.NotifyResponseReadDecisionAvailability();
        opened.ConfirmSubmit.IsEnabled = false;
        opened.ReviewSubmit.IsEnabled = false;
        try
        {
            CancelVoice();
#pragma warning disable VSTHRD003 // Existing preview/submission waits for this prompt's exact capture release, not a new voice operation.
            if (voice is not null) { await voice.Quiescence; }
#pragma warning restore VSTHRD003
            if (!Admitted()) { throw new InvalidOperationException("The exact prompt form admission expired."); }
            if (submissionHeld) { throw new InvalidOperationException("Submission is held. Inspect its exact receipts; no replay from this form."); }
            if (string.Equals(action, "Preview", StringComparison.Ordinal))
            {
                RetireReview();
                opened.RetirePreview();
                var expanded = await captured.Preview(main.IsPromptSourceCurrent, token);
                if (!Admitted()) { return; }
                opened.Expanded.Text = expanded.UserRequest;
                opened.ContentsLink.Offer(
                    Kora.Core.Presentation.ReviewContents.FromText(expanded.Source.Name, "request.md", expanded.UserRequest, expanded.Digest),
                    () => Eligible(captured) && ReferenceEquals(window, opened));
                opened.Status.Text = "Complete expanded USER REQUEST. Preview is not submission or model/tool approval. Select an exact Active session, review retention and separately confirm.";
                await Readback("Complete expanded USER request. " + expanded.UserRequest
                    + " End of expanded request. Preview is not submission or model or tool approval.",
                    () => Admitted() && captured.IsUseCurrent(expanded));
            }
            else if (string.Equals(action, "SelectTarget", StringComparison.Ordinal))
            {
                SelectTarget(null);
                var selected = await submission.ResolveTarget(targetName!, Admitted, origin, token);
                await Readback("Select exact Active target: " + new PromptConversationTarget(selected)
                    + ". No request is submitted.", Admitted);
                opened.Targets.ItemsSource = new[] { new PromptConversationTarget(selected) };
                opened.Targets.SelectedItem = ((PromptConversationTarget[])opened.Targets.ItemsSource)[0];
                opened.Status.Text = "Exact Active target selected. Preview the complete request, then prompt form review.";
            }
            else if (action is "RefreshTargets" or "NextTargets")
            {
                RetireReview();
                Volatile.Write(ref target, null);
                Interlocked.Increment(ref targetRevision);
                opened.Targets.SelectedItem = null;
                opened.Targets.ItemsSource = null;
                var after = string.Equals(action, "NextTargets", StringComparison.Ordinal)
                    ? nextTarget ?? throw new InvalidOperationException("Refresh session metadata first.") : (Guid?)null;
                nextTarget = null;
                opened.NextTargets.IsEnabled = false;
                var page = await submission.ReadTargets(after, () => Eligible(captured), token);
                if (!Eligible(captured)) { return; }
                nextTarget = page.Next;
                opened.Targets.ItemsSource = page.Records.Where(entry => entry.Authority.IsActive)
                    .Select(entry => new PromptConversationTarget(entry)).ToArray();
                opened.NextTargets.IsEnabled = nextTarget is not null;
                opened.Status.Text = "Passive metadata observation only; explicitly select an Active immutable target. "
                    + (nextTarget is null ? "End of this observation." : "More metadata requires Next.");
            }
            else if (string.Equals(action, "CancelReview", StringComparison.Ordinal))
            {
                await Readback("Cancel this prompt form retention review. Nothing will be submitted.", Admitted);
                RetireReview();
                opened.Status.Text = "Retention review cancelled. Nothing submitted; eligible parameter values remain memory-only.";
            }
            else if (string.Equals(action, "ReviewSubmit", StringComparison.Ordinal))
            {
                if (submissionHeld) { throw new InvalidOperationException("Inspect the exact submission receipt; this form cannot retry."); }
                RetireReview();
                var selected = target ?? throw new InvalidOperationException("Explicitly select one existing Active session.");
                var selection = Interlocked.Read(ref targetRevision);
                var review = Interlocked.Read(ref reviewRevision);
                bool Current() => Admitted() && Volatile.Read(ref target) == selected
                    && Interlocked.Read(ref targetRevision) == selection && Interlocked.Read(ref reviewRevision) == review && !submissionHeld;
                var prepared = await submission.Prepare(captured, selected, main.IsPromptSourceCurrent, Current, token, origin);
                if (!Current()) { return; }
                opened.RetentionReview.Text = $"Exact immutable target: {new PromptConversationTarget(selected)}\n"
                    + $"Observed metadata: {LocalTimeDisplay.Format(DateTimeOffset.UtcNow)}\nOwned source: {prepared.Expanded.Source.Id} | kind {prepared.Expanded.Source.Kind}\n"
                    + $"Original native revision: {prepared.Expanded.Source.OwnedInstructionRevision}\nOriginal source digest: {prepared.Expanded.Source.Digest}\n"
                    + $"Expanded digest: {prepared.Expanded.Digest} | value revision {prepared.Expanded.ValueRevision}\n"
                    + "Confirming saves the entire expanded text below as one user message in this exact session's private, readable SQLite store. "
                    + "This is not a claim of encryption. It creates a fresh host task and required audit; existing retention applies. "
                    + "Credential screening is best-effort and rejects detected risk. It cannot guarantee secret-free text. There is no Save anyway or silent redaction. "
                    + "The displayed source metadata is temporary. Only the approved expanded user body is saved; hidden form values, templates and source paths are not. "
                    + "A local host turn that passes its exact required checks may run allowed read-only tools and save its genuine assistant answer. "
                    + "If its required checks are unavailable, it stays unavailable. No setup, authentication, side effects or fallback after a local rejection is included. "
                    + "Existing saved drafts and unsent Sessions message buffers stay unchanged. Cancel writes no conversation message.\n\nComplete expanded request:\n"
                    + prepared.Expanded.UserRequest;
                await Readback(opened.RetentionReview.Text
                    + "\nEnd of complete expanded request. Say prompt form confirm to retain this request, or prompt form cancel.",
                    () => Current() && captured.IsUseCurrent(prepared.Expanded));
                if (!Current()) { return; }
                Volatile.Write(ref reviewed, prepared);
                reviewControl = control;
                reviewExpires = DateTimeOffset.UtcNow.AddSeconds(60);
                opened.ConfirmSubmit.IsEnabled = true;
                opened.CancelReview.IsEnabled = true;
                opened.Status.Text = "Review the whole exact expanded USER text and immutable target above; separate confirmation is required."
                    + (control is null ? string.Empty : " Use prompt form confirm within 60 seconds, or prompt form cancel.");
            }
            else if (string.Equals(action, "ConfirmSubmit", StringComparison.Ordinal))
            {
                var prepared = reviewed ?? throw new InvalidOperationException("Review the current expanded request and exact target first.");
                var prior = reviewControl;
                bool ReviewedChannel() => control is null || prior is not null && prior.Origin == origin
                    && prior.Admitted() && DateTimeOffset.UtcNow < reviewExpires;
                if (!ReviewedChannel()) { RetireReview(); throw new InvalidOperationException("Review this exact prompt form again through the same command channel."); }
                var selection = Interlocked.Read(ref targetRevision);
                bool Current() => Admitted() && ReviewedChannel() && ReferenceEquals(Volatile.Read(ref reviewed), prepared)
                    && Volatile.Read(ref target) == prepared.Target && Interlocked.Read(ref targetRevision) == selection
                    && captured.IsUseCurrent(prepared.Expanded);
                var receipt = await submission.Submit(prepared, main.IsPromptSourceCurrent, Current, token, origin);
                // A known COMMIT/terminal receipt stays truthful even when cancellation or closure follows.
                if (!ReferenceEquals(window, opened)) { return; }
                submissionHeld = true;
                Volatile.Write(ref reviewed, null);
                captured.Dispose();
                foreach (var input in opened.Inputs.Values) { input.Text = string.Empty; input.IsEnabled = false; }
                opened.RetirePreview();
                opened.Preview.IsEnabled = false;
                opened.RefreshTargets.IsEnabled = false;
                opened.NextTargets.IsEnabled = false;
                opened.Targets.IsEnabled = false;
                opened.Status.Text = $"Original USER message retained. HOST {receipt.Message.Outcome} / {receipt.Message.Reason}. "
                    + $"Session {receipt.Message.Request.SessionId.Value:D}; message sequence {receipt.Message.Sequence}; "
                    + $"request {receipt.Message.Request.RequestId.Value:D}; task {receipt.Task.Request.TaskId.Value:D}. "
                    + "Inspect this exact session through Sessions > Read conversation and task receipts. No replay."
                    + (receipt.Message.AssistantResponse is not null
                        ? " Genuine ASSISTANT answer retained separately in that exact session; this source form does not copy its private body."
                        : " No assistant answer retained.");
            }
        }
        catch (ConversationSubmissionUnconfirmedException exception)
        {
            submissionHeld = true;
            RetireReview();
            if (ReferenceEquals(window, opened))
            {
                opened.Preview.IsEnabled = false;
                opened.Status.Text = "Submission could not be confirmed; the content may already be saved. Do not repeat it automatically or assume it was undone. "
                    + $"Inspect the exact conversation and task receipts for session {exception.Request.SessionId.Value:D}, request {exception.Request.RequestId.Value:D}, "
                    + $"task {exception.Request.TaskId.Value:D} before a fresh request.";
            }
        }
        catch (OperationCanceledException) { if (ReferenceEquals(window, opened)) { opened.RetirePreview(); } }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            PreparationFailed(logger, exception.GetType().Name);
            if (ReferenceEquals(window, opened))
            {
                RetireReview();
                opened.RetirePreview();
                opened.Status.Text = "The prompt could not be prepared or its source changed. Cancel this review and select the current prompt revision. Nothing is approved by this error.";
            }
        }
        finally { busy = false; EnableReview(); main.NotifyResponseReadDecisionAvailability(); }
    }

    private void OnPrivacyClosed(object? sender, EventArgs args) => DispatchClose();
    private void SpeakInput(string name)
    {
        if (busy || submissionHeld || draft is not { } captured || window is not { } opened || lifetime is null || voice is null) { return; }
        if (!(nativeFocus?.Invoke() ?? opened.IsNativeActive))
        { CancelVoice(); opened.VoiceStatus.Text = "Focus this exact private prompt form before speaking an input."; return; }
        if (voice.IsActive) { opened.VoiceStatus.Text = "Cancel the current spoken input before choosing another declared name."; return; }
        RetireReview();
        opened.RetirePreview();
        var focus = Interlocked.Read(ref voiceFocusRevision);
        bool Focused() => Eligible(captured) && ReferenceEquals(window, opened) && Volatile.Read(ref promptWindowFocused) != 0
            && Interlocked.Read(ref voiceFocusRevision) == focus
            && (nativeFocus?.Invoke() ?? true)
            && !busy && !submissionHeld;
        voiceOperation = BeginVoice(captured, name, opened, Focused, lifetime.Token);
    }

    private async Task BeginVoice(PromptParameterDraft captured, string name, PromptParameterView opened,
        Func<bool> focused, CancellationToken token)
    {
        try
        {
            await voice!.Begin(captured, name, focused, (declared, text) =>
            {
                if (!focused()) { throw new InvalidOperationException("The exact prompt input focus changed."); }
                opened.Inputs[declared].Text = text;
            }, token);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            PreparationFailed(logger, exception.GetType().Name);
            CancelVoice();
            if (ReferenceEquals(window, opened))
            { opened.VoiceStatus.Text = "Prompt voice input failed. Capture retired; use native fields or close and reselect."; }
        }
    }

    private void CancelVoice()
    {
        Interlocked.Increment(ref voiceFocusRevision);
        voice?.Retire("Spoken prompt input retired. No late text or automatic submission.");
    }
    private void VoiceChanged(object? sender, EventArgs args)
    {
        if (window is { } opened) { opened.VoiceStatus.Text = voice!.Status; }
    }
    private void OnInputChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.CommandText)) { HoldRetiredPromptAnswerReadInput(); }
        if (args.PropertyName is nameof(MainViewModel.CommandText) && main.IsPromptFormControlInput) { return; }
        if (args.PropertyName is nameof(MainViewModel.CommandText) or nameof(MainViewModel.CallPolicyRevision))
        { DispatchClose(); }
    }
    private void OnCatalogueChanged(object? sender, EventArgs args) => DispatchClose();
    private void OnReloadFailed(object? sender, ArtifactCatalogueReloadFailedEventArgs args) => DispatchClose();

    private void DispatchClose()
    {
        var opened = window;
        if (Dispatcher.UIThread.CheckAccess()) { Close(); }
        else { Dispatcher.UIThread.Post(() => { if (ReferenceEquals(window, opened)) { Close(); } }); }
    }

    private void Close()
    {
        var opened = window;
        Clear();
        opened?.Close();
    }

    internal async Task CloseAndWait()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            await Dispatcher.UIThread.InvokeAsync(CloseAndWait);
            return;
        }
        closing = true;
        main.NotifyResponseReadDecisionAvailability();
        try
        {
            Close();
#pragma warning disable VSTHRD003 // Join only this controller's cancelled callback; asynchronous awaiting leaves its Avalonia dispatcher free.
            await activeOperation;
            await voiceOperation;
            if (voice is not null) { await voice.Quiescence; }
#pragma warning restore VSTHRD003
        }
        finally { activeOperation = Task.CompletedTask; closing = false; main.NotifyResponseReadDecisionAvailability(); }
    }

    private void Clear()
    {
        Volatile.Write(ref promptWindowFocused, 0);
        CancelVoice();
        var cancellation = lifetime;
        lifetime = null;
        draft?.Dispose();
        draft = null;
        Volatile.Write(ref target, null);
        nextTarget = null;
        Interlocked.Increment(ref targetRevision);
        Interlocked.Increment(ref reviewRevision);
        Volatile.Write(ref reviewed, null);
        submissionHeld = false;
        var opened = window;
        window = null;
        adapter = null;
        opened?.ClearPrivateText();
        main.NotifyResponseReadDecisionAvailability();
        try { cancellation?.Cancel(); }
        finally { cancellation?.Dispose(); }
    }

    public void Dispose()
    {
        disposed = true;
        main.PromptPreparationRequested -= Open;
        main.PromptPreparationSuperseded -= OnPrivacyClosed;
        main.PrivacyClosureRequested -= OnPrivacyClosed;
        main.PropertyChanged -= OnInputChanged;
        catalogue.Changed -= OnCatalogueChanged;
        catalogue.ReloadFailed -= OnReloadFailed;
        main.BindPromptPreparationShutdown(null);
        main.BindPromptFormCommands(null);
        if (voice is not null) { voice.Changed -= VoiceChanged; }
        main.UnbindPromptInputVoice(voice);
        voice?.CloseAdmission();
        Close();
    }

    public async ValueTask DisposeAsync()
    {
        Dispose();
        await CloseAndWait();
        if (voice is not null) { await voice.DisposeAsync(); }
    }
}
