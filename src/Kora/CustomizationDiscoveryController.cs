using System.ComponentModel;

using Kora.Application.Hosting;
using Kora.Application.Agents;
using Kora.Application.Skills;
using Kora.Application.Tools;
using Kora.Application.ViewModels;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class CustomizationDiscoveryController(MainViewModel main, CustomizationDiscoveryService metadata,
    SessionWorkspaceService workspace, SessionConversationService conversation, Func<bool> ownsHost,
    Func<long> ownerRevision, ILogger<CustomizationDiscoveryController> logger,
    Func<ProposedBoundedAgentUse, Task>? reviewAgent = null, SharedSkillInvocationWorkflow? skills = null,
    QuestionWindowController? questions = null) : IAsyncDisposable
{
    private CustomizationDiscoveryWindow? window;
    private CustomizationDiscoverySnapshot? snapshot;
    private CancellationTokenSource? cancellation;
    private Task active = Task.CompletedTask;
    private Task cleanup = Task.CompletedTask;
    private long owner;
    private long call;
    private long inputRevision;
    private Guid? next;
    private RequestOrigin inputOrigin;
    private bool closed;
    private ProposedBoundedAgentUse? agentProposal;
    private ProposedSharedSkillUse? skillProposal;
    private SharedSkillUseReview? skillReview;
    private SharedSkillInvocation? skillInvocation;
    private Func<bool>? originalAdmission;

    internal void Bind()
    {
        main.CustomizationDiscoveryRequested += Open;
        main.PrivacyClosureRequested += PrivacyClosed;
        main.PropertyChanged += MainChanged;
        main.BindCustomizationDiscoveryShutdown(Shutdown);
    }

    private bool Eligible() => window is not null && ownsHost() && ownerRevision() == owner
        && main.CanRevealPrivatePresentation && main.CallPolicyRevision == call
        && main.IsSkillReviewCallEligible && !main.IsResponseInteractionPending;

    private async Task Open(CustomizationDiscoveryCommand command, RequestOrigin origin, Func<bool> admitted)
    {
        await CloseAndJoin();
        if (closed || !admitted()) { main.ReportHostInteractionFailure("That customization search is out of date, so nothing was read or shared. Please ask again."); return; }
        owner = ownerRevision();
        call = main.CallPolicyRevision;
        originalAdmission = admitted;
        cancellation = new();
#pragma warning disable MA0147 // Native buttons use the reported and joined async event boundary below.
        window = new(Start);
#pragma warning restore MA0147
        window.Request.Text = command.Request;
        inputOrigin = origin;
        window.Request.PropertyChanged += RequestChanged;
        window.ProposeAgent.PropertyChanged += (_, args) =>
        {
            if (args.Property == Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty) { Retire(); }
        };
        window.ProposeSkill.PropertyChanged += (_, args) =>
        {
            if (args.Property == Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty) { Retire(); }
        };
        window.Sources.SelectionChanged += (_, _) => Retire();
        window.Targets.SelectionChanged += (_, _) => Retire();
        window.Closed += (_, _) => Close();
        window.Show();
        if (!Eligible() || !admitted()) { Close(); }
    }

    private void RequestChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property != Avalonia.Controls.TextBox.TextProperty) { return; }
        inputOrigin = RequestOrigin.LocalUi;
        Retire();
    }

    private void Retire()
    {
        inputRevision++;
        snapshot?.Retire();
        agentProposal = null;
        RetireSkill();
        if (window is null) { return; }
        window.Preview.Text = window.Result.Text = string.Empty;
        window.Confirm.IsEnabled = false;
        window.ReviewAgent.IsEnabled = false;
    }

    private void RetireSkill()
    {
        skillProposal?.Dispose();
        skillProposal = null;
        skillReview?.Dispose();
        skillReview = null;
        skillInvocation?.Dispose();
        skillInvocation = null;
        window?.ClearSkill();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native event boundary owns and joins RunReported, which reports failures without content.")]
    private async void Start(string action)
    {
        if (action is "Close") { Close(); return; }
        if (!active.IsCompleted) { return; }
        active = RunReported(action);
        await JoinActive();
    }

    private async Task RunReported(string action)
    {
        var opened = window;
        HostActivity? activity = null;
        try
        {
            if (opened is null || !Eligible()) { throw new InvalidOperationException("Private discovery is unavailable."); }
            var token = cancellation!.Token;
            var revision = inputRevision;
            bool Current() => Eligible() && ReferenceEquals(window, opened) && inputRevision == revision
                && originalAdmission?.Invoke() == true;
            activity = HostActivity.BeginRoot(HostRequest.Create(action is "ReadSkill" or "ReadSkillByVoice" or "ReviewByVoice"
                || action is "Review" && opened.ProposeSkill.IsChecked == true ? RequestOrigin.LocalUi : inputOrigin),
                HostActivityLayer.Desktop, HostOperation.Request);
            if (action is "Sources")
            {
                Retire();
                revision = inputRevision;
                var choices = await metadata.List(Current, token);
                if (!Current()) { return; }
                opened.Sources.ItemsSource = choices.Select(source => new SourceChoice(source)).ToArray();
                opened.Status.Text = "Only supported skill, agent and instruction choices were listed. Select exact sources; none is selected or enabled automatically.";
            }
            else if (action is "Targets" or "NextTargets")
            {
                Guid? after = action is "Targets" ? null : next ?? throw new InvalidOperationException("No next conversation page. Refresh first.");
                Retire();
                revision = inputRevision;
                var page = await workspace.ReadMetadataAsync(after, 25, token);
                if (!Current()) { return; }
                next = page.Next;
                opened.Targets.ItemsSource = page.Records.Where(entry => entry.Authority.IsActive).Select(entry => new TargetChoice(entry)).ToArray();
                opened.Status.Text = "Choose one exact existing Active conversation. No session was created, resumed or relatedness-routed.";
            }
            else if (action is "Review" or "ReviewByVoice")
            {
                Retire();
                snapshot?.Dispose();
                snapshot = null;
                revision = inputRevision;
                var selected = opened.Sources.SelectedItems!.Cast<SourceChoice>().Select(choice => choice.Source).ToArray();
                var target = (opened.Targets.SelectedItem as TargetChoice)?.Entry
                    ?? throw new InvalidOperationException("Select one exact Active conversation.");
                if (opened.ProposeSkill.IsChecked == true && opened.ProposeAgent.IsChecked == true)
                { throw new InvalidOperationException("Choose skill selection or agent recommendation, not both."); }
                var readOrigin = RequestOrigin.LocalUi;
                if (action is "ReviewByVoice")
                {
                    if (opened.ProposeSkill.IsChecked != true || selected.Length is < 1 or > 6
                        || selected.Any(source => source.Kind != CustomizationKind.Skill))
                    { throw new InvalidOperationException("Select one to six exact registered skill sources for spoken read consent."); }
                    var accepted = await (questions ?? throw new InvalidOperationException("Spoken read consent is not bound."))
                        .ConfirmSkillReadAsync(opened, string.Join("; ", selected.Select(source => source.Name)),
                            "the selected primary skill metadata and each selected registered SKILL.md source identity. "
                            + "No complete guidance, references or other sources", Current, token);
                    if (accepted is null)
                    { opened.Status.Text = "Read consent cancelled or expired. No selected skill source was read."; return; }
                    readOrigin = accepted.Value;
                    if (!Current()) { throw new OperationCanceledException("Selected source review changed.", token); }
                }
                CustomizationDiscoverySnapshot reviewed;
                using (var readActivity = HostActivity.BeginRoot(HostRequest.Create(opened.ProposeSkill.IsChecked == true
                    ? readOrigin : inputOrigin), HostActivityLayer.Desktop, HostOperation.Storage,
                    [new(HostActivity.RequireCurrent().Activity!.Context)]))
                {
                    try
                    {
                        reviewed = opened.ProposeSkill.IsChecked == true
                            ? await metadata.ReviewSkillSelection(selected, target, opened.Request.Text ?? string.Empty,
                                new(inputOrigin, Current), Current, token, readOrigin)
                            : await metadata.Review(selected, target, opened.Request.Text ?? string.Empty, inputOrigin, Current, token,
                                opened.ProposeAgent.IsChecked == true);
                        readActivity.Complete(HostOperationOutcome.Completed);
                    }
                    catch (OperationCanceledException) { readActivity.Complete(HostOperationOutcome.Cancelled); throw; }
                    catch { readActivity.Complete(HostOperationOutcome.Failed); throw; }
                }
                if (!Current()) { reviewed.Dispose(); return; }
                snapshot = reviewed;
                opened.Preview.Text = CustomizationDiscoverySnapshot.Disclosure + "\n\nORIGINAL QUESTION\n"
                    + reviewed.OriginalRequest + (reviewed.ProposeAgent
                        ? "\n\nONE AGENT RECOMMENDATION ONLY. Separate complete source/input/original-conversation review and invocation confirmation remain mandatory."
                        : reviewed.ProposeSkill
                            ? "\n\nONE REGISTERED SKILL SELECTION ONLY. Source-read/revision review, enablement and invocation confirmation are three separate later actions."
                            : string.Empty) + "\n\nEXACT SHARED METADATA\n" + reviewed.Preview;
                opened.Confirm.IsEnabled = true;
                opened.Status.Text = "Review is not sharing or execution. Confirmation authorizes only ONE local metadata answer; changed sources require a fresh choice.";
            }
            else if (action is "Confirm")
            {
                var reviewed = snapshot ?? throw new InvalidOperationException("Choose and review a fresh metadata snapshot.");
                opened.Confirm.IsEnabled = false;
                var receipt = await conversation.SubmitCustomizationDiscovery(reviewed, Current, token);
                if (!Current()) { return; }
                opened.Result.Text = receipt.Message.AssistantResponse?.Body
                    ?? $"Retained terminal: {receipt.Message.Outcome} / {receipt.Message.Reason}. "
                        + (reviewed.SourceFailure?.Message ?? "No answer or invocation was fabricated.");
                opened.Status.Text = "Original request and genuine answer or terminal retained in the selected conversation. No customization was invoked.";
                agentProposal = reviewed.AgentProposal;
                opened.ReviewAgent.IsEnabled = agentProposal is not null && reviewAgent is not null;
                skillProposal = receipt.Message.Outcome == Kora.Core.Dependencies.ModelTurnOutcome.Succeeded ? reviewed.SkillProposal : null;
                opened.ReadSkill.IsEnabled = opened.ReadSkillByVoice.IsEnabled = skillProposal?.IsCurrent == true && skills is not null;
            }
            else if (action is "ReviewAgent")
            {
                var proposed = agentProposal ?? throw new InvalidOperationException("No current exact agent recommendation is available.");
                agentProposal = null;
                opened.ReviewAgent.IsEnabled = false;
                await (reviewAgent ?? throw new InvalidOperationException("Native agent review is unavailable."))(proposed);
                if (!Current()) { return; }
                opened.Status.Text = "The existing private agent review is open for the exact original conversation. "
                    + "No agent has run; review its complete source and separately confirm there.";
            }
            else if (action is "ReadSkill" or "ReadSkillByVoice" or "EnableSkill" or "PrepareSkill" or "InvokeSkill")
            {
                var workflow = skills ?? throw new InvalidOperationException("The shared skill executor is unavailable.");
                var proposed = skillProposal ?? throw new InvalidOperationException("Select one current registered skill first.");
                bool Exact() => Current() && proposed.IsCurrent;
                if (action is "ReadSkill" or "ReadSkillByVoice")
                {
                    opened.ReadSkill.IsEnabled = opened.ReadSkillByVoice.IsEnabled = false;
                    var readOrigin = RequestOrigin.LocalUi;
                    if (action is "ReadSkillByVoice")
                    {
                        var accepted = await (questions ?? throw new InvalidOperationException("Spoken read consent is not bound."))
                            .ConfirmSkillReadAsync(opened, proposed.SourceLabel,
                                "the exact selected registered single-file SKILL.md guidance and its selected revision only. "
                                + "No references or other sources", Exact, token);
                        if (accepted is null)
                        {
                            opened.ReadSkill.IsEnabled = opened.ReadSkillByVoice.IsEnabled = Exact();
                            opened.Status.Text = "Read consent cancelled or expired. No selected skill guidance was read.";
                            return;
                        }
                        readOrigin = accepted.Value;
                        if (!Exact()) { throw new OperationCanceledException("Exact skill selection changed.", token); }
                    }
                    using (var readActivity = HostActivity.BeginRoot(HostRequest.Create(readOrigin),
                        HostActivityLayer.Desktop, HostOperation.Storage, [new(HostActivity.RequireCurrent().Activity!.Context)]))
                    {
                        try
                        {
                            skillReview = await workflow.ReviewSelectedAsync(proposed, Exact, token, readOrigin);
                            readActivity.Complete(HostOperationOutcome.Completed);
                        }
                        catch (OperationCanceledException) { readActivity.Complete(HostOperationOutcome.Cancelled); throw; }
                        catch { readActivity.Complete(HostOperationOutcome.Failed); throw; }
                    }
                    if (!Exact()) { RetireSkill(); return; }
                    opened.SkillReview.Text = proposed.Description + "\n\nCOMPLETE INERT GUIDANCE\n" + skillReview.Text;
                    opened.EnableSkill.IsEnabled = true;
                    opened.Status.Text = "Complete exact source read for review only. Separately enable this revision; no task has run.";
                }
                else if (action is "EnableSkill")
                {
                    opened.EnableSkill.IsEnabled = false;
                    await workflow.EnableAsync(skillReview ?? throw new InvalidOperationException("Read and review the exact source first."),
                        Exact, proposed.Origin, token);
                    if (!Exact()) { RetireSkill(); return; }
                    opened.PrepareSkill.IsEnabled = true;
                    opened.Status.Text = "Exact revision enabled in memory only. Separately review and confirm the frozen original task.";
                }
                else if (action is "PrepareSkill")
                {
                    opened.PrepareSkill.IsEnabled = false;
                    skillInvocation = await workflow.PrepareAsync(skillReview ?? throw new InvalidOperationException("Review and enable first."),
                        proposed.Target, proposed.OriginalRequest, Exact, proposed.Origin, token);
                    if (!Exact()) { RetireSkill(); return; }
                    opened.SkillConfirmation.Text = opened.SkillReview.Text + "\n\nCONFIRM ONE INVOCATION\n" + proposed.Description;
                    opened.InvokeSkill.IsEnabled = true;
                    opened.Status.Text = "Only separate confirmation invokes this skill. No model-selected task, target, channel or tool is accepted.";
                }
                else
                {
                    opened.InvokeSkill.IsEnabled = false;
                    var invocation = skillInvocation ?? throw new InvalidOperationException("Review the exact original task invocation first.");
                    skillInvocation = null;
                    var receipt = await workflow.InvokeAsync(invocation, Exact, token);
                    if (!Current()) { return; }
                    opened.Result.Text = receipt.Message.AssistantResponse?.Body
                        ?? $"Retained skill terminal: {receipt.Message.Outcome} / {receipt.Message.Reason}. No answer was fabricated.";
                    opened.Status.Text = "Actual shared-skill answer or terminal retained in the original conversation for the unchanged original task.";
                    proposed.Dispose();
                }
            }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            activity?.Complete(HostOperationOutcome.Cancelled);
            if (ReferenceEquals(window, opened) && opened is not null) { opened.Status.Text = "Discovery cancelled. Owned resources are being joined; nothing was activated."; }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            activity?.Complete(HostOperationOutcome.Failed);
            Failure(logger, exception.GetType().Name);
            RetireSkill();
            if (ReferenceEquals(window, opened) && opened is not null)
            {
                opened.Confirm.IsEnabled = false;
                opened.ReviewAgent.IsEnabled = false;
                opened.Status.Text = exception is CustomizationDiscoverySourceException sourceFailure
                    ? sourceFailure.Message : exception is Kora.Core.Conversation.ConversationSubmissionUnconfirmedException { InnerException: { } cause }
                        ? "Conversation retention is unconfirmed (" + cause.GetType().Name + "). Inspect the exact conversation without repeating this request."
                        : "Discovery unavailable, stale, revoked or invalid (" + exception.GetType().Name + "). Choose fresh sources and inspect the exact conversation before retrying.";
            }
            main.ReportHostInteractionFailure("The customization search didn't finish, and nothing was turned on. Check the conversation before trying again.");
        }
        finally { activity?.Dispose(); }
    }

    private void PrivacyClosed(object? sender, EventArgs args) => Close();
    private void MainChanged(object? sender, PropertyChangedEventArgs args) { if (!Eligible()) { Close(); } }
    private void Close()
    {
        var opened = window;
        if (opened is null) { return; }
        window = null;
        var retired = snapshot;
        snapshot = null;
        agentProposal = null;
        RetireSkill();
        originalAdmission = null;
        retired?.Retire();
        var lifetime = cancellation;
        cancellation = null;
        lifetime?.Cancel();
        opened.Clear();
        opened.Close();
        cleanup = Release(active, retired, lifetime);
    }

    private static async Task Release(Task running, CustomizationDiscoverySnapshot? retired, CancellationTokenSource? lifetime)
    {
#pragma warning disable VSTHRD003 // Join exactly this controller's captured operation before disposing its snapshot and cancellation owner.
        await running;
#pragma warning restore VSTHRD003
        retired?.Dispose();
        lifetime?.Dispose();
    }

    private async Task JoinActive()
    {
#pragma warning disable VSTHRD003 // Join exactly this controller's owned operation.
        await active;
#pragma warning restore VSTHRD003
    }

    internal Task WaitForOperation() => JoinActive();

    private async Task CloseAndJoin()
    {
        Close();
        await JoinActive();
#pragma warning disable VSTHRD003 // Join the exact source-release operation started by Close.
        await cleanup;
#pragma warning restore VSTHRD003
    }

    private async Task Shutdown()
    {
        closed = true;
        await CloseAndJoin();
        main.CustomizationDiscoveryRequested -= Open;
        main.PrivacyClosureRequested -= PrivacyClosed;
        main.PropertyChanged -= MainChanged;
        main.BindCustomizationDiscoveryShutdown(null);
    }

    public async ValueTask DisposeAsync() => await Shutdown();

    private sealed record SourceChoice(CustomizationSource Source)
    {
        public override string ToString() => $"{Source.Scope} / {Source.Kind} / {Source.Name} - PRIVATE source: {Source.Location}";
    }
    private sealed record TargetChoice(SessionWorkspaceEntry Entry)
    {
        public override string ToString() => Entry.Metadata?.Name.Value ?? $"Active conversation {Entry.Authority.SessionId.Value:D}";
    }
}
