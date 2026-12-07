using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Kora.Application.Hosting;
using Kora.Application.Skills;
using Kora.Application.ViewModels;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class NamedSkillInvocationController(
    MainViewModel main, NamedSkillCatalogue catalogue, OwnedSkillInvocationWorkflow owned,
    SharedSkillInvocationWorkflow shared, Func<bool> ownsHost, Func<long> ownershipRevision,
    ILogger<NamedSkillInvocationController> logger, QuestionWindowController? questions = null) : IAsyncDisposable
{
    private NamedSkillInvocationView? window;
    private NamedSkillInvocationWindow? adapter;
    private Func<Window>? getWorkbench;
    private Action<NamedSkillInvocationView>? presentWorkbench;
    private Func<bool>? operationPresentation;
    private bool invoking;
    internal NamedSkillInvocationView? View => window;
    internal void BindWorkbench(Func<Window> ownerWindow, Action<NamedSkillInvocationView> present)
    { getWorkbench = ownerWindow; presentWorkbench = present; }
    private NamedSkillCandidates? candidates;
    private NamedSkillChoice? choice;
    private OwnedSkillAuthoringAuthority? original;
    private OwnedSkillUseReview? ownedReview;
    private SharedSkillUseReview? sharedReview;
    private OwnedSkillInvocation? ownedInvocation;
    private SharedSkillInvocation? sharedInvocation;
    private CancellationTokenSource? lifetime;
    private Task active = Task.CompletedTask;
    private long owner;
    private long call;
    private long inputRevision;
    private Guid? next;
    private string name = "";
    private bool disposed;
    private OwnedSkillAuthoringAuthority? requestAuthority;
    private bool invocationReadback;
    private Func<bool>? commandCurrent;

#pragma warning disable VSTHRD003 // The controller retains actual I/O/model work through cancellation and physical completion.
    internal Task ActiveOperation => active;
#pragma warning restore VSTHRD003

    internal void Bind()
    {
        main.NamedSkillInvocationRequested += Route;
        main.BindNamedSkillUseShutdown(CloseAndWait);
        main.BindNamedSkillChoiceCapture(() =>
        {
            var captured = candidates;
            var capturedWindow = window;
            var capturedChoice = choice;
            var revision = inputRevision;
            return () => captured is not null && ReferenceEquals(candidates, captured)
                && ReferenceEquals(window, capturedWindow) && ReferenceEquals(choice, capturedChoice)
                && inputRevision == revision && captured.IsCurrent && Eligible();
        });
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.PropertyChanged += OnMainChanged;
    }

    private bool Eligible() => !disposed && ownsHost() && owner == ownershipRevision()
        && call == main.CallPolicyRevision && main.CanRevealPrivatePresentation && main.IsSkillReviewCallEligible
        && !main.IsResponseInteractionPending && original?.IsCurrent() == true && lifetime?.IsCancellationRequested == false
        && commandCurrent?.Invoke() != false
        && (invoking || operationPresentation?.Invoke() != false);

    private async Task Route(NamedSkillCommand command, RequestOrigin origin, OwnedSkillAuthoringAuthority authority)
    {
        if (!authority.IsCurrent()) { main.ReportHostInteractionFailure("That skill request is out of date, so nothing was run. Please try again."); return; }
        if (command.Action is "Close") { await CloseAndWait(); return; }
        if (command.Action is "Review")
        {
            owner = ownershipRevision();
            call = main.CallPolicyRevision;
            lifetime = new();
            original = authority;
            name = command.Name;
            if (!Eligible()) { Retire(); return; }
            if (getWorkbench is not null && presentWorkbench is not null)
            { window = new(getWorkbench(), name, Start, () => main.CanRevealPrivatePresentation && !disposed); }
            else
            {
                adapter = new(name, Start);
                window = adapter.View;
            }
            window.Closed += (_, _) => Retire();
            var capturedWindow = window;
            main.BindNamedSkillWindow(() => ReferenceEquals(window, capturedWindow) && !disposed && ownsHost()
                && owner == ownershipRevision() && call == main.CallPolicyRevision && main.CanRevealPrivatePresentation
                && !main.IsResponseInteractionPending && lifetime?.IsCancellationRequested == false, Retire);
            requestAuthority = original;
            if (getWorkbench is not null)
            {
                window.PresentationLost += (_, _) =>
                {
                    if (invoking) { return; }
                    candidates?.Dispose();
                    candidates = null;
                    RetireReview();
                    if (window is { } opened) { opened.Choices.ItemsSource = null; }
                };
            }
            window.Choices.SelectionChanged += (_, _) => RetireReview();
            window.Request.PropertyChanged += (_, args) =>
            { if (args.Property == Avalonia.Controls.TextBox.TextProperty) { RetirePreparation(); } };
            window.Targets.SelectionChanged += (_, _) => RetirePreparation();
            if (presentWorkbench is not null) { presentWorkbench(window); }
            else { adapter!.Show(); }
            if (!Eligible()) { Retire(); return; }
            window.Status.Text = "No files were read. Use the separate native read-consent control to inspect current candidates.";
            return;
        }
        if (command.Action is "Choice" && window is { } opened && Eligible() && active.IsCompleted)
        {
            if (presentWorkbench is not null) { presentWorkbench(opened); }
            var rows = candidates?.Choices;
            if (rows is null || command.Choice > rows.Count)
            { opened.Status.Text = "Inspect first, then choose exactly one displayed numbered source. No name was guessed."; return; }
            opened.Choices.SelectedItem = rows[command.Choice - 1];
            active = RunReported("ReviewChoice", origin, authority);
            await active;
            return;
        }
        if (window is { } currentWindow && Current() && active.IsCompleted)
        {
            if (presentWorkbench is not null) { presentWorkbench(currentWindow); }
            if (command.Action is "Request")
            {
                currentWindow.Request.Text = command.Name;
                requestAuthority = authority;
                return;
            }
            if (command.Action is "Target")
            {
                var targets = currentWindow.Targets.ItemsSource as SharedSkillConversationTarget[];
                if (targets is null || command.Choice < 1 || command.Choice > targets.Length)
                {
                    main.ReportHostInteractionFailure("That conversation number isn't on the current page. Use 'skill targets' and choose a displayed number.");
                    return;
                }
                currentWindow.Targets.SelectedItem = targets[command.Choice - 1];
                return;
            }
            active = RunReported(command.Action, origin, authority);
            await active;
            return;
        }
        main.ReportHostInteractionFailure("That skill choice isn't available right now, so nothing was run. Look at the list again and choose a skill.");
    }

    private async Task Start(string action)
    {
        if (action is "Close")
        {
            try { await CloseAndWait(); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { UseFailed(logger, exception.GetType().Name); main.ReportHostInteractionFailure("Close skill", "The requested operation failed or could not be confirmed. The cause is unknown. Inspect the original conversation and affected item before another request; completion or undo is not confirmed."); }
            return;
        }
        if (!active.IsCompleted || !Eligible()) { return; }
        active = RunReported(action, RequestOrigin.LocalUi,
            new(RequestOrigin.LocalUi, () => original?.IsCurrent() == true));
        await active;
    }

    private async Task RunReported(string action, RequestOrigin origin, OwnedSkillAuthoringAuthority authority)
    {
        var opened = window!;
        operationPresentation = opened.CapturePresentation();
        commandCurrent = authority.IsCurrent;
        opened.SetBusy(true);
        using var activity = HostActivity.BeginRoot(HostRequest.Create(origin),
            HostActivityLayer.Desktop, HostOperation.Request,
            original!.OriginalActivityContext is { } cause ? [new ActivityLink(cause)] : []);
        try
        {
            await Run(action, opened, origin, authority);
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            UseFailed(logger, exception.GetType().Name);
            candidates?.Dispose();
            candidates = null;
            RetireReview();
            if (ReferenceEquals(window, opened) && main.CanRevealPrivatePresentation)
            {
                opened.Choices.ItemsSource = null;
                opened.Status.Text = "Skill lookup or use is unavailable, expired, changed, cancelled or could not be confirmed. "
                    + "No empty lookup, replacement source or repeat is confirmed. Inspect again, and check the original conversation before a fresh use review.";
            }
        }
        finally
        {
            invoking = false;
            operationPresentation = null;
            commandCurrent = null;
            if (ReferenceEquals(window, opened)) { opened.SetBusy(false); }
        }
    }

    private async Task Run(string action, NamedSkillInvocationView opened, RequestOrigin origin,
        OwnedSkillAuthoringAuthority authority)
    {
        if (!Eligible()) { throw new InvalidOperationException("Original named skill authority expired."); }
        var token = lifetime!.Token;
        if (action is "Inspect" or "InspectByVoice")
        {
            candidates?.Dispose();
            RetireReview();
            opened.Choices.ItemsSource = null;
            var readOrigin = RequestOrigin.LocalUi;
            if (action is "InspectByVoice")
            {
                using var windowContinuation = main.OpenNamedSkillInputCollection();
                using var questionContinuation = original!.Questions?.Open();
                var accepted = await (questions ?? throw new InvalidOperationException("Spoken read consent is not bound."))
                    .ConfirmSkillReadAsync(opened.Owner, name,
                        "all saved owned packages within the read limits, and the SKILL.md files in every already registered shared root. "
                        + "No references, new roots or other context are read", Eligible, token);
                if (accepted is null)
                { opened.Status.Text = "Read consent cancelled or expired. No skill files were read."; return; }
                readOrigin = accepted.Value;
                if (!Eligible()) { throw new OperationCanceledException("Original source consent expired.", token); }
            }
            using var readActivity = HostActivity.BeginRoot(HostRequest.Create(readOrigin),
                HostActivityLayer.Desktop, HostOperation.Storage, [new(HostActivity.RequireCurrent().Activity!.Context)]);
            try
            {
                candidates = await catalogue.InspectAsync(name, original!, Eligible, token, readOrigin);
                readActivity.Complete(HostOperationOutcome.Completed);
            }
            catch (OperationCanceledException) { readActivity.Complete(HostOperationOutcome.Cancelled); throw; }
            catch { readActivity.Complete(HostOperationOutcome.Failed); throw; }
            if (!Eligible()) { candidates.Dispose(); return; }
            opened.Choices.ItemsSource = candidates.Choices;
            opened.Choices.SelectedIndex = -1;
            opened.Status.Text = candidates.Choices.Count == 0
                ? "No exact declared readable name matches in the inspected saved/registered sources. Names are case-sensitive, with no Unicode normalization. Nothing was run."
                : "Choose one numbered source explicitly, then review it. Duplicates and incompatible kinds never shadow another source; nothing enabled.";
            return;
        }
        if (action is "ReviewChoice")
        {
            var selected = opened.Choices.SelectedItem as NamedSkillChoice
                ?? throw new InvalidOperationException("Choose a displayed exact source first.");
            choice = candidates!.Choose(selected.Number);
            if (choice.Owned is { } saved)
            {
                ownedReview = await owned.ReviewAsync(saved.Document.Id, saved.Document.Version, authority, Current, token);
                if (!saved.IsSameRevision(ownedReview.Require(owned)))
                { throw new InvalidDataException("The selected owned source changed after inspection."); }
            }
            else
            { sharedReview = await shared.ReviewAsync(choice.Source!, choice.Shared!, Current, origin, token); }
            if (!Current()) { RetireReview(); return; }
            opened.Instructions.Text = choice + "\n\n" + (ownedReview?.Text ?? sharedReview!.Text);
            var reviewedOwned = ownedReview;
            var reviewedShared = sharedReview;
            var contents = reviewedOwned?.Contents
                ?? Kora.Core.Presentation.ReviewContents.FromSharedSkill(choice.Shared!.Name ?? choice.Shared.RelativeFile, choice.Shared);
            opened.ContentsLink.Offer(contents, () => Current() && ReferenceEquals(ownedReview, reviewedOwned)
                && ReferenceEquals(sharedReview, reviewedShared) && ReferenceEquals(window, opened));
            opened.LiteralInputs.Configure(ownedReview?.RequiredNames ?? [], (_, _) => RetirePreparation());
            opened.Status.Text = ownedReview?.RequiresReferenceConsent == true
                ? "Review the exact declaration, then separately authorize only those owned Markdown reads. No component contents read yet."
                : "Complete exact source captured. Review all content, then separately enable once. The original input channel is preserved.";
            return;
        }
        if (!Current() || ownedReview is null && sharedReview is null)
        { throw new InvalidOperationException("Review the exact current source choice first."); }
        if (action is "ReadOwnedReferences")
        {
            await owned.ReadReferencesAsync(ownedReview ?? throw new InvalidOperationException("Select an owned component package first."),
                new(RequestOrigin.LocalUi, Current), Current, token);
            if (Current())
            {
                opened.Instructions.Text = choice + "\n\n" + ownedReview.Text;
                opened.Status.Text = "Review complete primary and all declared owned components, then separately enable once.";
            }
        }
        else if (action is "Enable")
        {
            if (ownedReview is { } own) { await owned.EnableAsync(own, authority, Current, token); }
            else { await shared.EnableAsync(sharedReview!, Current, origin, token); }
            if (Current()) { opened.Status.Text = "Exact revision enabled once. Select an existing Active target and enter the unchanged original task."; }
        }
        else if (action is "Targets" or "NextTargets")
        {
            var after = action is "NextTargets" ? next ?? throw new InvalidOperationException("No next page; refresh targets.") : (Guid?)null;
            RetirePreparation();
            opened.Targets.ItemsSource = null;
            var page = ownedReview is not null
                ? await owned.ReadTargetsAsync(after, authority, Current, token)
                : await shared.ReadTargetsAsync(after, Current, origin, token);
            if (!Current()) { return; }
            next = page.Next;
            opened.Targets.ItemsSource = page.Records.Where(row => row.Authority.IsActive)
                .Select(row => new SharedSkillConversationTarget(row)).ToArray();
            opened.Targets.SelectedIndex = -1;
            opened.Status.Text = "Choose a conversation by its number on this page with 'skill target <number>'. "
                + "No conversation was created or resumed.\n"
                + string.Join("\n", ((SharedSkillConversationTarget[])opened.Targets.ItemsSource)
                    .Select((target, index) => $"{index + 1}. {target.Entry.Metadata?.Name}"));
        }
        else if (action is "Prepare")
        {
            RetirePreparation();
            var target = (opened.Targets.SelectedItem as SharedSkillConversationTarget)?.Entry
                ?? throw new InvalidOperationException("Select exactly one current Active conversation.");
            var body = opened.Request.Text ?? "";
            if (ownedReview is { } inputReview && inputReview.RequiredNames.Any(name =>
                string.IsNullOrWhiteSpace(opened.LiteralInputs.Inputs[name].Text)))
            {
                using var windowContinuation = main.OpenNamedSkillInputCollection();
                await HostRequestRunner.RunAsync(original!.Origin,
                    () => CollectMissingInputs(opened, inputReview, target, token), HostActivityLayer.Desktop, HostOperation.Policy);
            }
            var revision = inputRevision;
            bool Exact() => Current() && inputRevision == revision;
            using (var preparation = HostActivity.BeginRoot(HostRequest.Create(requestAuthority!.Origin),
                HostActivityLayer.Desktop, HostOperation.Policy, [new(HostActivity.RequireCurrent().Activity!.Context)]))
            {
                try
                {
                    if (ownedReview is { } own)
                    {
                        ownedInvocation = await owned.PrepareAsync(own, target, body, requestAuthority, Exact, token, opened.LiteralInputs.Capture());
                        if (Exact()) { opened.Confirmation.Text = ownedInvocation.Preview; }
                    }
                    else
                    {
                        sharedInvocation = await shared.PrepareAsync(sharedReview!, target, body, Exact, requestAuthority.Origin, token);
                        if (Exact())
                        { opened.Confirmation.Text = $"{opened.Instructions.Text}\n\nExact Active target: {target.Authority.SessionId.Value:D}\nOriginal USER task:\n{sharedInvocation.Body}"; }
                    }
                    preparation.Complete(HostOperationOutcome.Completed);
                }
                catch (OperationCanceledException) { preparation.Complete(HostOperationOutcome.Cancelled); throw; }
                catch { preparation.Complete(HostOperationOutcome.Failed); throw; }
            }
            if (!Exact()) { RetirePreparation(); return; }
            opened.Status.Text = "Review the exact source, original task, target and local-only scope, then separately confirm one invocation.";
            if (origin == RequestOrigin.ActivatedVoice)
            {
                var selected = choice!;
                var revisionText = selected.Owned is { } saved
                    ? saved.Document.Version + ", " + saved.Document.RevisionDigest
                    : selected.Shared!.Version + ", " + selected.Shared.RevisionDigest;
                var readback = $"Use skill {name} from {selected.SourceLabel}, revision {revisionText}, "
                    + $"in conversation {target.Metadata?.Name}. The task and guidance are shown on screen, not spoken. "
                    + "Review them, then say skill confirm invocation to run once, or skill close to cancel.";
                var preparedOwned = ownedInvocation;
                var external = sharedInvocation;
                bool Reviewed() => Exact() && ReferenceEquals(ownedInvocation, preparedOwned)
                    && ReferenceEquals(sharedInvocation, external) && ReferenceEquals(choice, selected)
                    && opened.Targets.SelectedItem is SharedSkillConversationTarget row && row.Entry == target;
                var confirmed = await main.ReadNamedSkillInvocation(readback, Reviewed, token);
                if (!Reviewed()) { RetirePreparation(); return; }
                invocationReadback = true;
                if (confirmed == true) { await Run("Invoke", opened, RequestOrigin.ActivatedVoice, authority); }
                else if (confirmed == false) { Retire(); }
            }
        }
        else if (action is "Invoke")
        {
            if (origin == RequestOrigin.ActivatedVoice && (!invocationReadback || main.IsProtectedCall
                && !main.CallObservation.Settings.AllowSpokenApprovalsDuringCalls))
            { throw new InvalidOperationException("Hear the current named skill readback before separately confirming."); }
            var own = ownedInvocation;
            var external = sharedInvocation;
            ownedInvocation = null;
            sharedInvocation = null;
            opened.Confirmation.Text = "";
            invoking = true;
            var receipt = own is not null ? await owned.InvokeAsync(own, authority, Current, token)
                : external is not null ? await shared.InvokeAsync(external, Current, token)
                : throw new InvalidOperationException("Preview a fresh exact invocation before confirming.");
            if (Current() && operationPresentation?.Invoke() != false)
            {
                opened.Status.Text = $"Retained in the exact selected conversation: {receipt.Message.Outcome} / {receipt.Message.Reason}. "
                    + (receipt.Message.AssistantResponse?.Body ?? "No assistant answer. Inspect that conversation; no automatic retry.");
            }
        }
        else { throw new InvalidOperationException("Unknown named skill operation."); }
    }

    private bool Current() => Eligible() && choice?.Current() == true;

    private void RetirePreparation()
    {
        invocationReadback = false;
        inputQuestions?.Cancel();
        Interlocked.Increment(ref inputRevision);
        if (ownedInvocation is not null || sharedInvocation is not null)
        { ownedReview?.Dispose(); sharedReview?.Dispose(); }
        ownedInvocation?.Dispose();
        sharedInvocation?.Dispose();
        ownedInvocation = null;
        sharedInvocation = null;
        if (window is { } opened) { opened.Confirmation.Text = ""; opened.Confirm.IsEnabled = false; }
    }

    private void RetireReview()
    {
        window?.ContentsLink.Retire();
        RetirePreparation();
        ownedReview?.Dispose();
        sharedReview?.Dispose();
        ownedReview = null;
        sharedReview = null;
        choice = null;
        next = null;
        window?.ClearReview();
    }

    private void OnPrivacyClosed(object? sender, EventArgs args) => Retire();
    private void OnMainChanged(object? sender, PropertyChangedEventArgs args) { if (!Eligible()) { Retire(); } }

    private void Retire()
    {
        main.BindNamedSkillWindow(null);
        original?.Retire();
        lifetime?.Cancel();
        candidates?.Dispose();
        candidates = null;
        RetireReview();
        var opened = window;
        window = null;
        adapter = null;
        opened?.Clear();
        opened?.Close();
        original = null;
        requestAuthority = null;
        name = "";
    }

    internal async Task CloseAndWait()
    {
        Retire();
#pragma warning disable VSTHRD003 // Logical cancellation is not physical I/O/model completion.
        await active;
#pragma warning restore VSTHRD003
        lifetime?.Dispose();
        lifetime = null;
    }

    public async ValueTask DisposeAsync()
    {
        disposed = true;
        await CloseAndWait();
        main.NamedSkillInvocationRequested -= Route;
        main.BindNamedSkillUseShutdown(null);
        main.BindNamedSkillChoiceCapture(null);
        main.PrivacyClosureRequested -= OnPrivacyClosed;
        main.PropertyChanged -= OnMainChanged;
    }
}
