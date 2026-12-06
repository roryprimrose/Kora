using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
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
            return () => captured is not null && ReferenceEquals(candidates, captured)
                && ReferenceEquals(window, capturedWindow) && captured.IsCurrent && Eligible();
        });
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.PropertyChanged += OnMainChanged;
    }

    private bool Eligible() => !disposed && ownsHost() && owner == ownershipRevision()
        && call == main.CallPolicyRevision && main.CanRevealPrivatePresentation && main.IsSkillReviewCallEligible
        && !main.IsResponseInteractionPending && original?.IsCurrent() == true && lifetime?.IsCancellationRequested == false
        && (invoking || operationPresentation?.Invoke() != false);

    private async Task Route(NamedSkillCommand command, RequestOrigin origin, OwnedSkillAuthoringAuthority authority)
    {
        if (!authority.IsCurrent()) { main.ReportHostInteractionFailure("That skill request is out of date, so nothing was run. Please try again."); return; }
        if (command.Action is "Close") { await CloseAndWait(); return; }
        if (command.Action is "Review")
        {
            await CloseAndWait();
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
            active = RunReported("ReviewChoice");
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
            { UseFailed(logger, exception.GetType().Name); main.ReportHostInteractionFailure("Kora couldn't confirm the skill closed cleanly."); }
            return;
        }
        if (!active.IsCompleted || !Eligible()) { return; }
        active = RunReported(action);
        await active;
    }

    private async Task RunReported(string action)
    {
        var opened = window!;
        operationPresentation = opened.CapturePresentation();
        opened.SetBusy(true);
        using var activity = HostActivity.BeginRoot(HostRequest.Create(action is "Inspect" or "InspectByVoice" or "Invoke" or "ReadOwnedReferences" ? RequestOrigin.LocalUi : original!.Origin),
            HostActivityLayer.Desktop, HostOperation.Request,
            original!.OriginalActivityContext is { } cause ? [new ActivityLink(cause)] : []);
        try
        {
            await Run(action, opened);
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
                opened.Status.Text = "Lookup or exact use unavailable, expired, changed, cancelled or unconfirmed. "
                    + "No successful empty lookup, fallback or replay is claimed. Inspect again; check the exact conversation before retrying use.";
            }
        }
        finally
        {
            invoking = false;
            operationPresentation = null;
            if (ReferenceEquals(window, opened)) { opened.SetBusy(false); }
        }
    }

    private async Task Run(string action, NamedSkillInvocationView opened)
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
                using var questionContinuation = original!.Questions?.Open();
                var accepted = await (questions ?? throw new InvalidOperationException("Spoken read consent is not bound."))
                    .ConfirmSkillReadAsync(opened.Owner, name,
                        "all bounded saved owned packages and the SKILL.md files in every already registered shared root. "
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
                ? "No exact declared readable name matches in the inspected saved/registered sources. Names are case-sensitive, with no Unicode normalization. Nothing invoked."
                : "Choose one numbered source explicitly, then review it. Duplicates and incompatible kinds never shadow another source; nothing enabled.";
            return;
        }
        if (action is "ReviewChoice")
        {
            var selected = opened.Choices.SelectedItem as NamedSkillChoice
                ?? throw new InvalidOperationException("Choose a displayed exact source first.");
            choice = candidates!.Choose(selected.Number);
            if (choice.Owned is not null)
            { ownedReview = await choice.ReviewOwnedAsync(owned, token); }
            else
            { sharedReview = await shared.ReviewAsync(choice.Source!, choice.Shared!, Current, original!.Origin, token); }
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
            if (ownedReview is { } own) { await owned.EnableAsync(own, original!, Current, token); }
            else { await shared.EnableAsync(sharedReview!, Current, original!.Origin, token); }
            if (Current()) { opened.Status.Text = "Exact revision enabled once. Select an existing Active target and enter the unchanged original task."; }
        }
        else if (action is "Targets" or "NextTargets")
        {
            var after = action is "NextTargets" ? next ?? throw new InvalidOperationException("No next page; refresh targets.") : (Guid?)null;
            RetirePreparation();
            opened.Targets.ItemsSource = null;
            var page = ownedReview is not null
                ? await owned.ReadTargetsAsync(after, original!, Current, token)
                : await shared.ReadTargetsAsync(after, Current, original!.Origin, token);
            if (!Current()) { return; }
            next = page.Next;
            opened.Targets.ItemsSource = page.Records.Where(row => row.Authority.IsActive)
                .Select(row => new SharedSkillConversationTarget(row)).ToArray();
            opened.Targets.SelectedIndex = -1;
            opened.Status.Text = "Explicitly select one displayed current Active conversation. No session was created or resumed.";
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
                await CollectMissingInputs(opened, inputReview, target, token);
            }
            var revision = inputRevision;
            bool Exact() => Current() && inputRevision == revision;
            if (ownedReview is { } own)
            {
                ownedInvocation = await owned.PrepareAsync(own, target, body, original!, Exact, token, opened.LiteralInputs.Capture());
                if (Exact()) { opened.Confirmation.Text = ownedInvocation.Preview; }
            }
            else
            {
                sharedInvocation = await shared.PrepareAsync(sharedReview!, target, body, Exact, original!.Origin, token);
                if (Exact())
                { opened.Confirmation.Text = $"{opened.Instructions.Text}\n\nExact Active target: {target.Authority.SessionId.Value:D}\nOriginal USER task:\n{sharedInvocation.Body}"; }
            }
            if (!Exact()) { RetirePreparation(); return; }
            opened.Status.Text = "Review the exact source, original task, target and local-only scope, then separately confirm one invocation.";
        }
        else if (action is "Invoke")
        {
            var own = ownedInvocation;
            var external = sharedInvocation;
            ownedInvocation = null;
            sharedInvocation = null;
            opened.Confirmation.Text = "";
            invoking = true;
            var receipt = own is not null ? await owned.InvokeAsync(own, new(RequestOrigin.LocalUi, Eligible), Current, token)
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
