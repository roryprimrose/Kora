using System.ComponentModel;
using Avalonia.Controls;
using Kora.Application.Skills;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;
using Kora.Core.Skills;
using Microsoft.Extensions.Logging;
using OwnedSkillConfirmation = Kora.Application.Skills.OwnedSkillAuthoringCommand.Confirmation;

namespace Kora;

internal sealed partial class ObservationWorkflowController(
    MainViewModel main, OwnedSkillSaveWorkflow save, OwnedSkillInvocationWorkflow sources, ObservationSkillWorkflow workflow,
    Func<bool> ownsHost, Func<long> ownershipRevision, ILogger<ObservationWorkflowController> logger) : IAsyncDisposable
{
    private ObservationWorkflowView? window;
    private Func<Window>? getWorkbench;
    private Action<ObservationWorkflowView>? presentWorkbench;
    private Func<bool>? operationPresentation;
    private bool invoking;
    internal ObservationWorkflowView? View => window;
    internal void BindWorkbench(Func<Window> ownerWindow, Action<ObservationWorkflowView> present)
    { getWorkbench = ownerWindow; presentWorkbench = present; }
    private OwnedSkillAuthoringAuthority? original;
    private CancellationTokenSource? lifetime;
    private ObservationWorkflowUse? use;
    private OwnedDeclarativeSkillDocument? validated;
    private Task active = Task.CompletedTask;
    private long ownerRevision;
    private long callRevision;
    private long draftRevision;
    private long invocationRevision;
    private Guid? nextTarget;
    private bool dirty;
    private bool uncertain;
    private bool closing;
    private bool disposed;
    private bool stepPending;
    private OwnedSkillAuthoringAuthority? confirmationInput;
    private Task spokenConfirmation = Task.CompletedTask;
    private bool confirmingSpokenReview;

#pragma warning disable VSTHRD003 // The controller retains its operation until all real work joins.
    internal Task ActiveOperation => active;
#pragma warning restore VSTHRD003

    internal void Bind()
    {
        main.PrivacyClosureRequested += PrivacyClosed;
        main.PropertyChanged += MainChanged;
    }

    private bool OriginalEligible() => !disposed && ownsHost() && ownerRevision == ownershipRevision()
        && callRevision == main.CallPolicyRevision && main.CanRevealPrivatePresentation && main.IsSkillReviewCallEligible
        && !main.IsResponseInteractionPending && original?.IsCurrent() == true && lifetime?.IsCancellationRequested == false;
    private bool Eligible() => OriginalEligible() && (invoking || operationPresentation?.Invoke() != false);

    internal async Task Handle(string input, OwnedSkillAuthoringAuthority authority)
    {
        var command = ObservationWorkflowCommand.Parse(input);
        if (command.Operation is "status")
        {
            if (main.CanRevealPrivatePresentation && window is { IsNativePresented: true } opened)
            { opened.Status.Text = "Observation workflow: " + (use?.State.ToString() ?? "disabled/no reviewed use") + (active.IsCompleted ? "; owned operation joined." : "; owned operation not yet joined."); }
            else { main.ReportHostInteractionFailure("Open the observation workflow window to see its status."); }
            return;
        }
        if (command.Operation is "approve-step" or "deny-step")
        {
            if (!stepPending || window?.IsNativePresented != true || !Eligible() || !authority.IsCurrent())
            { throw new InvalidOperationException("No current exact observation-step review can accept that confirmation."); }
            window!.CompleteApproval(command.Operation is "approve-step");
            return;
        }
        if (command.Operation is "continue-save" or "confirm-save" or "discard-draft")
        {
            if (confirmingSpokenReview)
            { main.ReportHostInteractionFailure("The workflow readback is still playing. Wait for it to finish before confirming again."); return; }
            confirmingSpokenReview = true;
            spokenConfirmation = ConfirmSpokenReview(new("workflow", Literal: command.Operation), authority);
#pragma warning disable VSTHRD003 // Join the exact readback without replacing the original save or close operation.
            await spokenConfirmation;
#pragma warning restore VSTHRD003
            return;
        }
        if (command.Operation is "cancel")
        {
            Retire();
#pragma warning disable VSTHRD003 // A cancellation request does not release or abandon native reviews/I/O.
            await active;
#pragma warning restore VSTHRD003
            if (main.CanRevealPrivatePresentation && window is { IsNativePresented: true } opened)
            { opened.Status.Text = uncertain
                ? "Cancelled/retired. The work has finished, but publication may have occurred. Close/discard, then List/Reopen the exact version before any retry; undo is not confirmed."
                : "Cancelled/retired. The work has finished. No complete workflow result is claimed. Close/discard and open a fresh review."; }
            return;
        }
        if (!active.IsCompleted) { throw new InvalidOperationException("Wait for the owned operation to join, or Cancel; no overlapping workflow is admitted."); }
        active = RunReported(command, authority);
        if (command.Operation is "invoke") { return; }
#pragma warning disable VSTHRD003 // Observe this exact controller-owned operation.
        await active;
#pragma warning restore VSTHRD003
    }

    private async Task RunReported(ObservationWorkflowCommand command, OwnedSkillAuthoringAuthority authority)
    {
        try
        {
            if (command.Operation is "Invalid") { throw new InvalidOperationException(ObservationWorkflowCommand.Syntax); }
            if (command.Operation is "close")
            {
                if (window is not { } old) { return; }
                var privateCurrent = main.CaptureOwnedSkillWorkflowDiscardEligibility(authority);
                var owner = ownershipRevision();
                var draft = draftRevision;
                bool Private() => ownsHost() && owner == ownershipRevision() && privateCurrent() && draft == draftRevision;
                if (dirty)
                {
                    if (!Private()) { throw new InvalidOperationException("Fresh private presentation is required to discard this retired draft."); }
                    old.Show();
                    old.Activate();
                    confirmationInput = authority;
                    if (!await old.Confirm("Discard unsaved workflow draft", "This workflow draft is kept only in memory and is not autosaved. Discard it and close?",
                        "Discard draft and close", Private, CancellationToken.None,
                        new("workflow", Literal: "discard-draft"),
                        "Discard the unsaved workflow draft and close. The draft will be lost. Nothing is saved or run.")) { return; }
                }
                Retire();
                closing = true;
                old.Close();
                window = null;
                closing = false;
                lifetime?.Dispose();
                lifetime = null;
                original = null;
                dirty = false;
                uncertain = false;
                return;
            }
            if (window is null)
            {
                ownerRevision = ownershipRevision();
                callRevision = main.CallPolicyRevision;
                original = authority;
                lifetime = new();
                ObservationWorkflowView? created = null;
                Task Run(string action) => Start(created, action);
                created = getWorkbench is not null
                    ? new ObservationWorkflowView(getWorkbench(), Run, Eligible, () => main.CanRevealPrivatePresentation && !disposed)
                    : new ObservationWorkflowWindow(Run, Eligible).View;
                window = created;
                created.BindConfirmation = review => main.BindOwnedSkillConfirmation(review, confirmationInput
                    ?? throw new InvalidOperationException("The original workflow operation is unavailable."));
#pragma warning disable VSTHRD003 // The review joins its controller-owned readback before binding the next stage.
                created.ConfirmationOperation = () => spokenConfirmation;
#pragma warning restore VSTHRD003
                if (presentWorkbench is not null) { created.PresentRequested += () => presentWorkbench(created); }
                created.PresentationLost += (_, _) =>
                {
                    if (!invoking) { validated = null; InvalidateUse(); }
                };
                created.DraftChanged += () =>
                {
                    if (!ReferenceEquals(window, created)) { return; }
                    draftRevision++; dirty = true; validated = null; InvalidateUse();
                };
                created.InvocationChanged += () => { if (ReferenceEquals(window, created)) { InvalidateUse(); } };
                created.Closing += OnClosing;
                created.Show();
            }
            var opened = window;
            opened.Show();
            operationPresentation = opened.CapturePresentation();
            if (!Eligible() || !authority.IsCurrent()) { throw new InvalidOperationException("Original private workflow authority expired. Close/discard before starting a fresh operation."); }
            opened.Activate();
            var token = lifetime!.Token;
            if (command.Operation is "create" or "name" or "description" or "definition" or "validate" or "save" or "reopen")
            { opened.Authoring.IsExpanded = true; }
            switch (command.Operation)
            {
                case "editor":
                    opened.Status.Text = "Choose List to find a saved workflow, or expand Create or edit a workflow to write one.";
                    break;
                case "create":
                    if (dirty) { throw new InvalidOperationException("Save or explicitly Close/discard this draft before creating another."); }
                    InvalidateUse();
                    opened.IdInput.Text = command.Id ?? opened.IdInput.Text;
                    opened.VersionInput.Text = command.Version ?? opened.VersionInput.Text;
                    opened.NameInput.Text = "";
                    opened.DescriptionInput.Text = "";
                    opened.Definition.Text = "";
                    uncertain = false;
                    dirty = false;
                    opened.Status.Text = "Enter the workflow details and steps in JSON, then choose Validate and Save. Saving doesn't enable or run it.";
                    break;
                case "name": opened.NameInput.Text = command.Literal; break;
                case "description": opened.DescriptionInput.Text = command.Literal; break;
                case "definition": opened.Definition.Text = command.Literal; break;
                case "validate":
                    validated = opened.Document();
                    opened.Status.Text = "The complete workflow passed the native format and allowed-limit checks. Nothing has been saved, enabled or run.";
                    break;
                case "save":
                    if (uncertain) { throw new InvalidOperationException("Save is unconfirmed; List/Reopen the exact version before any retry."); }
                    var document = validated ?? throw new InvalidOperationException("Validate this exact draft first.");
                    var draft = draftRevision;
                    confirmationInput = authority;
                    var saved = await save.Save(document, authority, () => Eligible() && draft == draftRevision
                        && ReferenceEquals(validated, document), opened, token);
                    if (saved is not null && Eligible())
                    {
                        dirty = false;
                        validated = null;
                        opened.Status.Text = "Saved this version and left it turned off. Choose List, select the saved version and an open conversation, enter the request, then choose Review.";
                    }
                    break;
                case "list":
                    var records = await save.List(original!, token);
                    if (!Eligible()) { throw new InvalidOperationException("List authority expired."); }
                    opened.Saved.ItemsSource = records.Where(row => row.Document.ObservationWorkflow is not null).ToArray();
                    opened.Status.Text = opened.Saved.ItemCount == 0
                        ? "No workflows are saved. Expand Create or edit a workflow to write one."
                        : "Select a workflow. Choose Targets to list open conversations or Reopen to see the saved steps. Selecting a workflow doesn't run it.";
                    break;
                case "reopen":
                    if (dirty) { throw new InvalidOperationException("Save or explicitly Close/discard the current draft first."); }
                    var selected = opened.Saved.SelectedItem as OwnedDeclarativeSkillSnapshot;
                    var snapshot = await save.Read(command.Id ?? selected?.Document.Id ?? "",
                        command.Version ?? selected?.Document.Version ?? "", original!, token)
                        ?? throw new InvalidDataException("The exact saved revision is absent.");
                    if (!Eligible() || snapshot.Document.ObservationWorkflow is null)
                    { throw new InvalidOperationException("The source is not a current observation workflow."); }
                    opened.IdInput.Text = snapshot.Document.Id;
                    opened.VersionInput.Text = snapshot.Document.Version;
                    opened.NameInput.Text = snapshot.Document.Name;
                    opened.DescriptionInput.Text = snapshot.Document.Description;
                    opened.Definition.Text = snapshot.Document.Guidance;
                    dirty = false;
                    uncertain = false;
                    validated = null;
                    opened.Status.Text = "Opened the saved steps. Save changes as a new version. The original stays unchanged.";
                    break;
                case "targets":
                case "next-targets":
                    InvalidateUse();
                    opened.Targets.ItemsSource = null;
                    var page = await sources.ReadTargetsAsync(command.Operation is "next-targets"
                        ? nextTarget ?? throw new InvalidOperationException("No next target page.") : null, original!, Eligible, token);
                    if (!Eligible()) { throw new InvalidOperationException("Target inspection authority expired."); }
                    nextTarget = page.Next;
                    opened.Targets.ItemsSource = page.Records.Where(row => row.Authority.IsActive)
                        .Select(row => new OwnedSkillConversationTarget(row)).ToArray();
                    opened.Status.Text = "Select exactly one existing Active conversation. No history is read or written.";
                    break;
                case "target":
                    opened.Targets.SelectedItem = ((opened.Targets.ItemsSource as OwnedSkillConversationTarget[]) ?? [])
                        .SingleOrDefault(row => string.Equals(row.Entry.Authority.SessionId.Value.ToString("D"), command.Literal, StringComparison.Ordinal))
                        ?? throw new InvalidOperationException("Select an exact Active target from the current displayed page.");
                    break;
                case "request": opened.Request.Text = command.Literal; break;
                case "review":
                    InvalidateUse();
                    var source = opened.Saved.SelectedItem as OwnedDeclarativeSkillSnapshot;
                    var target = (opened.Targets.SelectedItem as OwnedSkillConversationTarget)?.Entry
                        ?? throw new InvalidOperationException("Select one exact current Active target.");
                    var exact = invocationRevision;
                    use = await workflow.Review(command.Id ?? source?.Document.Id ?? "", command.Version ?? source?.Document.Version ?? "",
                        target, opened.Request.Text ?? "", original!, () => Eligible() && exact == invocationRevision, token);
                    opened.ReviewText.Text = use.SourceText + "\nOriginal request:\n" + use.Request + "\nActive target: " + target.Authority.SessionId.Value
                        + "\nHost bounds: 1-6 steps; 8192 source bytes; 4096 total input bytes; 8192 complete result bytes; 15 seconds total invocation, including step reviews. No retry, branches, loops, implicit continuation, model or external effects.";
                    opened.Status.Text = "Review the complete source, original request, target and bounds. Separately Enable, then Invoke. Each step still needs independent approval.";
                    break;
                case "enable":
                    await workflow.Enable(use ?? throw new InvalidOperationException("Review an exact saved source/request/target first."), token);
                    opened.Status.Text = "Exact reviewed workflow enabled once, temporarily. No step is approved or executed.";
                    break;
                case "invoke":
                    var reviewed = use ?? throw new InvalidOperationException("Review and separately enable this workflow first.");
                    var binding = invocationRevision;
                    invoking = true;
                    var result = await workflow.Invoke(reviewed, async (step, current, stepToken) =>
                    {
                        stepPending = true;
                        try
                        {
                            return await opened.Confirm("Approve exact observation step",
                                "Step " + step.Number + ": " + step.Tool + "\nExact input:\n" + step.Input
                                + "\nOriginal request:\n" + reviewed.Request + "\nActive target: " + reviewed.Target.Authority.SessionId.Value
                                + "\nRead-only original host action only. This approval grants nothing to later steps.",
                                "Approve this step once", () => Eligible() && current(), stepToken);
                        }
                        finally { stepPending = false; }
                    }, token);
                    if (!Eligible() || operationPresentation?.Invoke() == false || binding != invocationRevision || !ReferenceEquals(use, reviewed))
                    { throw new InvalidOperationException("Presentation or exact request authority expired; the late result is suppressed."); }
                    opened.ReviewText.Text = "";
                    opened.Result.Text = result;
                    opened.Status.Text = "Succeeded. Every declared observation ran once in order and all the work has finished. Result is native-only, not retained in history or disclosed to a model.";
                    break;
                default: throw new InvalidOperationException(ObservationWorkflowCommand.Syntax);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (exception is OwnedSkillPublicationUnconfirmedException) { uncertain = true; }
            WorkflowFailed(logger, exception.GetType().Name);
            use?.Dispose();
            window?.ClearReview();
            if (main.CanRevealPrivatePresentation && window is { IsNativePresented: true } opened && operationPresentation?.Invoke() != false)
            { opened.Status.Text = exception is OperationCanceledException
                ? "The workflow was cancelled and its work has finished. No complete result is confirmed."
                : "The observation workflow failed. Its results may be incomplete. Inspect the current workflow before a new review; no completion or undo is confirmed."; }
            main.ReportHostInteractionFailure("Observation workflow", "The observation workflow didn't finish, so its results may be incomplete.");
        }
        finally { invoking = false; operationPresentation = null; confirmationInput = null; }
    }

    private async Task ConfirmSpokenReview(OwnedSkillAuthoringCommand command, OwnedSkillAuthoringAuthority authority)
    {
        try
        {
            var review = await main.ReadOwnedSkillConfirmation(command, authority);
            if (review is null) { return; }
            var confirmed = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => review.Current() && review.Confirm());
            if (!confirmed)
            { main.ReportHostInteractionFailure("The workflow review changed before confirmation. Open the operation again and review the current workflow."); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or OperationCanceledException)
        {
            WorkflowFailed(logger, exception.GetType().Name);
            main.ReportHostInteractionFailure("The workflow wasn't confirmed by voice. Readback is unavailable or the review is out of date. Use the current on-screen review.");
        }
        finally { confirmingSpokenReview = false; }
    }

    private Task Start(ObservationWorkflowView? source, string action)
    {
        if (source is not null && ReferenceEquals(window, source) && source.IsNativePresented) { return Start(action); }
        main.ReportHostInteractionFailure("This observation workflow window is out of date. Open it again, then try again.");
        return Task.CompletedTask;
    }

    private async Task Start(string action)
    {
        try
        {
            Func<bool> current = action is "close" ? main.CaptureDefinitionObservationEligibility() : OriginalEligible;
            await Handle(action, new(RequestOrigin.LocalUi, current));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { WorkflowFailed(logger, exception.GetType().Name); main.ReportHostInteractionFailure("Observation workflow", "The requested operation failed or could not be confirmed. The cause is unknown. Inspect the affected item and any attempted destination before another request; completion or undo is not confirmed."); }
    }

    private void InvalidateUse()
    {
        invocationRevision++;
        use?.Dispose();
        use = null;
        window?.ClearReview();
    }

    private void Retire()
    {
        original?.Retire();
        lifetime?.Cancel();
        use?.Cancel();
        window?.ClearReview();
    }

    private void PrivacyClosed(object? sender, EventArgs args) { Retire(); window?.Hide(); }
    private void MainChanged(object? sender, PropertyChangedEventArgs args) { if (!OriginalEligible()) { Retire(); } }

    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (closing || args.Cancel) { return; }
        args.Cancel = true;
        if (!active.IsCompleted) { Retire(); return; }
        active = CloseOwner(window?.Owner as ResponseWindow);
    }

    private async Task CloseOwner(ResponseWindow? owner)
    {
        try
        {
            await RunReported(new("close"), new(RequestOrigin.LocalUi, main.CaptureDefinitionObservationEligibility()));
            if (window is null && owner?.IsVisible == true) { owner.Close(); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            WorkflowFailed(logger, exception.GetType().Name);
            main.ReportHostInteractionFailure("The observation workflow couldn't close cleanly. Its unsaved draft is still open.");
        }
    }

    internal async Task CloseAndWait()
    {
        Retire();
#pragma warning disable VSTHRD003 // Hold the owner until actual operation termination, including cancellation-ignoring source reads.
        await active;
#pragma warning restore VSTHRD003
        use?.Dispose();
        use = null;
        closing = true;
        window?.Close();
        window = null;
        closing = false;
        lifetime?.Dispose();
        lifetime = null;
    }

    internal async Task<bool> PrepareClose()
    {
        if (!active.IsCompleted)
        {
            Retire();
#pragma warning disable VSTHRD003 // Shutdown retains the operation until actual termination.
            await active;
#pragma warning restore VSTHRD003
        }
        if (dirty && window is { } opened)
        {
            var authority = new OwnedSkillAuthoringAuthority(RequestOrigin.LocalUi, static () => true);
            var privateCurrent = main.CaptureOwnedSkillWorkflowDiscardEligibility(authority);
            var owner = ownershipRevision();
            var draft = draftRevision;
            bool Private() => ownsHost() && owner == ownershipRevision() && privateCurrent() && draft == draftRevision;
            if (!Private()) { return false; }
            opened.Show();
            confirmationInput = authority;
            try
            {
                if (!await opened.Confirm("Unsaved observation workflow", "This workflow draft is kept only in memory and is not autosaved. Save it before closing, or explicitly discard it.",
                    "Discard draft and close", Private, CancellationToken.None,
                    new("workflow", Literal: "discard-draft"),
                    "Discard the unsaved workflow draft and close. The draft will be lost. Nothing is saved or run.")) { return false; }
            }
            finally { confirmationInput = null; }
        }
        await CloseAndWait();
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        disposed = true;
        await CloseAndWait();
        main.PrivacyClosureRequested -= PrivacyClosed;
        main.PropertyChanged -= MainChanged;
    }
}
