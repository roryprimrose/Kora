using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using Kora.Application.Dependencies;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Commands;
using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class ModelHandoffWindowController : IDisposable
{
    private readonly MainViewModel main;
    private readonly ModelHandoffPresentation source;
    private readonly ILogger<ModelHandoffWindowController> logger;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private ModelHandoffView? window;
    private PrivateReviewView? presentation;
    private Func<Window>? getWorkbench;
    internal ModelHandoffView? View => window;
    internal Task Operation { get; private set; } = Task.CompletedTask;
    internal Task CloseOperation { get; private set; } = Task.CompletedTask;
    internal void BindWorkbench(Func<Window> owner) => getWorkbench = owner;
    private ModelHandoffReviewSession? review;
    private ModelHandoffOffer? displayedOffer;
    private Func<bool> eligible = static () => false;
    private CancellationTokenSource? lifetime;
    private bool busy;
    private bool disposed;
    private int operations;
    private readonly List<(HostId<EvidenceIdentity> Id, CheckBox Control)> evidence = [];

    internal ModelHandoffWindowController(MainViewModel main, ModelHandoffPresentation source,
        ILogger<ModelHandoffWindowController> logger)
    {
        this.main = main;
        this.source = source;
        this.logger = logger;
        main.HandoffReviewRequested += OnRequested;
        main.ProviderHandoffVoiceRequested += OnVoiceRequested;
        main.PrivacyClosureRequested += OnPrivacyClosed;
        timer.Tick += OnTick;
        main.BindHandoffReviewQuiescence(() => Volatile.Read(ref operations) == 0);
    }

    private void OnRequested(object? sender, EventArgs args) => Open(activate: true);

    private void Open(bool activate)
    {
        if (disposed || !main.CanRevealPrivatePresentation) { return; }
        if (window is not null) { if (activate) { presentation?.Activate(); } return; }
        if (Volatile.Read(ref operations) != 0)
        { main.ReportHostInteractionFailure("The previous model handoff is still finishing. Wait for it to finish, then try again."); return; }
        var hostEligible = main.CaptureHandoffPresentationEligibility();
        lifetime = new();
        var owner = getWorkbench?.Invoke() ?? new ModelHandoffWindow();
        window = owner is ModelHandoffWindow adapter ? adapter.View : new();
        if (owner is ModelHandoffWindow) { owner.Content = null; }
        var opened = window;
        bool OriginalLive() => ReferenceEquals(window, opened) && hostEligible();
        var panel = new PrivateReviewView(owner, opened, OriginalLive);
        presentation = panel;
        eligible = () => OriginalLive() && panel.IsPresented;
        panel.Closed += OnClosed;
        Bind("Inspect", Inspect);
        Bind("Approve", () => Decide(ModelHandoffDecision.Approve));
        Bind("Decline", () => Decide(ModelHandoffDecision.Decline));
        Bind("Cancel", () => Decide(ModelHandoffDecision.Cancel));
        Bind("Remove", Remove);
        opened.FindControl<ComboBox>("Offers")!.SelectionChanged += (_, _) => UpdateButtons();
        SetStatus("Inspecting current host-issued offers. No handoff approval or hosted transmission is implied.");
        panel.Show("Exact local provider handoff review", activate);
        timer.Start();
        if (!activate) { return; }
        new AsyncCommand(() => Operation = Run(() => ReadPending(RequestOrigin.LocalUi)),
            exception => ReportFailure(opened, exception)).Execute(null);
    }

    private async Task<bool> OnVoiceRequested(MainViewModel.ProviderHandoffVoiceCapture capture)
    {
        if (!capture.HasAuthority || disposed || busy) { return false; }
        Open(activate: false);
        var reading = Run(() => ReadPending(RequestOrigin.ActivatedVoice));
        Operation = reading;
        await reading;
        if (!capture.HasAuthority || window is null || !eligible()) { return false; }
        var choices = window.FindControl<ComboBox>("Offers")!;
        if (review is null)
        {
            var matches = choices.Items.OfType<OfferChoice>()
                .Where(choice => choice.Offer.Context.Request.SessionId == capture.Session).ToArray();
            if (matches.Length != 1) { return false; }
            choices.SelectedItem = matches[0];
            review = source.Open(matches[0].Offer, RequestOrigin.ActivatedVoice, eligible);
        }
        if (review?.Offer is not { } target || target.Context.Request.SessionId != capture.Session) { return false; }
        var exact = review;
        var voiceOffer = target;
        return capture.TryBind(() => ReferenceEquals(review, exact) && exact.CanReview
            && ReferenceEquals(exact.Offer, voiceOffer) && eligible(), async command =>
        {
            MainViewModel.ProviderHandoffVoiceResult result = new("Provider handoff was not confirmed. Review its original conversation.");
            await Run(async () =>
            {
                if (!capture.IsCurrent) { return; }
                switch (command.Operation)
                {
                    case ProviderHandoffVoiceCommand.OperationKind.Review:
                        await exact.Refresh(lifetime!.Token);
                        break;
                    case ProviderHandoffVoiceCommand.OperationKind.Remove:
                        if (!exact.HasReviewed || command.Evidence.Count == 0
                            || command.Evidence.Any(number => number > voiceOffer.Context.Evidence.Length))
                        { result = new("Evidence removal refused. Use numbers from the current handoff review."); return; }
                        await exact.Remove(voiceOffer,
                            command.Evidence.Select(number => voiceOffer.Context.Evidence[number - 1].Id).ToArray(),
                            RequestOrigin.ActivatedVoice, lifetime!.Token);
                        if (exact.Offer is { } reduced) { voiceOffer = reduced; }
                        break;
                    case ProviderHandoffVoiceCommand.OperationKind.Confirm:
                    case ProviderHandoffVoiceCommand.OperationKind.Decline:
                        await exact.Decide(voiceOffer,
                            command.Operation == ProviderHandoffVoiceCommand.OperationKind.Confirm
                                ? ModelHandoffDecision.Approve : ModelHandoffDecision.Decline,
                            RequestOrigin.ActivatedVoice, lifetime!.Token);
                        break;
                }
                Present();
                if (exact.Offer is { } offered)
                {
                    result = new("Exact handoff review updated.", ModelHandoffPresentation.Readback(offered)
                        + (command.Operation == ProviderHandoffVoiceCommand.OperationKind.Remove
                            ? " The previous review is retired. Say review provider handoff before confirming."
                            : " Say confirm provider handoff or decline provider handoff."));
                }
                else
                {
                    result = new($"Provider handoff review outcome: {exact.Outcome}. "
                        + "Inspect the original conversation for its result; no provider or privacy setting changed.");
                }
            });
            return result;
        }, exact.Revoke);
    }

    private void Bind(string name, Func<Task> action)
    {
        var opened = window!;
        opened.FindControl<Button>(name)!.Command = new AsyncCommand(() =>
        {
            if (!ReferenceEquals(window, opened))
            { throw new InvalidOperationException("The original handoff controls retired. No new offer was changed."); }
            return Operation = Run(action);
        },
            exception => ReportFailure(opened, exception));
    }

    private async Task Run(Func<Task> action)
    {
        if (busy || window is null || !eligible()) { return; }
        var opened = window;
        busy = true;
        Interlocked.Increment(ref operations);
        UpdateButtons();
        try { await action(); }
        finally
        {
            Interlocked.Decrement(ref operations);
            if (ReferenceEquals(window, opened)) { busy = false; UpdateButtons(); }
        }
    }

    private async Task ReadPending(RequestOrigin channel)
    {
        var opened = window;
        var pending = await source.ReadPending(channel, eligible, lifetime!.Token);
        if (!ReferenceEquals(window, opened) || !eligible()) { return; }
        opened!.FindControl<ComboBox>("Offers")!.ItemsSource = pending.Select(offer => new OfferChoice(offer)).ToArray();
        SetStatus(pending.Count == 0 ? "Unavailable: no pending qualified host-issued offer. " + ModelHandoffPresentation.GateDisclosure
            : "Select one exact offer and read its complete envelope. No affirmative answer is selected. "
                + (pending.Any(offer => offer.Operation is not null) ? ModelHandoffPresentation.VerifiedDisclosure : ModelHandoffPresentation.GateDisclosure));
        UpdateButtons();
    }

    private async Task Inspect()
    {
        var opened = window;
        if (review is null)
        {
            if (window!.FindControl<ComboBox>("Offers")!.SelectedItem is not OfferChoice choice) { return; }
            review = source.Open(choice.Offer, RequestOrigin.LocalUi, eligible);
        }
        if (review is null) { SetStatus("Stale or foreign offer; start a fresh review."); return; }
        var exact = review;
        await exact.Refresh(lifetime!.Token);
        if (ReferenceEquals(window, opened) && ReferenceEquals(review, exact)) { Present(); }
    }

    private async Task Decide(ModelHandoffDecision decision)
    {
        var opened = window;
        var exact = review!;
        await exact.Decide(displayedOffer ?? throw new InvalidOperationException("Read one exact offer before answering."),
            decision, RequestOrigin.LocalUi, lifetime!.Token);
        if (ReferenceEquals(window, opened) && ReferenceEquals(review, exact)) { Present(); }
    }

    private async Task Remove()
    {
        var opened = window;
        var exact = review!;
        var ids = evidence.Where(item => item.Control.IsChecked == true).Select(item => item.Id).ToArray();
        if (ids.Length == 0) { SetStatus("Select exact evidence IDs to remove; no context was changed."); return; }
        await exact.Remove(displayedOffer ?? throw new InvalidOperationException("Read one exact offer before removing evidence."),
            ids, lifetime!.Token);
        if (ReferenceEquals(window, opened) && ReferenceEquals(review, exact)) { Present(); }
    }

    private void Present()
    {
        if (window is null || !eligible()) { return; }
        ClearContent();
        var state = review!;
        SetStatus($"{state.Outcome}; reason: {state.Reason}. "
            + (state.Completion is { } completed
                ? $"Original-session HOST result: {completed.Outcome} / {completed.Reason}. "
                    + (completed.HasAssistantResponse ? "One genuine hosted answer retained in the original conversation." : "No hosted answer retained.")
                : state.Offer?.Operation is not null ? ModelHandoffPresentation.VerifiedDisclosure : ModelHandoffPresentation.GateDisclosure)
            + (state.Outcome == ModelHandoffOutcome.Removed ? " Old offer/question retired. Read the reduced complete envelope; approval is not inherited." : string.Empty));
        if (state.Offer is not { } offer) { return; }
        displayedOffer = offer;
        window.FindControl<TextBlock>("Identity")!.Text =
            $"Offer {offer.Id:D} revision {offer.Revision.Value}; question {offer.Question.Key.QuestionId.Value:D} revision {offer.Question.Key.Revision.Value}\n"
            + $"Request {offer.Context.Request.RequestId.Value:D}; original origin {offer.Context.Request.Origin}\n"
            + $"Session {offer.Context.Request.SessionId.Value:D} generation {offer.Generation.Value}; task {offer.Context.Request.TaskId.Value:D} revision {offer.TaskRevision.Value}\n"
            + $"Policy revision {offer.Policy.Revision.Value}; control revision {offer.ControlRevision}; reason {offer.Reason}\n"
            + $"Destination {offer.Destination.Provider}; model {offer.Destination.Model.Value:D}; catalogue revision {offer.Destination.Revision.Value}\n"
            + (offer.HostedProfile is { } profile ? $"Exact configured account/profile: {profile}\n" : string.Empty)
            + $"Created {LocalTimeDisplay.Format(offer.Context.CreatedAt)}; expires {LocalTimeDisplay.Format(offer.Context.ExpiresAt)}; complete serialized UTF-8 bytes {offer.Context.Serialize().Length}/{ModelContextEnvelope.MaximumInputUtf8Bytes}; evidence {offer.Context.Evidence.Length}/{ModelContextEnvelope.MaximumEvidenceItems}";
        window.FindControl<TextBlock>("Preview")!.Text = state.Preview;
        var number = 0;
        foreach (var item in offer.Context.Evidence)
        {
            number++;
            var control = new CheckBox { Content = $"Evidence {number}: remove evidence {item.Id.Value:D}; revision {item.Revision.Value}; {item.Disclosure}", IsChecked = false };
            AutomationProperties.SetName(control, $"Evidence {number}: remove exact evidence {item.Id.Value:D}");
            evidence.Add((item.Id, control));
            window.FindControl<StackPanel>("Evidence")!.Children.Add(control);
        }
    }

    private void UpdateButtons()
    {
        if (window is null) { return; }
        var admitted = !busy && eligible();
        window.FindControl<Button>("Inspect")!.IsEnabled = admitted && (review?.CanReview == true
            || review is null && window.FindControl<ComboBox>("Offers")!.SelectedItem is OfferChoice);
        window.FindControl<ComboBox>("Offers")!.IsEnabled = admitted && review is null;
        foreach (var name in new[] { "Approve", "Decline", "Cancel", "Remove" })
        {
            window.FindControl<Button>(name)!.IsEnabled = admitted && review?.CanReview == true
                && (!string.Equals(name, "Approve", StringComparison.Ordinal) || review.HasReviewed);
        }
    }

    private void OnTick(object? sender, EventArgs args)
    {
        if (!eligible()) { OnPrivacyClosed(this, EventArgs.Empty); return; }
        if (review?.CanReview == true && !busy)
        {
            var opened = window!;
            var exact = review;
            var token = lifetime!.Token;
            new AsyncCommand(() => Run(async () =>
            {
                await exact.Validate(token);
                if (ReferenceEquals(window, opened) && ReferenceEquals(review, exact) && exact.Offer is null) { Present(); }
            }), exception => ReportFailure(opened, exception)).Execute(null);
        }
    }

    private void SetStatus(string message)
    {
        if (window is not null) { window.FindControl<TextBlock>("Status")!.Text = message; }
    }

    private void ClearContent()
    {
        evidence.Clear();
        displayedOffer = null;
        if (window is null) { return; }
        window.FindControl<TextBlock>("Identity")!.Text = string.Empty;
        window.FindControl<TextBlock>("Preview")!.Text = string.Empty;
        window.FindControl<StackPanel>("Evidence")!.Children.Clear();
    }

    private void ReportFailure(ModelHandoffView opened, Exception exception)
    {
        Failure(logger, exception.GetType().Name);
        if (ReferenceEquals(window, opened))
        {
            review?.Revoke();
            ClearContent();
            SetStatus("The handoff review or its execution could not be confirmed. Inspect the original conversation and host receipts before any new request. Closing or cancelling does not prove that nothing was sent or that work physically stopped. Nothing was retried.");
            UpdateButtons();
        }
    }

    private void OnPrivacyClosed(object? sender, EventArgs args)
    {
        source.RevokeAll();
        review?.Revoke();
        ClearContent();
        presentation?.Dispose();
    }

    private void OnClosed(object? sender, EventArgs args)
    {
        timer.Stop();
        var closing = review;
        review = null;
        var cancellation = lifetime;
        lifetime = null;
        ClearContent();
        window = null;
        presentation = null;
        busy = false;
        Interlocked.Increment(ref operations);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CloseOperation = completed.Task;
        // Dismissal follows the same workflow, then deterministically retires the volatile lifetime.
        new AsyncCommand(async () =>
        {
            try
            {
                if (closing is not null)
                {
                    try { await closing.Dismiss(CancellationToken.None).ConfigureAwait(false); }
                    finally { await closing.DisposeAsync().ConfigureAwait(false); }
                }
            }
            finally
            {
                try
                {
                    if (cancellation is not null) { await cancellation.CancelAsync().ConfigureAwait(false); cancellation.Dispose(); }
                }
                finally { Interlocked.Decrement(ref operations); completed.TrySetResult(); }
            }
        }, exception => Failure(logger, exception.GetType().Name)).Execute(null);
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.HandoffReviewRequested -= OnRequested;
        main.ProviderHandoffVoiceRequested -= OnVoiceRequested;
        main.PrivacyClosureRequested -= OnPrivacyClosed;
        timer.Tick -= OnTick;
        OnPrivacyClosed(this, EventArgs.Empty);
    }

    private sealed record OfferChoice(ModelHandoffOffer Offer)
    {
        public override string ToString() => $"{Offer.Id:D} / {Offer.Context.Request.SessionId.Value:D}";
    }
}
