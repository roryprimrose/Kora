using System.ComponentModel;

using Avalonia.Controls;

using Kora.Application.Agents;
using Kora.Application.Definitions;
using Kora.Application.ViewModels;
using Kora.Core.Artifacts;
using Kora.Core.Hosting;
using Kora.Core.Agents;
using Kora.Core.Diagnostics;
using Kora.Application.Skills;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class AgentProfileEditorController(MainViewModel main, AgentProfileSaveWorkflow workflow,
    Func<bool> ownsHost, Func<long> ownerRevision, ILogger<AgentProfileEditorController> logger,
    CustomizationAuthoringService? authoring = null, ArtifactCatalogue? catalogue = null, TimeProvider? time = null,
    QuestionWindowController? saveQuestions = null)
{
    private AgentProfileEditorView? window;
    private AgentProfileEditorWindow? adapter;
    private Func<Window>? getWorkbench;
    private Action<AgentProfileEditorView>? presentWorkbench;
    internal AgentProfileEditorView? View => window;
    internal void BindWorkbench(Func<Window> owner, Action<AgentProfileEditorView> present)
    { getWorkbench = owner; presentWorkbench = present; }
    private AgentProfileSaveReview? review;
    private CancellationTokenSource? lifetime;
    private Task active = Task.CompletedTask;
    private Task privacyCleanup = Task.CompletedTask;
    private Func<bool>? originalEligible;
    private RequestOrigin originalOrigin;
    private long capturedOwner;
    private long revision;
    private string baseline = string.Empty;
    private string? draftName;
    private OwnedAgentProfileSnapshot? originalSnapshot;
    private bool uncertain;
    private bool closing;
    private bool stopped;
    private bool decidingClose;
    private OwnedSkillQuestionContinuation? authoringQuestions;
    private bool spokenDraftSave;

#pragma warning disable VSTHRD003 // Exposes only the exact owned work for deterministic lifecycle observation.
    internal Task ActiveOperation => active;
#pragma warning restore VSTHRD003

    internal void Bind()
    {
        main.AgentProfileAuthoringRequested += Route;
        main.PrivacyClosureRequested += PrivacyClosed;
        main.PropertyChanged += MainChanged;
        if (catalogue is not null) { catalogue.Changed += CatalogueChanged; }
        main.BindAgentProfileAuthoringShutdown(ShutdownWithResult);
    }

    internal Task Add(string name, string description, RequestOrigin origin, Func<bool> eligible) =>
        Route(new(string.IsNullOrWhiteSpace(description) ? AgentProfileAuthoringAction.Create
            : AgentProfileAuthoringAction.DraftFromDescription, name) { Description = description }, origin, eligible);

    private bool Eligible() => !stopped && window is { IsNativePresented: true } && ownsHost()
        && capturedOwner == ownerRevision() && main.CanRevealPrivatePresentation
        && main.IsSkillReviewCallEligible && !main.IsResponseInteractionPending;
    private bool Dirty => window is { Source.IsReadOnly: false }
        && !string.Equals(window.Source.Text ?? string.Empty, baseline, StringComparison.Ordinal);

    private void Open()
    {
        if (window is not null)
        {
            if (presentWorkbench is not null) { presentWorkbench(window); }
            window.Activate();
            return;
        }
        if (stopped || !privacyCleanup.IsCompleted || !ownsHost() || !main.CaptureInstructionEditorEligibility()())
        { throw new InvalidOperationException("The current private owning host is unavailable or still retiring authoring work."); }
        capturedOwner = ownerRevision();
        lifetime = new();
#pragma warning disable MA0147 // Native button boundary; Start joins the owned operation and reports failures.
        if (getWorkbench is not null && presentWorkbench is not null)
        { window = new(getWorkbench(), Start, () => main.CanRevealPrivatePresentation && !stopped); }
        else
        {
            adapter = new(Start);
            window = adapter.View;
        }
#pragma warning restore MA0147
        window.Source.PropertyChanged += Edited;
        window.NameInput.PropertyChanged += Edited;
        window.DescriptionRequest.PropertyChanged += DescriptionEdited;
        window.Inventory.SelectionChanged += (_, _) => Retire();
        window.Closing += Closing;
        window.CloseRequested += (_, _) => CloseFromWindow();
        window.PresentationLost += (_, _) => Retire();
        if (presentWorkbench is not null) { presentWorkbench(window); }
        else { adapter!.Show(); }
    }

    private async Task Route(AgentProfileAuthoringCommand command, RequestOrigin origin, Func<bool> eligible)
    {
        try
        {
            if (!eligible()) { throw new InvalidOperationException("Original queued authoring input expired."); }
            if (command.IsDialogAnswer)
            {
                if (!Eligible()) { throw new InvalidOperationException("The private agent decision is no longer available."); }
                if (await main.AnswerAgentAuthoringDecision(command.Action, origin, eligible))
                { spokenDraftSave = command.Action == AgentProfileAuthoringAction.SaveDraft && origin == RequestOrigin.ActivatedVoice; }
                return;
            }
            Open();
            if (command.Action == AgentProfileAuthoringAction.CancelReview)
            { Retire(); window!.Status.Text = "Agent proposal and save review cancelled. No save was requested."; return; }
            if (!Eligible() || !active.IsCompleted || decidingClose)
            { throw new InvalidOperationException("Wait for the current owned authoring operation."); }
            active = Reported(() => RunCommand(command, origin, eligible));
            await JoinActive();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException) { Report(exception); }
    }

    private async Task RunCommand(AgentProfileAuthoringCommand command, RequestOrigin origin, Func<bool> eligible)
    {
        authoringQuestions = command.Questions;
        var opened = window!;
        if (command.Action is AgentProfileAuthoringAction.Create or AgentProfileAuthoringAction.DraftFromDescription)
        {
            var created = await CreateDraft(command.Argument, origin, eligible);
            if (created && command.Action == AgentProfileAuthoringAction.DraftFromDescription)
            {
                opened.DescriptionRequest.Text = command.Description;
                descriptionEligible = eligible;
                descriptionOrigin = origin;
                await Run("Ask", eligible);
            }
            return;
        }
        if (command.Action == AgentProfileAuthoringAction.Stage)
        {
            RequireDraft();
            if (!eligible() || originalEligible?.Invoke() != true)
            { throw new InvalidOperationException("Original source authority expired; no later input renews it."); }
            var original = originalEligible;
            originalEligible = () => original() && eligible();
            opened.Source.Text = command.Argument;
            return;
        }
        if (command.Action == AgentProfileAuthoringAction.Describe)
        {
            RequireDraft();
            opened.DescriptionRequest.Text = command.Argument;
            descriptionEligible = eligible;
            descriptionOrigin = origin;
            return;
        }
        if (command.Action == AgentProfileAuthoringAction.ReviewSave && originalSnapshot is not null)
        { throw new InvalidOperationException("Save as new cannot replace an existing original. Use native Review Save for this existing original."); }
        await Run(command.Action switch
        {
            AgentProfileAuthoringAction.Validate => "Validate",
            AgentProfileAuthoringAction.ReviewSave => "Review",
            AgentProfileAuthoringAction.List => "List",
            AgentProfileAuthoringAction.Inspect => "Inspect",
            AgentProfileAuthoringAction.CancelReview => "Cancel",
            AgentProfileAuthoringAction.Ask => "Ask",
            _ => "Open",
        }, eligible, command.Argument);
    }

    private void Edited(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextBox.TextProperty) { Retire(); }
    }
    private void Retire()
    {
        Interlocked.Increment(ref revision);
        proposalLifetime?.Cancel();
        Interlocked.Exchange(ref review, null)?.Dispose();
        var opened = window;
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { opened?.RetireReview(); }
        else { Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (ReferenceEquals(window, opened)) { opened?.RetireReview(); } }); }
    }
    private void MainChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.CallPolicyRevision) or nameof(MainViewModel.CanRevealPrivatePresentation))
        { Retire(); }
    }
    private void CatalogueChanged(object? sender, EventArgs args) => Retire();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native event boundary joins owned operations and reports all nonfatal failures.")]
    private async void Start(string action)
    {
        try
        {
            if (action is "Cancel")
            { Retire(); window!.Status.Text = "Agent proposal and save review cancelled. No save was requested."; return; }
            if (!active.IsCompleted || decidingClose)
            { window!.Status.Text = "Wait for the current agent operation to finish."; return; }
            var eligible = main.CaptureInstructionEditorEligibility();
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
            active = Reported(() => string.Equals(action, "Create", StringComparison.Ordinal)
                ? CreateDraft(window!.NameInput.Text ?? string.Empty, RequestOrigin.LocalUi, eligible) : Run(action, eligible));
            await JoinActive();
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException) { Report(exception); }
    }

    private async Task<bool> CreateDraft(string requestedName, RequestOrigin origin, Func<bool> eligible)
    {
        var opened = window!;
        var name = OwnedInstructionNames.WriteName(requestedName);
        if (!await Abandon(opened) || !ReferenceEquals(window, opened) || !Eligible() || !eligible()) { return false; }
        Retire();
        draftName = name;
        originalSnapshot = null;
        opened.NameInput.IsReadOnly = false;
        opened.NameInput.Text = name;
        originalOrigin = origin;
        originalEligible = eligible;
        proposalDestination = null;
        proposalEligible = null;
        opened.DescriptionRequest.Text = string.Empty;
        uncertain = false;
        baseline = string.Empty;
        opened.Source.IsReadOnly = false;
        opened.Source.Text = string.Empty;
        opened.Status.Text = "New temporary agent draft. Enter the complete v1 or v4 source, choose Validate, then review Save as new. Nothing has been saved or selected.";
        return true;
    }

    private void RequireDraft()
    {
        if (!Eligible() || window!.Source.IsReadOnly || draftName is null
            || !string.Equals(draftName, window.NameInput.Text, StringComparison.Ordinal)
            || originalEligible?.Invoke() != true || uncertain)
        { throw new InvalidOperationException("Create a new draft or explicitly edit the inspected existing original with current authority. An uncertain destination must be inspected; no retry is approved."); }
    }

    private async Task Run(string action, Func<bool> eligible, string? argument = null)
    {
        var opened = window ?? throw new InvalidOperationException("Authoring is closed.");
        var token = lifetime!.Token;
        var native = opened.CapturePresentation();
        bool Current() => Eligible() && eligible() && native() && ReferenceEquals(window, opened);
        if (!Current()) { throw new InvalidOperationException("Private original authoring admission changed."); }
        if (action is "Open") { return; }
        if (action is "Cancel") { Retire(); opened.Status.Text = "Save review cancelled. No save was requested."; return; }
        if (action is "List")
        {
            Retire();
            var names = await workflow.ListAsync(Current, token);
            if (!Current()) { return; }
            opened.Inventory.ItemsSource = names;
            opened.Inventory.SelectedIndex = -1;
            opened.Status.Text = "Only your saved original agents are listed. Inspect one, then choose Edit existing original to change it. None is selected to run.";
            return;
        }
        if (action is "Inspect" or "Reload")
        {
            var name = action is "Reload" ? originalSnapshot?.Destination.Name
                : string.IsNullOrEmpty(argument) ? opened.Inventory.SelectedItem as string : argument;
            if (name is null) { throw new InvalidOperationException("Select one owned original or provide its exact owned ID."); }
            if (!await Abandon(opened) || !Current()) { return; }
            Retire();
            var captured = revision;
            var saved = await workflow.ReadAsync(name, () => Current() && revision == captured, token)
                ?? throw new InvalidOperationException("The selected owned original is missing.");
            if (!Current() || revision != captured) { return; }
            draftName = null; originalEligible = null; uncertain = false;
            originalSnapshot = saved;
            proposalDestination = null; proposalEligible = null;
            opened.NameInput.Text = name;
            opened.NameInput.IsReadOnly = true;
            opened.Source.IsReadOnly = true;
            opened.Source.Text = baseline = saved.Document.Document.Text;
            opened.Status.Text = $"Opened the saved original read-only: {saved.Destination.DisplayPath}. It has not been selected, enabled or run.";
            return;
        }
        if (action is "Edit")
        {
            if (originalSnapshot is null || !opened.Source.IsReadOnly || uncertain)
            { throw new InvalidOperationException("Inspect the exact saved original before choosing Edit existing original."); }
            Retire();
            draftName = originalSnapshot.Destination.Name;
            originalOrigin = RequestOrigin.LocalUi;
            originalEligible = eligible;
            opened.Source.IsReadOnly = false;
            opened.Status.Text = "Your edits to this same saved original are kept in memory only. Choose Validate, then Review Save and confirm separately. This does not enable or run the agent.";
            return;
        }
        RequireDraft();
        if (action is "Ask")
        {
            await Propose(opened, Current, token); return;
        }
        if (action is "Validate")
        {
            Retire();
            _ = workflow.Validate(draftName!, opened.Source.Text ?? string.Empty);
            opened.Status.Text = "The complete agent source passed the format and allowed-limit checks. Nothing was saved, read from its references, enabled, selected or run.";
            return;
        }
        if (action is "Review")
        { await PrepareReview(opened, Current, token); return; }
        if (action is "Confirm" or "SpokenConfirm") { await Commit(opened, Current, token, action is "SpokenConfirm"); }
    }

    private async Task PrepareReview(AgentProfileEditorView opened, Func<bool> current, CancellationToken token)
    {
        Retire();
        var captured = Interlocked.Read(ref revision);
        bool Exact() => current() && originalEligible?.Invoke() == true && (proposalEligible?.Invoke() ?? true)
            && captured == Interlocked.Read(ref revision);
        var proposed = await (originalSnapshot is { } original
            ? workflow.ReviewUpdateAsync(original, opened.Source.Text ?? string.Empty, captured, originalOrigin, Exact, token)
            : workflow.ReviewAsync(draftName!, opened.Source.Text ?? string.Empty, captured, originalOrigin, Exact, token));
        if (proposalDestination is { } destination && proposed.Destination != destination)
        { proposed.Dispose(); throw new InvalidOperationException("The generated draft's reviewed destination changed. No new root or fallback is approved."); }
        if (!Exact()) { proposed.Dispose(); return; }
        review = proposed;
        opened.ShowReview(proposed);
        opened.Status.Text = "Review the complete original, proposed source and destination. Confirm separately here, or open the Save question. No file has been written.";
    }

    private async Task Commit(AgentProfileEditorView opened, Func<bool> current, CancellationToken token, bool spoken = false)
    {
        var pending = review ?? throw new InvalidOperationException("Review the complete exact source, base and destination first.");
        review = null;
        opened.Confirm.IsEnabled = false;
        opened.SpokenConfirm.IsEnabled = false;
        var completeReview = opened.Review.Text ?? string.Empty;
        var updating = pending.Original is not null;
        var label = updating ? "Save existing original" : "Save as new";
        try
        {
            var result = spoken ? await CommitSpoken(opened, pending, current, token)
                : await workflow.SaveAsync(pending, RequestOrigin.LocalUi,
                async admitted => await opened.Choose("Confirm " + label,
                    completeReview, [label, "Cancel"], admitted) == 0,
                current, token);
            if (!current()) { return; }
            if (result.State is not (AgentProfileWriteState.Saved or AgentProfileWriteState.Unchanged))
            {
                if (updating && result.State == AgentProfileWriteState.Conflict)
                { await RecoverConflict(opened, result.Snapshot, current, token); return; }
                opened.Status.Text = result.State == AgentProfileWriteState.Conflict
                    ? "A file already uses that destination. Choose a different new ID or cancel; it will not be overwritten."
                    : "Save cancelled. Your temporary draft is kept; no save was requested.";
                return;
            }
            var saved = result.Snapshot!;
            baseline = saved.Document.Document.Text;
            opened.Source.IsReadOnly = true;
            originalSnapshot = saved;
            opened.NameInput.IsReadOnly = true;
            draftName = null; originalEligible = null;
            opened.Inventory.ItemsSource = new[] { saved.Destination.Name };
            opened.Inventory.SelectedItem = null;
            opened.Status.Text = $"Saved the original: {saved.Destination.DisplayPath}. It is not enabled or selected to run. Use the saved-agent list to reopen it read-only.";
        }
        catch (AgentProfilePublicationUnconfirmedException) { uncertain = true; throw; }
        finally
        {
            pending.Dispose();
            if (review is null) { opened.RetireReview(); }
        }
    }

    private async Task RecoverConflict(AgentProfileEditorView opened, OwnedAgentProfileSnapshot? observed,
        Func<bool> current, CancellationToken token)
    {
        opened.RetireReview();
        var captured = Interlocked.Read(ref revision);
        bool Exact() => current() && originalEligible?.Invoke() == true && captured == Interlocked.Read(ref revision);
        var choice = await ChooseAuthoring(opened, "Existing original changed",
            "The original changed, was replaced or is missing. No update was saved. "
            + "Reload discards your draft only after the original is read successfully. Overwrite opens a new review "
            + "of the complete change against the version found; it does not save or approve it.\n\n"
            + $"DESTINATION\n{originalSnapshot!.Destination.DisplayPath}\n\nOBSERVED SOURCE\n"
            + (observed?.Document.Document.Text ?? "(missing; recreation is not approved)")
            + $"\n\nRETAINED KORA DRAFT\n{opened.Source.Text}",
            ["Reload from disk (abandon draft)", "Overwrite with Kora changes", "Cancel (keep draft)"],
            Exact, originalOrigin, originalSnapshot.Destination,
            [new(AgentProfileAuthoringAction.ReloadOriginal, "agent author reload original",
                "Reload the original from disk. The unsaved draft is abandoned only after a successful read.", 0),
             new(AgentProfileAuthoringAction.OverwriteOriginal, "agent author overwrite original",
                "Prepare a new save review against the changed original. Nothing is overwritten now; saving still needs its exact review and confirmation.", 1),
             new(AgentProfileAuthoringAction.KeepDraft, "agent author keep draft",
                "Keep the draft and cancel conflict recovery. Nothing is overwritten.", 2)], token);
        if (!Exact()) { throw new InvalidOperationException("The conflict decision expired. Draft retained."); }
        if (choice == 0)
        { await Run("Reload", current); return; }
        if (choice == 1)
        {
            if (observed is null || observed.Destination != originalSnapshot.Destination)
            { throw new InvalidOperationException("The same existing owned original is unavailable. No recreation or new destination is approved."); }
            originalSnapshot = observed;
            await PrepareReview(opened, current, token);
            return;
        }
        opened.Status.Text = "Conflict review cancelled. Your temporary draft is kept. Nothing was overwritten, retried or copied.";
    }

    private async Task<bool> Abandon(AgentProfileEditorView opened)
    {
        if (!Dirty) { return true; }
        spokenDraftSave = false;
        var destination = originalSnapshot?.Destination ?? await workflow.PrepareNewAsync(draftName!,
            originalEligible ?? main.CaptureInstructionEditorEligibility(), lifetime!.Token);
        var choice = await ChooseAuthoring(opened, "Unsaved agent draft", "Save, discard, or keep the current volatile draft?",
            ["Save", "Discard", "Cancel"], originalEligible ?? main.CaptureInstructionEditorEligibility(),
            originalOrigin, destination,
            [new(AgentProfileAuthoringAction.SaveDraft, "agent author save draft", "Prepare a save review. Saving still needs the exact Save agent question.", 0),
             new(AgentProfileAuthoringAction.DiscardDraft, "agent author discard draft", "Discard the unsaved draft. Nothing is saved.", 1),
             new(AgentProfileAuthoringAction.KeepDraft, "agent author keep draft", "Keep the unsaved draft and cancel this operation.", 2)], lifetime!.Token);
        if (choice == 1) { return true; }
        if (choice != 0) { return false; }
        RequireDraft();
        await SaveOnClose(opened, originalEligible!, spokenDraftSave);
        return !Dirty && !uncertain;
    }

    private void Closing(object? sender, WindowClosingEventArgs args)
    {
        if (closing || args.Cancel) { return; }
        args.Cancel = true;
        CloseFromWindow(closeOwner: window?.Owner is ResponseWindow);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native window event boundary; joins owned work and reports failures.")]
    private async void CloseFromWindow(bool closeOwner = false)
    {
        var owner = closeOwner ? window?.Owner : null;
        try
        {
            if (await PrepareClose())
            {
                Clear();
                if (owner?.IsVisible == true) { owner.Close(); }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException) { Report(exception); }
    }

    private async Task<bool> PrepareClose()
    {
        if (decidingClose) { return false; }
        decidingClose = true;
        try
        {
            await JoinActive();
#pragma warning disable VSTHRD003 // Join the exact cleanup retained after privacy cancellation.
            await privacyCleanup;
#pragma warning restore VSTHRD003
            if (window is not { } opened || !Dirty) { return true; }
            if (!opened.IsNativePresented && presentWorkbench is not null) { presentWorkbench(opened); }
            var choice = await opened.Choose("Unsaved agent draft", "Save, discard, or cancel closing/shutdown?",
                ["Save", "Discard", "Cancel"], lifetime!.Token);
            if (choice == 1) { return true; }
            if (choice != 0) { return false; }
            var eligible = main.CaptureInstructionEditorEligibility();
            RequireDraft();
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
            active = Reported(() => SaveOnClose(opened, eligible));
            await JoinActive();
            return !Dirty && !uncertain;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException) { Report(exception); return false; }
        finally { decidingClose = false; }
    }
    private async Task SaveOnClose(AgentProfileEditorView opened, Func<bool> eligible, bool spoken = false)
    {
        await PrepareReview(opened, eligible, lifetime!.Token);
        if (review is not null)
        {
            using var handover = spoken ? main.OpenAgentAuthoringSaveHandover(authoringQuestions) : null;
            await Commit(opened, eligible, lifetime.Token, spoken);
        }
    }

    private Task<int> ChooseAuthoring(AgentProfileEditorView opened, string title, string message, string[] choices,
        Func<bool> current, RequestOrigin origin, OwnedAgentProfileDestination destination,
        AgentProfileAuthoringCommand.DialogChoice[] answers, CancellationToken token)
    {
        var captured = Interlocked.Read(ref revision);
        var presentation = opened.CapturePresentation();
        var expires = (time ?? TimeProvider.System).GetUtcNow().AddMinutes(2);
        bool Exact() => current() && Eligible() && presentation() && ReferenceEquals(window, opened)
            && captured == Interlocked.Read(ref revision) && (time ?? TimeProvider.System).GetUtcNow() < expires;
        var name = draftName ?? originalSnapshot?.Destination.Name ?? opened.NameInput.Text ?? string.Empty;
        var folder = Path.GetFileName(Path.GetDirectoryName(destination.DisplayPath));
        if (string.IsNullOrEmpty(folder)) { throw new InvalidOperationException("The exact agent destination folder is unavailable."); }
        return opened.Choose(title, message, choices, token, choose =>
            main.BindAgentAuthoringDecision(new(title, name, folder, answers, Exact, choose, token),
                origin, authoringQuestions));
    }
    private async Task<bool> ShutdownWithResult()
    {
        if (!await PrepareClose()) { return false; }
        stopped = true;
        Clear();
        main.AgentProfileAuthoringRequested -= Route;
        main.PrivacyClosureRequested -= PrivacyClosed;
        main.PropertyChanged -= MainChanged;
        if (catalogue is not null) { catalogue.Changed -= CatalogueChanged; }
        main.BindAgentProfileAuthoringShutdown(null);
        return true;
    }

    private void PrivacyClosed(object? sender, EventArgs args)
    {
        lifetime?.Cancel();
        privacyCleanup = Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(RetireAfterWork);
    }
    private async Task RetireAfterWork()
    {
        Retire();
        window?.ClearPrivateText();
        try { await JoinActive(); }
        catch (Exception exception) when (exception is not OutOfMemoryException) { Report(exception); }
        Clear();
    }
    private async Task JoinActive()
    {
#pragma warning disable VSTHRD003 // Await this controller's exact operation, including cancellation-ignoring I/O.
        await active;
#pragma warning restore VSTHRD003
    }
    private async Task Reported(Func<Task> operation)
    {
        try { await operation(); }
        catch (Exception exception) when (exception is not OutOfMemoryException) { Report(exception); }
    }
    private void Clear()
    {
        Retire();
        lifetime?.Cancel();
        closing = true;
        window?.ClearPrivateText();
        window?.Close();
        closing = false;
        window = null;
        adapter = null;
        lifetime?.Dispose(); lifetime = null;
        originalEligible = null; draftName = null; originalSnapshot = null; baseline = string.Empty;
        descriptionEligible = null; proposalDestination = null; proposalEligible = null;
    }
    private void Report(Exception exception)
    {
        AuthoringFailed(logger, exception.GetType().Name);
        var message = exception is AgentProfilePublicationUnconfirmedException
            ? $"The agent may have been saved, but {AssistantNameDisplay.Current.Name} could not confirm it. Inspect the saved original before another save."
            : "The agent was not saved. Your draft is kept where possible. Inspect it before starting a new Save review.";
        if (window is { } opened && main.CanRevealPrivatePresentation)
        {
            opened.Status.Text = "The requested operation failed or could not be confirmed. The cause is unknown. Inspect the affected item and any attempted destination before another request; completion or undo is not confirmed.";
        }
        main.ReportHostInteractionFailure("Agent profile", message);
    }
}
