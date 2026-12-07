using System.Globalization;

using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private string conversationQuery = string.Empty;
    private ConversationSearchRole conversationRole;
    private string conversationSubmittedFrom = string.Empty;
    private string conversationSubmittedThrough = string.Empty;
    private HostTaskState? conversationTaskState;
    private ConversationSearchPage? conversationSearchPage;
    private CancellationTokenSource? conversationSearchCancellation;
    private long conversationSearchEpoch;
    private bool conversationSearchBusy;
    private SessionWorkspaceEntry? conversationSearchTarget;
    private SessionWorkspaceEntry? conversationSearchDetailTarget;
    private long conversationSearchControlRevision;
    private string? conversationSearchStatus;

    public string ConversationQuery
    {
        get => conversationQuery;
        set
        {
            if (closed || !access.CanInspect) { return; }
            InvalidateConversationSearch();
            conversationQuery = value;
            conversationSearchTarget = selected;
            conversationSearchControlRevision = access.ControlRevision;
            conversationSearchStatus = string.Empty;
            NotifyConversationSearch();
        }
    }
    public string ConversationSearchStatus => conversationSearchStatus ?? $"Search this conversation. Choose {AssistantNameDisplay.Current.Name}'s answers to search those instead of your messages.";
    public string ConversationSubmittedFrom
    {
        get => conversationSubmittedFrom;
        set => EditConversationDate(ref conversationSubmittedFrom, value);
    }
    public string ConversationSubmittedThrough
    {
        get => conversationSubmittedThrough;
        set => EditConversationDate(ref conversationSubmittedThrough, value);
    }
    public IReadOnlyList<ConversationTaskStateOption> ConversationTaskStates { get; } =
        [new(null), .. Enum.GetValues<HostTaskState>().Select(value => new ConversationTaskStateOption(value))];
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "WFO2000",
        Justification = "The binding uses an immutable value-equal option reflecting the current filter, not stable object identity.")]
    public ConversationTaskStateOption ConversationTaskStateChoice
    {
        get => new(conversationTaskState);
        set
        {
            if (closed || !access.CanInspect || value is null || conversationTaskState == value.Value) { return; }
            conversationTaskState = value.Value;
            RetireConversationFilter();
        }
    }

    private void EditConversationDate(ref string field, string value)
    {
        if (closed || !access.CanInspect || string.Equals(field, value, StringComparison.Ordinal)) { return; }
        field = value;
        RetireConversationFilter();
    }

    private void RetireConversationFilter()
    {
        InvalidateConversationSearch();
        conversationSearchTarget = selected;
        conversationSearchControlRevision = access.ControlRevision;
        conversationSearchStatus = string.Empty;
        NotifyConversationSearch();
    }

    private void ResetConversationFilters()
    {
        conversationSubmittedFrom = string.Empty;
        conversationSubmittedThrough = string.Empty;
        conversationTaskState = null;
    }

    private static ConversationRangeFilter ParseConversationDates(string from, string through)
    {
        try { return ConversationRangeFilter.Parse(string.Empty, string.Empty, from, through); }
        catch (InvalidDataException exception)
        { throw new ArgumentException("Submitted date bounds require ordered canonical UTC timestamps.", nameof(from), exception); }
    }

    public IReadOnlyList<ConversationSearchRole> ConversationRoles { get; } = Enum.GetValues<ConversationSearchRole>();
    public ConversationSearchRole ConversationRole
    {
        get => conversationRole;
        set
        {
            if (closed || !access.CanInspect || conversationRole == value) { return; }
            InvalidateConversationSearch();
            conversationRole = value;
            conversationSearchTarget = selected;
            conversationSearchControlRevision = access.ControlRevision;
            conversationSearchStatus = string.Empty;
            NotifyConversationSearch();
        }
    }
    public IReadOnlyList<ConversationMessage> ConversationSearchMessages => conversationSearchPage?.Messages ?? [];
    public bool CanSearchConversation => CanReadConversation && !conversationSearchBusy;
    public bool CanNextConversationSearch => CanSearchConversation && conversationSearchPage?.Next is not null;
    public bool CanCancelConversationSearch => conversationSearchBusy;

    public void ClearConversationSearch()
    {
        InvalidateConversationSearch();
        conversationQuery = string.Empty;
        conversationRole = ConversationSearchRole.All;
        ResetConversationFilters();
        conversationSearchTarget = null;
        conversationSearchStatus = string.Empty;
        NotifyConversationSearch();
    }

    private void InvalidateConversationSearch()
    {
        conversationSearchEpoch++;
        conversationSearchCancellation?.Cancel();
        conversationSearchPage = null;
        if (conversationSearchDetailTarget is { } detailTarget)
        {
            conversationSearchDetailTarget = null;
            revokeConversationDetails?.Invoke(detailTarget.Authority.SessionId);
        }
    }

    public async Task SearchConversationAsync(bool next = false)
    {
        if (!CanSearchConversation) { return; }
        var target = RequireSelected();
        var selection = selectionEpoch;
        var revision = access.ControlRevision;
        var query = conversationQuery;
        var role = conversationRole;
        var submittedFrom = conversationSubmittedFrom;
        var submittedThrough = conversationSubmittedThrough;
        var taskState = conversationTaskState;
        conversationSearchTarget = target;
        conversationSearchControlRevision = revision;
        var cursor = next ? conversationSearchPage?.Next : null;
        InvalidateConversationSearch();
        var epoch = conversationSearchEpoch;
        bool Live() => !closed && access.CanInspect && access.ControlRevision == revision
            && selectionEpoch == selection && selected == target && conversationSearchEpoch == epoch;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        conversationSearchCancellation = cancellation;
        conversationSearchBusy = true;
        conversationSearchStatus = "Searching…";
        NotifyConversationSearch();
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
            new(Guid.NewGuid()), Kora.Core.Hosting.RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        try
        {
            if (next && cursor is null) { throw new ArgumentException("CursorMismatch", nameof(next)); }
            var range = ParseConversationDates(submittedFrom, submittedThrough);
            var result = await conversation!.SearchAsync(target.Authority.SessionId, query, cursor,
                ConversationSearchPage.DefaultRecords, cancellation.Token, role, new(TaskState: taskState), range);
            cancellation.Token.ThrowIfCancellationRequested();
            if (!Live() || result.Session != target.Authority)
            { throw new OperationCanceledException("Exact private conversation search was revoked."); }
            conversationSearchPage = result;
            conversationSearchStatus = result.Messages.Length != 0 ? string.Empty
                : result.Next is not null ? "No matches yet. Choose Next to keep searching." : "No matches found.";
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (Live())
            {
                conversationSearchPage = null;
                if (exception is not ArgumentException and not OperationCanceledException)
                {
                    InvalidateConversationSearch();
                    conversationQuery = string.Empty;
                    conversationRole = ConversationSearchRole.All;
                    ResetConversationFilters();
                    conversationSearchTarget = null;
                }
                conversationSearchStatus = exception switch
                {
                    ArgumentException => $"{AssistantNameDisplay.Current.Name} can't search for that. Use up to 32 words (no more than 256 characters), and make sure the start date is before the end date. Then search again.",
                    ConversationSnapshotChangedException => $"The conversation changed while {AssistantNameDisplay.Current.Name} was searching. Search again.",
                    OperationCanceledException => "Search stopped.",
                    _ => $"{AssistantNameDisplay.Current.Name} couldn't search this conversation. Select the session again, then search again.",
                };
            }
            else if (conversationSearchEpoch == epoch) { ClearConversationSearch(); }
            Failure(logger, exception.GetType().Name);
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
        finally
        {
            conversationSearchBusy = false;
            conversationSearchCancellation = null;
            NotifyConversationSearch();
        }
    }

    private void NotifyConversationSearch()
    {
        if (conversationSearchTarget is { } target
            && (closed || !access.CanInspect || access.ControlRevision != conversationSearchControlRevision || selected != target))
        {
            InvalidateConversationSearch();
            conversationQuery = string.Empty;
            conversationRole = ConversationSearchRole.All;
            ResetConversationFilters();
            conversationSearchTarget = null;
            conversationSearchStatus = "The conversation changed, so the search was cleared. Search again.";
        }
        foreach (var name in new[] { nameof(ConversationQuery), nameof(ConversationRole),
            nameof(ConversationSubmittedFrom), nameof(ConversationSubmittedThrough), nameof(ConversationTaskStateChoice),
            nameof(ConversationSearchStatus), nameof(ConversationSearchMessages),
            nameof(CanSearchConversation), nameof(CanNextConversationSearch), nameof(CanCancelConversationSearch) })
        { OnPropertyChanged(name); }
    }

    internal sealed record ConversationTaskStateOption(HostTaskState? Value)
    {
        public override string ToString() => Value?.ToString() ?? "Any";
    }
}
