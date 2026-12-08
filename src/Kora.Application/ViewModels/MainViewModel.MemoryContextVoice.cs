using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Memory;
using Kora.Core.Storage;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private MemoryContextVoiceCapture? memoryContextVoice;
    public event Func<MemoryContextVoiceCapture, Task<bool>>? MemoryContextVoiceRequested;

    public sealed class MemoryContextVoiceCapture : IDisposable
    {
        private readonly Func<bool> admitted;
        private Func<bool>? current;
        private Func<Task<ConversationSubmissionReceipt?>>? confirm;
        private Action? retire;
        private bool disposed;

        internal MemoryContextVoiceCapture(SessionWorkspaceEntry target, IReadOnlyList<MemorySummary> selection,
            string question, Func<bool> admitted)
        {
            Target = target;
            Selection = selection;
            Question = question;
            this.admitted = admitted;
        }

        public SessionWorkspaceEntry Target { get; }
        public IReadOnlyList<MemorySummary> Selection { get; private set; }
        public string Question { get; private set; }
        public bool IsAdmitted => !disposed && admitted();
        public bool IsCurrent => IsAdmitted && current?.Invoke() == true;

        public bool TryBind(Func<bool> isCurrent, Func<Task<ConversationSubmissionReceipt?>> submit, Action dispose)
        {
            if (current is not null || !IsAdmitted || !isCurrent()) { return false; }
            current = isCurrent;
            confirm = submit;
            retire = dispose;
            Question = string.Empty;
            Selection = [];
            return true;
        }

        internal Task<ConversationSubmissionReceipt?> ConfirmAsync()
        {
            if (!IsCurrent) { throw new InvalidOperationException("The reviewed memory answer is no longer current."); }
            return confirm!();
        }

        public void Dispose()
        {
            var release = retire;
            disposed = true;
            retire = null;
            current = null;
            confirm = null;
            Question = string.Empty;
            Selection = [];
            release?.Invoke();
        }
    }

    private void ClearMemoryContextVoice()
    {
        memoryContextVoice?.Dispose();
        memoryContextVoice = null;
    }

    private async Task ReviewMemoryContextVoiceAsync(MemoryCommand command, RequestOrigin origin, Func<bool> admitted)
    {
        var snapshot = memoryNumberedSnapshot;
        if (origin != RequestOrigin.ActivatedVoice || snapshot is null || !snapshot.IsCurrent()
            || command.AnswerRows.Count == 0 || command.AnswerRows.Any(number => number < 1 || number > snapshot.Rows.Count))
        { throw new InvalidOperationException("Request memory list selected, then choose its current numbers by activated voice."); }
        var rows = command.AnswerRows.Select(number => snapshot.Rows[number - 1]).ToArray();
        if (rows.Any(row => row.Summary.Scope != MemoryScope.Session(snapshot.Selection.Target.Authority.SessionId)
            || row.Summary.Review != MemoryReviewState.Admitted || row.Summary.Retention != MemoryRetentionState.Enabled))
        { throw new InvalidOperationException("Choose only enabled admitted Session memories."); }
        bool Current() => admitted() && ReferenceEquals(snapshot, memoryNumberedSnapshot) && snapshot.IsCurrent()
            && memoryCommands!.ControlRevision == snapshot.ControlRevision;
        await ValidateMemoryCopySnapshotAsync(snapshot, origin, Current);
        var capture = new MemoryContextVoiceCapture(snapshot.Selection.Target, rows.Select(row => row.Summary).ToArray(),
            command.Question!, Current);
        memoryContextVoice = capture;
        var prepared = false;
        await OnFileAnswerUiAsync(async () =>
        {
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), capture.Target.Authority.SessionId,
                new(Guid.NewGuid()), origin), HostActivityLayer.Application, HostOperation.Request);
            var handler = MemoryContextVoiceRequested;
            if (handler is not null) { prepared = await handler(capture); }
            activity.Complete(prepared ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
        });
        if (!prepared || !capture.IsCurrent)
        { throw new InvalidOperationException("The selected conversation could not prepare a current memory answer review."); }
        var readback = snapshot.Selection.Readback + " Memory answer. " + rows.Length + " chosen memories. "
            + string.Join(" ", command.AnswerRows.Select((number, index) =>
                "Row " + number + ". Classification " + rows[index].ContentClass + ". Session scope."))
            + " LOCAL ONLY, NO TOOLS. Single use within two minutes of review. "
            + "Selected source bodies are not copied into retained conversation history. "
            + "Your request and answer follow this conversation's retention. An answer is not guaranteed. "
            + "Memory values and your question are not spoken.";
        await ReviewSelectedMemoryChoiceAsync(command with { Question = null, AnswerRows = [] }, origin, snapshot, readback,
            () => Current() && capture.IsCurrent, capture);
    }

    private async Task CompleteMemoryContextVoiceAsync(MemoryContextVoiceCapture capture, Func<bool> current)
    {
        try
        {
            var snapshot = memoryNumberedSnapshot!;
            await ValidateMemoryCopySnapshotAsync(snapshot, RequestOrigin.ActivatedVoice, current);
            ConversationSubmissionReceipt? receipt = null;
            await OnFileAnswerUiAsync(async () =>
            {
                using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), capture.Target.Authority.SessionId,
                    new(Guid.NewGuid()), RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request);
                receipt = await capture.ConfirmAsync();
                activity.Complete(receipt is null ? HostOperationOutcome.Failed : HostOperationOutcome.Completed);
            });
            if (!capture.IsAdmitted) { return; }
            Transcript = "Reviewed memory answer; read the outcome in the selected conversation.";
            ShowInformation(receipt?.Message.AssistantResponse is null ? "Memory answer not confirmed." : "Memory answer completed.",
                receipt is null ? $"{AssistantName} couldn't confirm this memory answer. Check the original conversation before trying again."
                    : receipt.Message.AssistantResponse is null
                        ? $"{AssistantName} did not answer. Read the outcome in the original conversation."
                        : $"{AssistantName} answered. Read it in the original conversation.");
        }
        finally { ClearSelectedMemoryChoice(); }
    }
}
