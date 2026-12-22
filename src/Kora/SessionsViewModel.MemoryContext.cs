using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using Kora.Application.Memory;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Core.Memory;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionMemoryContext? memoryContextWorkflow;
    private SessionMemoryContextReview? memoryContextReview;
    private MemorySummary[] memoryContextSelection = [];
    private string memoryContextRequest = string.Empty;
    private string memoryContextOutcome = string.Empty;

    public string MemoryContextOutcome => MemorySourceCurrent ? memoryContextOutcome : string.Empty;

    public IReadOnlyList<MemorySummary> MemoryContextSelection => MemorySourceCurrent ? memoryContextSelection : [];
    public string MemoryContextRequest
    {
        get => MemorySourceCurrent ? memoryContextRequest : string.Empty;
        set
        {
            if (notifying || !CanReadMemories || !MemorySourceCurrent || conversationBusy
                || string.Equals(value, memoryContextRequest, StringComparison.Ordinal)) { return; }
            RetireMemoryContext(clearSelection: false);
            memoryContextRequest = value;
            NotifyMemoryContext();
        }
    }
    public bool CanReviewMemoryContext => CanCompose && MemorySourceCurrent && memoryContextSelection.Length > 0
        && !string.IsNullOrWhiteSpace(memoryContextRequest);
    public bool CanConfirmMemoryContext => CanCompose && MemorySourceCurrent && memoryContextReview?.Current == true;
    public bool CanCancelMemoryContext => memoryContextReview is not null || memoryContextSelection.Length > 0;
    public string ChatMemoryReview
    {
        get
        {
            if (!MemorySourceCurrent || memoryContextReview is not { Current: true } review) { return string.Empty; }
            var records = review.Records;
            if (records.IsEmpty) { return string.Empty; }
            var scope = deviceProfileMemory ? "this Windows account" : "this conversation";
            var text = new StringBuilder(records.Length == 1 ? "Use this memory from " : $"Use these {records.Length} memories from ")
                .Append(scope).Append(" for one answer on this device, without tools or other sources. ")
                .Append("Your question and the result stay in this conversation. This review expires after two minutes.");
            for (var index = 0; index < records.Length; index++)
            {
                var candidate = records[index].Candidate!;
                text.Append("\n\n").Append(index + 1).Append(". ").Append(candidate.ContentClass).Append(":\n").Append(candidate.Value);
            }
            return text.Append("\n\nQuestion:\n").Append(review.UserRequest).ToString();
        }
    }

    private static bool EligibleAccountChoice(MemorySummary row) => row.Scope.Kind == MemoryScopeKind.DeviceProfile
        && row.Review == MemoryReviewState.Admitted && row.Retention == MemoryRetentionState.Enabled;
    internal IReadOnlyList<MemorySummary> AccountQuestionChoices => !deviceProfileMemory ? [] : [.. MemoryRecords.Where(EligibleAccountChoice)];
    public bool HasAccountQuestionChoices => deviceProfileMemory && MemoryRecords.Any(EligibleAccountChoice);

    internal void RetireChatMemoryAnswer()
    {
        RetireMemoryContext(clearSelection: false);
        NotifyMemoryContext();
    }

    internal Func<Task> CaptureChatMemoryAnswer()
    {
        var expected = memoryContextReview;
        return () => ReferenceEquals(expected, memoryContextReview) && CanConfirmMemoryContext
            ? ConfirmMemoryContextAsync() : Task.CompletedTask;
    }
    public string MemoryContextDetail
    {
        get
        {
            var review = memoryContextReview;
            if (!MemorySourceCurrent || review?.Current != true) { return string.Empty; }
            var text = new StringBuilder("Review complete values, classifications, exact Session or Device-profile scope and request below. "
                + "Confirm authorizes ONE local-only tool-free turn. No other memory/history/attachments, remembering or hosted transmission. "
                + "The original request and genuine final answer or HOST failure follow conversation retention; "
                + "selected source bodies are not copied into retained conversation history.\n");
            foreach (var record in review.Records)
            {
                text.AppendLine("Classification: " + record.Candidate!.ContentClass + "; scope: " + record.Scope.Kind);
                text.AppendLine(JsonSerializer.Serialize(new { record.Scope, record.Candidate }));
            }
            return text.AppendLine("Complete request:").Append(review.UserRequest).ToString();
        }
    }

    public void SelectMemoryContext(IReadOnlyList<MemorySummary> selection)
    {
        if (notifying || !CanReadMemories || !MemorySourceCurrent || conversationBusy) { return; }
        RetireMemoryContext();
        if (selection.Count > ModelContextEnvelope.MaximumEvidenceItems
            || selection.Any(row => !MemoryRecords.Contains(row)))
        { status = "Choose up to 16 memories from the list."; }
        else { memoryContextSelection = selection.ToArray(); }
        NotifyMemoryContext();
    }

    public Task ReviewMemoryContextAsync() => RunConversationAsync(async (target, live) =>
    {
        if (!MemorySourceCurrent || memoryContextSelection.Any(row => !MemoryRecords.Contains(row)))
        { throw new InvalidOperationException("Refresh and explicitly select exact session memory metadata."); }
        var management = memories ?? throw new InvalidOperationException("Memory management is unavailable.");
        var workflow = memoryContextWorkflow ??= deviceProfileMemory
            ? management.CreateDeviceProfileContextWorkflow() : management.CreateContextWorkflow();
        memoryContextReview?.Dispose();
        memoryContextReview = null;
        var review = await workflow.ReviewAsync(target, memoryContextSelection, memoryContextRequest, live, lifetime.Token);
        memoryContextReview = review;
        review.Retired += () => Dispatcher.UIThread.Post(NotifyMemoryContext);
        conversationStatus = "Check the memories you chose and your message, then confirm to send or cancel. "
            + "This check expires after two minutes.";
    }, requireOriginalInput: deviceProfileMemory);

    public Task ConfirmMemoryContextAsync() => RunConversationAsync(async (_, live) =>
    {
        var review = memoryContextReview ?? throw new InvalidOperationException("Review the exact memory and request first.");
        var workflow = memoryContextWorkflow ?? throw new InvalidOperationException("Memory context is unavailable.");
        try
        {
            var receipt = await conversation!.SubmitMemoryContextAsync(workflow, review, live, lifetime.Token);
            if (!live()) { throw new OperationCanceledException("The original memory presentation changed."); }
            PublishConversationCompletion(receipt.Message);
            memoryContextRequest = string.Empty;
            memoryContextOutcome = receipt.Message.AssistantResponse is { } answer
                ? $"{AssistantNameDisplay.Current.Name}\n" + answer.Body
                : $"{AssistantNameDisplay.Current.Name} didn't answer (" + receipt.Message.Outcome + ", " + receipt.Message.Reason + ").";
            conversationStatus = receipt.Message.AssistantResponse is null
                ? $"{AssistantNameDisplay.Current.Name} didn't answer this message (" + receipt.Message.Outcome + ", " + receipt.Message.Reason + ")."
                : string.Empty;
        }
        finally { RetireMemoryContext(clearOutcome: false); }
    }, submission: true, requireOriginalInput: deviceProfileMemory);

    public void CancelMemoryContext()
    {
        RetireMemoryContext();
        conversationStatus = "Cancelled. If your message was already sent, it stays in the conversation.";
        NotifyMemoryContext();
        NotifyConversation();
    }

    private void RetireMemoryContext(bool clearSelection = true, bool clearOutcome = true)
    {
        memoryContextWorkflow?.Retire();
        memoryContextReview?.Dispose();
        memoryContextReview = null;
        if (clearSelection) { memoryContextSelection = []; }
        if (clearOutcome) { memoryContextOutcome = string.Empty; }
    }

    private void ClearMemoryContext()
    {
        RetireMemoryContext();
        memoryContextWorkflow?.Dispose();
        memoryContextWorkflow = null;
        memoryContextRequest = string.Empty;
    }

    private void NotifyMemoryContext()
    {
        foreach (var name in new[] { nameof(MemoryContextSelection), nameof(MemoryContextRequest),
            nameof(MemoryContextDetail), nameof(ChatMemoryReview), nameof(HasAccountQuestionChoices), nameof(MemoryContextOutcome), nameof(CanReviewMemoryContext),
            nameof(CanConfirmMemoryContext), nameof(CanCancelMemoryContext) })
        { OnPropertyChanged(name); }
    }
}
