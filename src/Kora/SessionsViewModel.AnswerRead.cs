using System.Diagnostics;

using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private ConversationMessage? selectedAnswerRecord;
    private CancellationTokenSource? answerReadCancellation;
    private string answerReadStatus = "Choose one of Kora's answers to hear it read aloud.";
    private long answerSelectionRevision;

    public ConversationMessage? SelectedAnswerRecord
    {
        get => selectedAnswerRecord;
        set
        {
            if (ReferenceEquals(selectedAnswerRecord, value)) { return; }
            ClearFailedRetry();
            CancelLocalRequestProfile();
            ClearExpiredOrdinary();
            CancelAnswerRead();
            selectedAnswerRecord = value is not null && ConversationMessages.Any(item => ReferenceEquals(item, value))
                ? value : null;
            Interlocked.Increment(ref answerSelectionRevision);
            NotifyAnswerRead();
        }
    }

    public bool CanReadSelectedAnswer => !closed && access.CanControl && CanReadConversation
        && answerReads is not null && answerReadCancellation is null
        && selectedAnswerRecord?.AssistantResponse is not null;
    public bool CanCancelAnswerRead => answerReadCancellation is not null;
    public string AnswerReadStatus => answerReadStatus;

    internal Func<CancellationToken, Task>? CaptureSelectedAnswerRead(Func<bool>? channelEligible = null)
    {
        if (!CanReadSelectedAnswer || selected is not { } target || selectedAnswerRecord is not { } source) { return null; }
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        var answerRevision = Interlocked.Read(ref answerSelectionRevision);
        var used = 0;
        bool Live() => !closed && access.CanControl && access.CanInspect && selected == target
            && access.ControlRevision == control && epoch == selectionEpoch
            && answerRevision == Interlocked.Read(ref answerSelectionRevision)
            && channelEligible?.Invoke() != false && ReferenceEquals(selectedAnswerRecord, source)
            && ConversationMessages.Any(item => ReferenceEquals(item, source));
        return async token =>
        {
            if (Interlocked.Exchange(ref used, 1) != 0 || !Live() || answerReadCancellation is not null
                || HostActivity.Current is null)
            {
                answerReadStatus = $"{AssistantNameDisplay.Current.Name} couldn't read that answer because the conversation changed. Choose the answer again.";
                NotifyAnswerRead();
                return;
            }
            var original = HostActivity.RequireCurrent().Request;
            ActivityLink[] links = HostActivity.Current?.Activity is { } cause ? [new(cause.Context)] : [];
            using var activity = HostActivity.BeginRoot(new(original.RequestId, target.Authority.SessionId,
                original.TaskId, original.Origin, original.InvocationId), HostActivityLayer.Desktop, HostOperation.Request, links);
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            answerReadCancellation = cancellation;
            NotifyAnswerRead();
            try
            {
                var result = await answerReads!.ReadOnceAsync(target, source,
                    () => Live() && !cancellation.IsCancellationRequested, cancellation.Token);
                if (!Live() || cancellation.IsCancellationRequested)
                { throw new OperationCanceledException("The exact retained answer presentation was retired."); }
                answerReadStatus = result;
                activity.Complete(HostOperationOutcome.Completed);
            }
            catch (OperationCanceledException)
            {
                answerReadStatus = "Reading stopped before the end.";
                activity.Complete(HostOperationOutcome.Cancelled);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
                or AggregateException)
            {
                Failure(logger, exception.GetType().Name);
                answerReadStatus = $"{AssistantNameDisplay.Current.Name} isn't sure the answer was read aloud. Check that speech is working in Settings, then try again.";
                activity.Complete(HostOperationOutcome.Failed);
            }
            finally
            {
                answerReadCancellation = null;
                NotifyAnswerRead();
            }
        };
    }

    public async Task ReadSelectedAnswerAsync()
    {
        if (CaptureSelectedAnswerRead() is not { } read) { await ReportAnswerReadUnavailable(); return; }
        if (HostActivity.HasScope)
        {
            await read(CancellationToken.None);
            return;
        }
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Request);
        await read(CancellationToken.None);
        activity.Complete(HostOperationOutcome.Completed);
    }

    private Task ReportAnswerReadUnavailable()
    {
        answerReadStatus = $"Choose one of {AssistantNameDisplay.Current.Name}'s answers in this session to hear it read aloud.";
        NotifyAnswerRead();
        return Task.CompletedTask;
    }

    public void CancelAnswerRead()
    {
        answerReadCancellation?.Cancel();
        Interlocked.Increment(ref answerSelectionRevision);
    }

    private void ClearAnswerRead()
    {
        CancelAnswerRead();
        selectedAnswerRecord = null;
        NotifyAnswerRead();
    }

    private void NotifyAnswerRead()
    {
        NotifyFailedRetry();
        if (selectedAnswerRecord is not null
            && !ConversationMessages.Any(item => ReferenceEquals(item, selectedAnswerRecord)))
        {
            CancelAnswerRead();
            selectedAnswerRecord = null;
        }
        OnPropertyChanged(nameof(SelectedAnswerRecord));
        OnPropertyChanged(nameof(CanReadSelectedAnswer));
        OnPropertyChanged(nameof(CanCancelAnswerRead));
        OnPropertyChanged(nameof(AnswerReadStatus));
    }
}
