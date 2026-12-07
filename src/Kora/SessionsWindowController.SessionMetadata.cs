using Avalonia.Threading;

using Kora.Application.Tools;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Core.Diagnostics;

namespace Kora;

internal sealed partial class SessionsWindowController
{
    private SessionMetadataAnswerWindow? metadataWindow;
    private CancellationTokenSource? metadataCancellation;
    private Task metadataOperation = Task.CompletedTask;
    private TaskCompletionSource<SessionMetadataReview.Decision>? metadataDecision;
    private long metadataInputRevision;
    private string? metadataSubject;
    private string? metadataCaller;

    private void BindMetadataAnswer()
    {
        main.SessionMetadataRequested += OpenMetadataCommandAsync;
        service.SessionMetadataChanging += RetireMetadataSubject;
        service.SessionLifecycleChanged += RetireMetadataSubject;
        service.SessionRetired += RetireMetadataSubject;
        service.WorkOverviewInvalidated += RetireMetadataWorkSubject;
    }

    private async Task OpenMetadataCommandAsync(SessionMetadataCommand command, RequestOrigin origin, SessionMetadataReview.Authority authority)
    {
        await OpenMetadataAsync(null, authority.IsCurrent, command, origin, authority);
    }

    private async Task OpenMetadataAsync(SessionWorkspaceEntry? caller, Func<bool> admitted,
        SessionMetadataCommand? command = null, RequestOrigin origin = RequestOrigin.LocalUi,
        SessionMetadataReview.Authority? authority = null)
    {
        await JoinMetadataAsync();
        if (disposed || !admitted() || !access.CanInspect || !main.CanRevealPrivatePresentation)
        { main.ReportHostInteractionFailure("That question about session details is out of date, so nothing was looked at. Please ask again."); return; }
        var opened = new SessionMetadataAnswerWindow();
        metadataWindow = opened;
        metadataCancellation = new();
        var control = access.ControlRevision;
        var call = main.CallPolicyRevision;
        var resumeReview = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Request, origin);
        bool Current() => !disposed && ReferenceEquals(metadataWindow, opened) && admitted()
            && access.CanInspect && access.CanControl && access.ControlRevision == control
            && main.CanRevealPrivatePresentation && main.CallPolicyRevision == call;
        opened.Fields.Caller.Text = command?.Caller ?? caller!.Authority.SessionId.Value.ToString("D");
        metadataCaller = opened.Fields.Caller.Text;
        opened.Fields.Caller.IsReadOnly = true;
        opened.Fields.Subject.Text = command?.Subject ?? string.Empty;
        opened.Fields.Question.Text = command?.Question ?? string.Empty;
        foreach (var field in new[] { opened.Fields.Subject, opened.Fields.Caller, opened.Fields.Question })
        {
            field.PropertyChanged += (_, args) =>
            {
                if (args.Property != Avalonia.Controls.TextBox.TextProperty) { return; }
                metadataInputRevision++;
                opened.Fields.Clear();
                metadataDecision?.TrySetResult(SessionMetadataReview.Decision.Cancel);
                metadataCancellation?.Cancel();
            };
        }
        opened.Fields.Review.Click += async (_, _) =>
        {
            if (!metadataOperation.IsCompleted) { return; }
            metadataCancellation?.Dispose();
            metadataCancellation = new();
            metadataOperation = RunMetadataAsync(opened, caller, origin, Current, begin: resumeReview);
            await JoinMetadataOperationAsync();
        };
        opened.Fields.Confirm.Click += (_, _) => metadataDecision?.TrySetResult(SessionMetadataReview.Decision.Confirm);
        opened.Fields.Cancel.Click += (_, _) => RetireMetadataAnswer();
        opened.Closed += (_, _) => RetireMetadataAnswer();
        opened.Show();
        if (!Current()) { RetireMetadataAnswer(); }
        else if (origin == RequestOrigin.ActivatedVoice)
        {
            metadataOperation = RunMetadataAsync(opened, caller, origin, Current, authority);
            await JoinMetadataOperationAsync();
        }
    }

    private async Task RunMetadataAsync(SessionMetadataAnswerWindow opened, SessionWorkspaceEntry? caller,
        RequestOrigin origin, Func<bool> admitted, SessionMetadataReview.Authority? authority = null,
        Func<HostActivity>? begin = null)
    {
        using var activity = begin?.Invoke();
        var revision = metadataInputRevision;
        var token = metadataCancellation!.Token;
        var subject = opened.Fields.Subject.Text;
        var question = opened.Fields.Question.Text ?? string.Empty;
        bool Current() => admitted() && metadataInputRevision == revision && !token.IsCancellationRequested;
        try
        {
            if (!SessionMetadataSnapshot.IsCanonicalId(subject))
            { throw new InvalidOperationException("Enter one canonical exact session ID."); }
            metadataSubject = subject;
            if (caller is null)
            {
                var page = await service.SearchListAsync(SessionListSearchKind.ExactId, SessionListFilter.Active,
                    opened.Fields.Caller.Text!, null, 1, token);
                if (page.Records.Length != 1) { throw new InvalidOperationException("The exact Active caller is unavailable."); }
                caller = page.Records[0];
            }
            if (!Current()) { throw new OperationCanceledException(token); }
            async Task<SessionMetadataReview.Decision> Present(SessionMetadataReview review, CancellationToken cancellation)
            {
                var decision = new TaskCompletionSource<SessionMetadataReview.Decision>(TaskCreationOptions.RunContinuationsAsynchronously);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (!Current()) { throw new OperationCanceledException(cancellation); }
                    opened.Fields.Preview.Text = SessionMetadataReview.Disclosure + "\n\nOriginal question:\n"
                        + review.OriginalQuestion + "\n\nComplete frozen result:\n" + review.Preview;
                    metadataDecision = decision;
                    opened.Fields.Confirm.IsEnabled = true;
                });
                if (origin == RequestOrigin.ActivatedVoice)
                {
                    var reply = authority?.VoiceReply
                        ?? throw new InvalidOperationException("The original session disclosure voice reply is unavailable.");
                    using var replyCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                    var speech = Dispatcher.UIThread.InvokeAsync(() =>
                        reply(review.VoiceReadback(caller.Metadata?.Name.Value), Current, replyCancellation.Token));
                    try
                    {
                        var completed = await Task.WhenAny(speech, decision.Task);
                        if (ReferenceEquals(completed, speech))
                        {
                            var choice = await speech;
                            if (choice is null || !Current())
                            { decision.TrySetResult(SessionMetadataReview.Decision.Cancel); }
                            else
                            { decision.TrySetResult(choice.Value ? SessionMetadataReview.Decision.Confirm : SessionMetadataReview.Decision.Cancel); }
                        }
                    }
                    finally
                    {
                        await replyCancellation.CancelAsync();
                        await speech;
                    }
                }
                return await decision.Task.WaitAsync(cancellation);
            }
            var receipt = await (conversation ?? throw new InvalidOperationException("The canonical conversation host is unavailable."))
                .SubmitSessionMetadataAsync(caller, new(Guid.Parse(subject!)), question, origin, Current, Present, token);
            activity?.Complete(receipt.Message.Outcome == Kora.Core.Dependencies.ModelTurnOutcome.Succeeded
                ? HostOperationOutcome.Completed : receipt.Message.Outcome == Kora.Core.Dependencies.ModelTurnOutcome.Cancelled
                    ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                opened.Fields.Clear();
                if (!Current()) { return; }
                opened.Fields.Status.Text = "Caller terminal: " + receipt.Message.Outcome + " / " + receipt.Message.Reason
                    + ". Retained in " + caller.Authority.SessionId.Value.ToString("D") + ". "
                    + SessionMetadataSnapshot.Scope;
                opened.Fields.Preview.Text = receipt.Message.AssistantResponse?.Body ?? string.Empty;
                if (origin == RequestOrigin.ActivatedVoice && receipt.Message.Outcome == Kora.Core.Dependencies.ModelTurnOutcome.Unavailable)
                {
                    opened.Fields.Status.Text = "A local model isn't available for this question. Choose an installed, running Ollama model in Settings, then ask again.";
                }
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || !Current())
        {
            activity?.Complete(HostOperationOutcome.Cancelled);
            opened.Fields.Clear();
            main.ReportHostInteractionFailure("The answer about session details was cancelled. Check the conversation before asking again.");
        }
        catch (Kora.Core.Conversation.ConversationSubmissionUnconfirmedException)
        {
            activity?.Complete(HostOperationOutcome.Unknown);
            opened.Fields.Clear();
            main.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} couldn't confirm that the answer about session details was saved. Check the conversation before asking again.");
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or ArgumentException or TimeoutException)
        {
            activity?.Complete(HostOperationOutcome.Failed);
            opened.Fields.Clear();
            main.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} couldn't answer the question about session details. Check the conversation before asking again.");
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                metadataDecision = null;
                opened.Fields.Confirm.IsEnabled = false;
            });
        }
    }

    private void RetireMetadataSubject(HostId<SessionIdentity> subject)
    {
        if (string.Equals(metadataSubject, subject.Value.ToString("D"), StringComparison.Ordinal)
            || string.Equals(metadataCaller, subject.Value.ToString("D"), StringComparison.Ordinal))
        { Dispatcher.UIThread.Invoke(RetireMetadataAnswer); }
    }

    private void RetireMetadataWorkSubject(HostId<SessionIdentity> subject)
    {
        if (string.Equals(metadataSubject, subject.Value.ToString("D"), StringComparison.Ordinal))
        { Dispatcher.UIThread.Invoke(RetireMetadataAnswer); }
    }

    private void RetireMetadataAnswer()
    {
        var opened = metadataWindow;
        metadataWindow = null;
        metadataCancellation?.Cancel();
        metadataDecision?.TrySetResult(SessionMetadataReview.Decision.Cancel);
        opened?.Fields.Clear();
        if (opened?.IsVisible == true) { opened.Close(); }
    }

    private async Task JoinMetadataOperationAsync()
    {
#pragma warning disable VSTHRD003 // Join this controller's exact metadata operation, including cancellation-ignoring dependencies.
        await metadataOperation;
#pragma warning restore VSTHRD003
    }

    private async Task JoinMetadataAsync()
    {
        RetireMetadataAnswer();
        await JoinMetadataOperationAsync();
        metadataCancellation?.Dispose();
        metadataCancellation = null;
        metadataSubject = null;
    }

    private void UnbindMetadataAnswer()
    {
        RetireMetadataAnswer();
        main.SessionMetadataRequested -= OpenMetadataCommandAsync;
        service.SessionMetadataChanging -= RetireMetadataSubject;
        service.SessionLifecycleChanged -= RetireMetadataSubject;
        service.SessionRetired -= RetireMetadataSubject;
        service.WorkOverviewInvalidated -= RetireMetadataWorkSubject;
    }
}
