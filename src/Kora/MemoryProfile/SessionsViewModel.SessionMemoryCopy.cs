using Kora.Application.Memory;
using Kora.Core.Memory;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionMemoryCopyReview? sessionMemoryCopy;
    private MemoryContentClass? sessionMemoryCopyClass;
    public bool CanKeepSessionMemory => CanReadConversation && CanInspectMemory && !deviceProfileMemory
        && inspectedMemory is { Review: MemoryReviewState.Admitted, Retention: MemoryRetentionState.Enabled, Candidate: not null };
    public bool CanClassifySessionMemoryCopy => CanReadMemories && sessionMemoryCopy?.CanPropose == true;
    public bool CanProposeSessionMemoryCopy => CanClassifySessionMemoryCopy && sessionMemoryCopyClass is not null;
    public bool CanAcceptSessionMemoryCopy => CanReadMemories && sessionMemoryCopy?.CanAccept == true;
    public bool CanAdmitSessionMemoryCopy => CanReadMemories && sessionMemoryCopy?.CanAdmit == true;
    public string SessionMemoryCopyDescription => MemorySourceCurrent ? sessionMemoryCopy?.Description ?? string.Empty : string.Empty;
    public string ChatMemoryCopyReview
    {
        get
        {
            if (!MemorySourceCurrent || sessionMemoryCopy is not { Current: true } copy) { return string.Empty; }
            var destination = copy.Candidate is { Candidate: { } candidate } record
                ? $"\n\nCopy for this Windows account ({candidate.ContentClass}, {record.Review}):\n{candidate.Value}"
                : "\n\nChoose a new category. Don't copy secrets, credentials, health information, temporary tasks, inferred traits or model claims.";
            return "Other conversations on this Windows account can use the copy only after a separate review. "
                + "Nothing is sent to a model now. The original stays in this conversation. "
                + "Deleting this conversation or forgetting the original won't remove the copy. Turn it off or forget it separately.\n\n"
                + $"Original in this conversation ({copy.Source.Lineage.Origin}):\n{ChatMemoryReadback}{destination}";
        }
    }

    internal Func<bool> CaptureCopyStep()
    {
        var review = sessionMemoryCopy;
        var candidate = review?.Candidate;
        var classification = sessionMemoryCopyClass;
        var current = CaptureSessionMemoryCopyPresentation();
        return () => current() && ReferenceEquals(review, sessionMemoryCopy)
            && ReferenceEquals(candidate, review?.Candidate) && classification == sessionMemoryCopyClass;
    }
    public MemoryContentClass? SessionMemoryCopyClass
    {
        get => sessionMemoryCopyClass;
        set
        {
            if (notifying || !CanClassifySessionMemoryCopy) { return; }
            sessionMemoryCopyClass = value;
            NotifySessionMemoryCopy();
        }
    }

    public Task KeepSessionMemoryAsync() => RunConversationAsync(async (target, live) =>
    {
        CancelSessionMemoryCopy();
        var source = inspectedMemory;
        if (deviceProfileMemory || source is null || selectedMemory?.Id != source.Id.Value
            || !MemorySourceCurrent || memories is null)
        { throw new InvalidOperationException("Select and inspect ONE current reviewed Session memory first."); }
        var epoch = memoryEpoch;
        bool Current() => live() && access.CanControl && !deviceProfileMemory && memoryEpoch == epoch
            && inspectedMemory == source && MemorySourceCurrent;
        sessionMemoryCopy = await memories.InspectSessionCopyAsync(target, source, Current, lifetime.Token);
        conversationStatus = "Check the memory and how long a device copy is kept, below. "
            + "Choose a category, then propose the copy.";
    }, requireOriginalInput: true);

    public Task ProposeSessionMemoryCopyAsync() => RunSessionMemoryCopyAsync(MemoryOperation.Propose);
    public Task AcceptSessionMemoryCopyAsync() => RunSessionMemoryCopyAsync(MemoryOperation.Review);
    public Task AdmitSessionMemoryCopyAsync() => RunSessionMemoryCopyAsync(MemoryOperation.Admit);

    private Task RunSessionMemoryCopyAsync(MemoryOperation operation) => RunConversationAsync(async (_, _) =>
    {
        var review = sessionMemoryCopy ?? throw new InvalidOperationException("Inspect the exact scope change first.");
        var result = operation switch
        {
            MemoryOperation.Propose => await memories!.ProposeSessionCopyAsync(review,
                sessionMemoryCopyClass ?? throw new InvalidOperationException("Choose a fresh classification explicitly."), lifetime.Token),
            MemoryOperation.Review => await memories!.ReviewSessionCopyAsync(review, true, lifetime.Token),
            _ => await memories!.AdmitSessionCopyAsync(review, lifetime.Token),
        };
        conversationStatus = result.Outcome != MemoryOutcome.Succeeded
            ? $"{AssistantNameDisplay.Current.Name} couldn't copy the memory (" + result.Outcome + ", " + result.Reason + "). Check your device memories before trying again."
            : operation == MemoryOperation.Admit
                ? string.Empty
                : operation == MemoryOperation.Propose
                    ? "Check the proposed device memory below, then accept it and save it."
                    : "Accepted but not saved yet. Save it, or cancel.";
        if (result.Outcome != MemoryOutcome.Succeeded || operation == MemoryOperation.Admit) { CancelSessionMemoryCopy(); }
    }, requireOriginalInput: true);

    internal Func<bool> CaptureSessionMemoryCopyPresentation()
    {
        var epoch = memoryEpoch;
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        return () => MemorySourceCurrent && !deviceProfileMemory && memoryEpoch == epoch
            && selectionEpoch == selection && access.ControlRevision == control;
    }

    internal void ReportSessionMemoryCopyPresentationFailure(Exception exception)
    {
        Failure(logger, exception.GetType().Name);
        if (closed || !access.CanInspect) { return; }
        conversationStatus += $" {AssistantNameDisplay.Current.Name} couldn't show the memory copy. Check your device memories to see whether it was saved.";
        NotifyConversation();
    }

    public void CancelSessionMemoryCopy(bool reportCancellation = false)
    {
        sessionMemoryCopy?.Dispose();
        sessionMemoryCopy = null;
        sessionMemoryCopyClass = null;
        NotifySessionMemoryCopy();
        if (reportCancellation && !closed && access.CanInspect)
        {
            conversationStatus = "Memory copy cancelled. If it was already saving, check your device memories.";
            NotifyConversation();
        }
    }

    private void NotifySessionMemoryCopy()
    {
        if (sessionMemoryCopy is { Current: false })
        {
            sessionMemoryCopy.Dispose();
            sessionMemoryCopy = null;
            sessionMemoryCopyClass = null;
        }
        OnPropertyChanged(nameof(CanKeepSessionMemory));
        OnPropertyChanged(nameof(CanClassifySessionMemoryCopy));
        OnPropertyChanged(nameof(CanProposeSessionMemoryCopy));
        OnPropertyChanged(nameof(CanAcceptSessionMemoryCopy));
        OnPropertyChanged(nameof(CanAdmitSessionMemoryCopy));
        OnPropertyChanged(nameof(SessionMemoryCopyDescription));
        OnPropertyChanged(nameof(ChatMemoryCopyReview));
        OnPropertyChanged(nameof(SessionMemoryCopyClass));
    }
}
