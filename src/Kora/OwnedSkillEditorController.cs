using System.ComponentModel;
using Avalonia.Controls;
using Kora.Application.Skills;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;
using Kora.Core.Skills;
using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class OwnedSkillEditorController(
    MainViewModel main, OwnedSkillSaveWorkflow workflow, OwnedSkillControlAdmission admission,
    Func<bool> ownsHost, Func<long> ownershipRevision, ILogger<OwnedSkillEditorController> logger,
    OwnedSkillInvocationController? invocation = null, OwnedSkillGuidanceRefinementService? refinement = null,
    ObservationWorkflowController? observations = null, OwnedSkillRenameWorkflow? renames = null,
    OwnedSkillDeletionWorkflow? deletion = null,
    OwnedSkillFixtureWorkflow? fixtures = null) : IAsyncDisposable
{
    private OwnedSkillEditorView? window;
    private OwnedSkillEditorWindow? adapter;
    private Func<Window>? getWorkbench;
    private Action<OwnedSkillEditorView>? presentWorkbench;
    private Func<bool>? operationPresentation;
    internal OwnedSkillEditorView? View => window;
    internal void BindWorkbench(Func<Window> ownerWindow, Action<OwnedSkillEditorView> present)
    { getWorkbench = ownerWindow; presentWorkbench = present; }
    private OwnedSkillAuthoringAuthority? original;
    private CancellationTokenSource? lifetime;
    private Task work = Task.CompletedTask;
    private long generation;
    private long owner;
    private bool dirty;
    private bool closing;
    private bool uncertain;
    private bool busy;
    private OwnedDeclarativeSkillDocument? validated;

#pragma warning disable VSTHRD003 // Retain the actual controller-owned operation through native cancellation and terminal completion.
    internal Task ActiveOperation => work;
#pragma warning restore VSTHRD003

    internal void Bind()
    {
        main.BindOwnedSkillAuthoring(Handle, PrepareClose);
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.PropertyChanged += OnMainChanged;
    }

    private void OnMainChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.CallPolicyRevision) or nameof(MainViewModel.IsPrivacyPresentationHeld))
        { Retire(); }
    }

    private void OnPrivacyClosed(object? sender, EventArgs args)
    {
        Retire();
        window?.Hide();
    }

    private void Retire()
    {
        original?.Retire();
        generatedBase = null;
        lifetime?.Cancel();
        CancelRefinement();
        CancelFixture();
        invocation?.Retire();
        window?.RetireReview();
    }

    private bool OriginalEligible() => ownsHost() && owner == ownershipRevision() && original?.IsCurrent() == true
        && lifetime?.IsCancellationRequested == false;
    private bool Eligible() => OriginalEligible() && operationPresentation?.Invoke() != false;

    private void PresentationLost(object? sender, EventArgs args)
    {
        Interlocked.Increment(ref generation);
        validated = null;
        CancelRefinement();
        CancelFixture();
        invocation?.RetirePendingPresentation();
        window?.RetireReview();
    }

    private async Task Handle(OwnedSkillAuthoringCommand command, OwnedSkillAuthoringAuthority authority)
    {
        if (command.IsConfirmation)
        {
            if (confirmingSpokenReview)
            { main.ReportHostInteractionFailure("The current skill readback is still playing. Wait for it to finish before confirming again."); return; }
            confirmingSpokenReview = true;
            spokenConfirmation = ConfirmSpokenReview(command, authority);
#pragma warning disable VSTHRD003 // Join the exact readback and confirmation without replacing the original mutation operation.
            await spokenConfirmation;
#pragma warning restore VSTHRD003
            return;
        }
        if (command.Operation is "start-test")
        {
            await StartFixtureReview(authority);
            return;
        }
        if (command.Operation is "workflow")
        {
            if (observations is null) { throw new InvalidOperationException("Native observation workflows are unavailable in this host."); }
            await observations.Handle(command.Literal!, authority);
            return;
        }
        if (command.Operation is "cancel-refinement" or "cancel-test")
        {
            if (command.Operation is "cancel-test") { CancelFixture(); }
            else { CancelRefinement(); }
#pragma warning disable VSTHRD003 // Keep the owned model operation until its actual resources terminate.
            await work;
#pragma warning restore VSTHRD003
            return;
        }
        if (command.Operation is "cancel")
        {
            Retire();
#pragma warning disable VSTHRD003 // Join the one owned operation after retiring authority, even if I/O ignores cancellation.
            await work;
#pragma warning restore VSTHRD003
            if (invocation is not null) { await invocation.CloseAndWait(); }
            return;
        }
        if (command.Operation is "close-use")
        {
            if (invocation is null) { throw new InvalidOperationException("Owned skill invocation is unavailable in this host."); }
            await invocation.CloseAndWait();
#pragma warning disable VSTHRD003 // Join the editor command as well as its underlying use without retiring the draft.
            await work;
#pragma warning restore VSTHRD003
            return;
        }
        if (busy) { main.ReportHostInteractionFailure("The skill editor is still busy. Wait for it to finish or cancel, then try again."); return; }
        if (window is null)
        {
            owner = ownershipRevision();
            original = authority;
            lifetime = new();
            void RunAction(string action) => Start(action is "create"
                ? new(action, window?.IdInput.Text, window?.VersionInput.Text)
                : action is "apply-component" ? new("reference", Literal: window?.ComponentBody.Text, InputName: window?.ComponentPath.Text)
                : action is "remove-component" ? new("remove-reference", InputName: window?.ComponentPath.Text)
                : new(action), new(RequestOrigin.LocalUi, OriginalEligible));
            if (getWorkbench is not null && presentWorkbench is not null)
            {
                window = new(getWorkbench(), RunAction, Eligible,
                    () => main.CanRevealPrivatePresentation && ownsHost() && owner == ownershipRevision());
            }
            else
            {
                adapter = new(RunAction, Eligible);
                window = adapter.View;
            }
            window.DraftChanged += () =>
            {
                Interlocked.Increment(ref generation);
                dirty = true;
                validated = null;
                generatedBase = null;
                CancelRefinement();
                CancelFixture();
                invocation?.Retire();
                window?.RetireReview();
            };
            window.BindConfirmation = BindConfirmation;
#pragma warning disable VSTHRD003 // The review joins its controller-owned readback/choice before releasing the mutation.
            window.ConfirmationOperation = () => spokenConfirmation;
#pragma warning restore VSTHRD003
            window.RenameTargetChanged += () => Interlocked.Increment(ref generation);
            window.CritiqueChanged += () =>
            {
                CancelRefinement();
                CancelFixture();
                var captured = main.CaptureInstructionRefinementEligibility();
                critiqueAuthority = new(RequestOrigin.LocalUi, () => Eligible() && captured());
            };
            window.FixtureChanged += () =>
            {
                Interlocked.Increment(ref fixtureInputGeneration);
                CancelFixture();
                var captured = main.CaptureOwnedSkillFixtureEligibility();
                fixtureAuthority = new(RequestOrigin.LocalUi, () => Eligible() && captured());
            };
            window.Saved.SelectionChanged += (_, _) => CancelFixture();
            window.Closing += OnClosing;
            window.CloseRequested += (_, _) => RequestClose();
            window.PresentationLost += PresentationLost;
            if (presentWorkbench is not null)
            {
                window.PresentRequested += () => presentWorkbench(window);
                presentWorkbench(window);
            }
            else { adapter!.Show(); }
        }
        if (!Eligible() || !authority.IsCurrent())
        {
            var capture = main.CaptureDefinitionObservationEligibility();
            var capturedOwner = ownershipRevision();
            if (window.ShowForPrivateRecovery(() => authority.IsCurrent() && ownsHost() && capture()
                && capturedOwner == ownershipRevision()))
            { window.Report("This skill draft is out of date and can't be saved. Close it and start again."); }
            main.ReportHostInteractionFailure("This skill draft is out of date and can't be saved. Close it and start again.");
            return;
        }
        if (presentWorkbench is not null) { presentWorkbench(window); }
        else { adapter!.Show(); }
        window.Activate();
        Start(command, authority);
#pragma warning disable VSTHRD003 // Join the controller-owned command, including cancellation-ignoring publication.
        await work;
#pragma warning restore VSTHRD003
    }

    private void Start(OwnedSkillAuthoringCommand command, OwnedSkillAuthoringAuthority authority)
    {
        if (command.Operation is "cancel-refinement") { CancelRefinement(); return; }
        if (command.Operation is "cancel-test")
        { CancelFixture(); window?.Report("SIMULATED cancellation requested. Ownership is retained until actual model work joins."); return; }
        if (command.Operation is "cancel") { Retire(); return; }
        if (busy) { window?.Report("Wait for owned skill I/O to terminate; the draft remains owned."); return; }
        work = Run(command, authority);
    }

    private async Task Run(OwnedSkillAuthoringCommand command, OwnedSkillAuthoringAuthority authority)
    {
        if (window is not { } opened || lifetime is null) { return; }
        operationPresentation = opened.CapturePresentation();
        confirmationInput = authority;
        busy = true;
        try
        {
            if (!Eligible() || !authority.IsCurrent()) { throw new InvalidOperationException("Original authoring authority expired."); }
            switch (command.Operation)
            {
                case "rename":
                case "recover-rename":
                    await Rename(command, authority);
                    break;
                case "editor": break;
                case "create":
                    if (!await DiscardOrSave(authority)) { return; }
                    ResetDraft(opened);
                    opened.IdInput.Text = command.Id ?? "";
                    opened.VersionInput.Text = command.Version ?? "1.0.0";
                    opened.NameInput.Text = "";
                    opened.DescriptionInput.Text = "";
                    opened.Guidance.Text = "";
                    opened.McpServer.Text = "";
                    opened.McpSourceRevision.Text = "";
                    opened.McpTool.Text = "";
                    opened.McpSchemaDigest.Text = "";
                    opened.Tool.SelectedIndex = 0;
                    opened.InputFormat.SelectedIndex = 0;
                    opened.Critique.Text = "";
                    opened.Purpose.Text = "";
                    opened.ExpectedInput.Text = "";
                    opened.ExpectedOutput.Text = "";
                    dirty = false;
                    uncertain = false;
                    opened.Report("New volatile declarative draft. Supply metadata, exact host capability selection and literal guidance, then Validate.");
                    break;
                case "generate-request":
                    if (!await DiscardOrSave(authority)) { return; }
                    PrepareInitial(opened, command.Literal!, authority);
                    break;
                case "expected-input": opened.ExpectedInput.Text = command.Literal; break;
                case "expected-output": opened.ExpectedOutput.Text = command.Literal; break;
                case "generate": await ProposeGuidance(opened, authority, GuidanceOperation.Generate, lifetime.Token); break;
                case "name": opened.NameInput.Text = command.Literal; break;
                case "description": opened.DescriptionInput.Text = command.Literal; break;
                case "guidance": opened.Guidance.Text = command.Literal; break;
                case "reference": opened.ApplyComponent(command.InputName!, command.Literal!); break;
                case "remove-reference": opened.RemoveComponent(command.InputName!); break;
                case "package-format": opened.InputFormat.SelectedIndex = 2; break;
                case "critique":
                    CancelRefinement();
                    opened.Critique.Text = command.Literal;
                    critiqueAuthority = authority;
                    break;
                case "refine": await ProposeGuidance(opened, authority, GuidanceOperation.Refine, lifetime.Token); break;
                case "fixture":
                    CancelFixture();
                    opened.Fixture.Text = command.Literal;
                    fixtureAuthority = authority;
                    break;
                case "test": await TestFixture(opened, authority, lifetime.Token); break;
                case "inputs":
                    opened.InputFormat.SelectedIndex = command.Literal switch
                    {
                        "none" => 0,
                        "required-literal" => 1,
                        _ => throw new InvalidOperationException("Select literal guidance or required literal inputs."),
                    };
                    break;
                case "tool":
                    opened.Tool.SelectedIndex = command.Literal switch
                    {
                        "web-page-get" => 1,
                        "read-only-mcp" => 2,
                        "none" => 0,
                        _ => throw new InvalidOperationException("Select only no tools or host WebPageGet."),
                    };
                    break;
                case "mcp-server" when invocation?.IsMcpOpen != true:
                    opened.McpServer.Text = command.Literal;
                    break;
                case "mcp-source-revision":
                    opened.McpSourceRevision.Text = command.Literal;
                    break;
                case "mcp-tool":
                    opened.McpTool.Text = command.Literal;
                    break;
                case "mcp-schema-digest":
                    opened.McpSchemaDigest.Text = command.Literal;
                    break;
                case "validate":
                    if (initialAuthority is not null && pendingRefinement is null)
                    { throw new InvalidOperationException("Generate and review the complete initial proposal before validation. Nothing saved."); }
                    validated = pendingRefinement is { } proposal
                        ? proposal.IsCurrent() ? proposal.Proposed : throw new InvalidOperationException("The refinement expired. Generate and review again.")
                        : opened.Document();
                    opened.Report("The complete native package passed the format and allowed-limit checks" + (pendingRefinement is null ? "" : " using the reviewed guidance proposal")
                        + (validated.Tool == OwnedSkillToolSelection.ReadOnlyMcp ? ". Its declared capability is read-only MCP; the authoring model has no tools" : "")
                        + ". Nothing was saved or enabled. No tool permission or skill run is approved.");
                    break;
                case "save": await Save(authority); break;
                case "delete":
                    if (deletion is null) { throw new InvalidOperationException("Owned skill source deletion is unavailable in this host."); }
                    if (uncertain) { throw new InvalidOperationException("A source mutation is unconfirmed. Inspect/recover the exact inventory; do not retry deletion."); }
                    var deletionSelection = opened.Saved.SelectedItem as OwnedDeclarativeSkillSnapshot;
                    var deletionId = command.Id ?? deletionSelection?.Document.Id;
                    var deletionVersion = command.Version ?? deletionSelection?.Document.Version;
                    if (deletionId is null || deletionVersion is null)
                    { throw new InvalidOperationException("Select one exact saved owned ID/version before Delete."); }
                    if (!await DiscardOrSave(authority)) { return; }
                    var deletionDraft = Interlocked.Read(ref generation);
                    bool ExactDeletion() => Eligible() && authority.IsCurrent() && deletionDraft == Interlocked.Read(ref generation)
                        && ReferenceEquals(opened.Saved.SelectedItem, deletionSelection);
                    if (await deletion.Delete(deletionId, deletionVersion, authority, ExactDeletion, opened, lifetime.Token))
                    {
                        opened.Saved.ItemsSource = null;
                        if (string.Equals(source?.Document.Id, deletionId, StringComparison.Ordinal)
                            && string.Equals(source?.Document.Version, deletionVersion, StringComparison.Ordinal))
                        {
                            // Retained text must keep its deleted-source binding until explicit Create/Reopen.
                            validated = null;
                            CancelRefinement();
                        }
                        opened.Report("The exact two-file owned source was deleted and its absence checked. Choose List again. The kept text still belongs to the deleted source; choose Create a new draft or explicitly Reopen before model use. Future use needs the exact source to exist. Already accepted fixed tasks and separate grants and history are unchanged.");
                    }
                    break;
                case "list":
                    var rows = await workflow.List(original!, lifetime.Token);
                    var pendingRenames = renames is null ? [] : await renames.Pending(authority, lifetime.Token);
                    if (Eligible() && authority.IsCurrent())
                    {
                        opened.Saved.ItemsSource = rows;
                        opened.PendingRenames.ItemsSource = pendingRenames;
                        opened.Report("These are saved, fixed, inactive versions. Choose Reopen, Use or Rename; listing them does not enable or run anything. "
                            + $"Pending renames needing a separate recovery review: {pendingRenames.Count}.");
                    }
                    break;
                case "use":
                    var selection = opened.Saved.SelectedItem as OwnedDeclarativeSkillSnapshot;
                    var useId = command.Id ?? selection?.Document.Id;
                    var useVersion = command.Version ?? selection?.Document.Version;
                    if (useId is null || useVersion is null)
                    { throw new InvalidOperationException("Select an exact saved ID/version before Use."); }
                    if (invocation is null) { throw new InvalidOperationException("Owned skill invocation is unavailable in this host."); }
                    await invocation.Handle(new("use", useId, useVersion), authority, OriginalEligible);
                    break;
                case "enable":
                case "read-references":
                case "targets":
                case "next-targets":
                case "target":
                case "request":
                case "input":
                case "url":
                case "mcp-options":
                case "mcp-server":
                case "mcp-account":
                case "mcp-arguments":
                case "review-tool":
                case "review-use":
                case "invoke":
                    if (invocation is null) { throw new InvalidOperationException("Owned skill invocation is unavailable in this host."); }
                    await invocation.Handle(command, authority, OriginalEligible);
                    break;
                case "reopen":
                    var selected = opened.Saved.SelectedItem as OwnedDeclarativeSkillSnapshot;
                    var id = command.Id ?? selected?.Document.Id;
                    var version = command.Version ?? selected?.Document.Version;
                    if (id is null || version is null) { throw new InvalidOperationException("Select an exact saved version before reopening."); }
                    if (!await DiscardOrSave(authority)) { return; }
                    var reopenGeneration = Interlocked.Read(ref generation);
                    void RequireUnchangedReopenDraft()
                    {
                        if (reopenGeneration != Interlocked.Read(ref generation))
                        { throw new InvalidOperationException("The draft changed while reopening. Your edits were kept; save or explicitly discard them before reopening again."); }
                    }
                    var saved = await workflow.Read(id, version, original!, lifetime.Token, OwnedSkillReadScope.PrimaryDeclaration)
                        ?? throw new InvalidDataException("The exact saved skill version is absent.");
                    RequireUnchangedReopenDraft();
                    if (!Eligible() || !authority.IsCurrent()) { return; }
                    if (saved.Document.ObservationWorkflow is not null)
                    { throw new InvalidOperationException("Use the separate owned skill workflow editor for this declarative observation source; its steps cannot become literal guidance."); }
                    if (!saved.Document.IsComplete)
                    {
                        var readComponents = await opened.ConfirmComponentRead(saved, lifetime.Token);
                        RequireUnchangedReopenDraft();
                        if (!readComponents || !Eligible() || !authority.IsCurrent()) { return; }
                        var complete = await workflow.Read(id, version, original!, lifetime.Token, expectedPrimary: saved)
                            ?? throw new InvalidDataException("The exact declared package is missing.");
                        if (!saved.IsSamePrimary(complete)) { throw new InvalidDataException("The reviewed component declaration changed; reopen again."); }
                        saved = complete;
                    }
                    RequireUnchangedReopenDraft();
                    if (!Eligible() || !authority.IsCurrent()) { return; }
                    ShowSaved(opened, saved);
                    break;
                default: throw new InvalidOperationException(OwnedSkillAuthoringCommand.Syntax);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (exception is OwnedSkillPublicationUnconfirmedException or OwnedSkillRenameUnconfirmedException
                or OwnedSkillDeletionUnconfirmedException) { uncertain = true; }
            AuthoringFailed(logger, exception.GetType().Name);
            opened.Report(exception is OwnedSkillRenameUnconfirmedException
                ? exception.Message
                : exception is OwnedSkillDeletionUnconfirmedException
                ? "Deletion may have happened. Do not retry or recreate the source. Inspect the remaining saved versions and audit; deletion, undo and task cancellation are not confirmed."
                : exception is OwnedSkillPublicationUnconfirmedException
                ? "The package may have been saved. Do not repeat Save. Use List and Reopen for the same ID and version to inspect it; undo and invocation are not confirmed."
                : exception is OperationCanceledException ? "Cancelled. File access has finished; no save is confirmed."
                : "Skill authoring failed. The cause is unknown. Inspect the draft and any saved version before another save.");
        }
        finally { busy = false; operationPresentation = null; confirmationInput = null; }
    }

    private async Task<bool> Save(OwnedSkillAuthoringAuthority authority)
    {
        if (window is not { } opened || lifetime is null || original is null) { return false; }
        if (uncertain) { throw new InvalidOperationException("Publication is uncertain. Reopen the exact saved version; do not retry."); }
        var document = validated ?? throw new InvalidOperationException("Validate this exact draft before Save.");
        var exact = Interlocked.Read(ref generation);
        bool Current() => Eligible() && authority.IsCurrent() && exact == Interlocked.Read(ref generation)
            && ReferenceEquals(validated, document);
        var savedSource = source;
        var saved = pendingRefinement is { } proposal
            ? await refinement!.Save(proposal, authority, opened, Current, lifetime.Token)
            : await workflow.Save(document, authority, Current, opened, lifetime.Token, expectedSource: savedSource);
        if (saved is null)
        {
            opened.Report("Save was not confirmed or its input/draft authority expired. Draft retained; nothing was saved or enabled.");
            return false;
        }
        if (!Current())
        { throw new OwnedSkillPublicationUnconfirmedException(new InvalidOperationException("Save authority expired before editor adoption.")); }
        ShowSaved(opened, saved);
        opened.Report("Every exact declared file durably read back. Saved inactive/unselected; nothing invoked. List and select Use for separate exact-version review.");
        return true;
    }

    private void ResetDraft(OwnedSkillEditorView opened)
    {
        CancelRefinement();
        CancelFixture();
        opened.Fixture.Text = "";
        fixtureAuthority = null;
        source = null;
        initialAuthority = null;
        generatedBase = null;
        validated = null;
        opened.LoadComponents(null);
    }

    private void ShowSaved(OwnedSkillEditorView opened, OwnedDeclarativeSkillSnapshot saved)
    {
        CancelRefinement();
        source = saved;
        initialAuthority = null;
        generatedBase = null;
        opened.IdInput.Text = saved.Document.Id;
        opened.VersionInput.Text = saved.Document.Version;
        opened.NameInput.Text = saved.Document.Name;
        opened.DescriptionInput.Text = saved.Document.Description;
        opened.Guidance.Text = saved.Document.Guidance;
        opened.Tool.SelectedIndex = saved.Document.Tool switch
        {
            OwnedSkillToolSelection.WebPageGet => 1,
            OwnedSkillToolSelection.ReadOnlyMcp => 2,
            _ => 0,
        };
        opened.McpServer.Text = saved.Document.McpReference?.ServerId ?? "";
        opened.McpSourceRevision.Text = saved.Document.McpReference?.SourceRevision ?? "";
        opened.McpTool.Text = saved.Document.McpReference?.ToolName ?? "";
        opened.McpSchemaDigest.Text = saved.Document.McpReference?.SchemaDigest ?? "";
        opened.InputFormat.SelectedIndex = saved.Document.ReferenceDeclaration is not null ? 2 : saved.Document.InputTemplate is null ? 0 : 1;
        opened.LoadComponents(saved);
        opened.Critique.Text = "";
        opened.Fixture.Text = "";
        fixtureAuthority = null;
        validated = null;
        dirty = false;
        uncertain = false;
        opened.Report("Exact saved version reopened. It remains inactive; Use requires separate review and enablement. Existing versions cannot be changed; Create a fresh ID/version.");
    }

    private async Task<bool> DiscardOrSave(OwnedSkillAuthoringAuthority authority)
    {
        if (!dirty || window is null || lifetime is null) { return true; }
        var capture = main.CaptureDefinitionObservationEligibility();
        var capturedOwner = ownershipRevision();
        bool PrivateEligible() => ownsHost() && capture() && ownershipRevision() == capturedOwner;
        if (!window.IsNativePresented && !window.ShowForPrivateRecovery(PrivateEligible)) { return false; }
        var choice = await window.DirtyChoice(Eligible() && authority.IsCurrent(),
            PrivateEligible, CancellationToken.None);
        if (!authority.IsCurrent())
        {
            window.Report("Original authoring input authority expired. Draft retained; no continuation was admitted.");
            return false;
        }
        if (choice == 1) { dirty = false; return true; }
        return choice == 0 && await Save(authority);
    }

    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (closing || args.Cancel) { return; }
        args.Cancel = true;
        RequestClose(closeOwner: window?.Owner is ResponseWindow);
    }

    private void RequestClose(bool closeOwner = false)
    {
        if (busy) { Retire(); return; }
        work = CloseWindow(closeOwner ? window?.Owner : null);
    }

    private async Task CloseWindow(Window? ownerWindow)
    {
        try
        {
            if (!await PrepareClose()) { return; }
            if (ownerWindow?.IsVisible == true) { ownerWindow.Close(); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { AuthoringFailed(logger, exception.GetType().Name); window?.Report("The requested operation failed or could not be confirmed. The cause is unknown. Inspect the affected item and any attempted destination before another request; completion or undo is not confirmed."); }
    }

    internal async Task<bool> PrepareClose()
    {
        var authority = new OwnedSkillAuthoringAuthority(RequestOrigin.LocalUi, main.CaptureInstructionEditorEligibility());
        if (observations is not null && !await observations.PrepareClose()) { return false; }
        if (invocation is not null) { await invocation.CloseAndWait(); }
        if (window is null) { return true; }
        if (busy)
        {
            Retire();
#pragma warning disable VSTHRD003 // Cancellation closes authority immediately; ownership persists until actual I/O terminates.
            await work;
#pragma warning restore VSTHRD003
        }
        if (!await DiscardOrSave(authority)) { return false; }
        Retire();
        closing = true;
        window.Close();
        window = null;
        adapter = null;
        original = null;
        lifetime?.Dispose();
        lifetime = null;
        closing = false;
        return true;
    }

#pragma warning disable VSTHRD100 // Framework exit event boundary; failures are explicitly reported without escaping the event.
    internal async void OnHostExit(object? sender, Avalonia.Controls.ApplicationLifetimes.ControlledApplicationLifetimeExitEventArgs args)
    {
        try { await DisposeAsync(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { AuthoringFailed(logger, exception.GetType().Name); }
    }
#pragma warning restore VSTHRD100

    public async ValueTask DisposeAsync()
    {
        Retire();
#pragma warning disable VSTHRD003 // Application exit retains resource ownership until the actual operation terminates.
        await work;
#pragma warning restore VSTHRD003
        closing = true;
        window?.Dispose();
        window = null;
        adapter = null;
        main.PrivacyClosureRequested -= OnPrivacyClosed;
        main.PropertyChanged -= OnMainChanged;
        main.BindOwnedSkillAuthoring(null, null);
        if (invocation is not null) { await invocation.DisposeAsync(); }
        if (observations is not null) { await observations.DisposeAsync(); }
        await admission.DisposeAsync();
        lifetime?.Dispose();
        lifetime = null;
    }
}
