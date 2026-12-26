using System.Globalization;
using System.Text.Json;

using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class AttachmentCatalogueViewModel(
    Func<SessionAttachmentQuery, string?, Func<bool>, CancellationToken, Task<SessionAttachmentPage>> read,
    Func<SessionAttachmentSummary, Func<bool>, CancellationToken, Task> navigate,
    ISessionWorkspaceAccess access, Func<bool> admitted, ILogger<AttachmentCatalogueViewModel> logger) : ObservableObject, IDisposable
{
    private readonly HostRequest viewer = HostRequest.Create(RequestOrigin.LocalUi);
    private SessionAttachmentPage? page;
    private IReadOnlyList<SessionAttachmentSummary> visibleRecords = [];
    private AttachmentPageOrderChoice? pageOrder = new(SessionAttachmentPageOrder.Source, "Saved order");
    private bool notifying;
    private SessionAttachmentSummary? selected;
    private string selectedDetails = string.Empty;
    private AdmittedMetadataFindState? metadataFind;
    private CancellationTokenSource? operation;
    private bool includeRemoved;
    private SessionAttachmentFilter filter;
    private string mediaType = "All";
    private AttachmentCopyStatusChoice copyStatus = new(null);
    private string minimumBytesText = string.Empty;
    private string maximumBytesText = string.Empty;
    private AttachmentCatalogueMode mode;
    private string queryText = string.Empty;
    private bool disposed;
    private bool synchronizingAuthority;
    // Set after admission loss has cleared the observation, so regained admission refreshes bindings exactly once.
    private bool unavailableRevoked;
    private string busyStatus = string.Empty;
    private long epoch;
    private long controlRevision = access.ControlRevision;
    private string status = NotLoadedStatus;
    internal event Action<SessionAttachmentSummary>? SelectionRevoked;

    internal const string NotLoadedStatus = "No attachments are shown yet. Choose Search to list saved attachment details. "
        + "Searching shows details only; it doesn't open or read your files.";
    internal const string UnavailableStatus = "Attachments can't be listed while this view is hidden or Kora can't confirm access "
        + "to your conversations. Show the Attachments view again, then choose Search.";
    private const string RevokedReason = "The list was cleared because this view was hidden or your conversations changed.";
    private const string SearchAgain = " Choose Search to list attachments again.";

    public IReadOnlyList<SessionAttachmentSummary> Records => visibleRecords;
    public bool HasRecords => visibleRecords.Count > 0;
    public IReadOnlyList<AttachmentPageOrderChoice> PageOrders { get; } =
        [new(SessionAttachmentPageOrder.Source, "Saved order"),
            new(SessionAttachmentPageOrder.RetainedBytesAscending, "Smallest first"),
            new(SessionAttachmentPageOrder.RetainedBytesDescending, "Largest first")];
    public bool CanOrderPage => CanEdit && page is not null;
    public string PageOrderHint => "Sorting changes only the attachments on this page by size, without searching again. "
        + "Attachments without a size stay last. Sorting clears your selection.";
    public AttachmentPageOrderChoice? PageOrder
    {
        get => pageOrder;
        set
        {
            SynchronizeAuthority();
            if (notifying || !CanOrderPage || pageOrder == value || page is not { } source) { return; }
            epoch++;
            operation?.Cancel();
            RetireSelection();
            SynchronizeAuthority();
            if (!ReferenceEquals(page, source)) { return; }
            pageOrder = value;
            try
            {
                // New presentation identities reject delayed callbacks from the retired native list.
                visibleRecords = [.. SessionAttachmentPageOrdering.Apply(source, RequirePageOrder()).Select(row => row with { })];
                status = "This page is sorted again without a new search. Select an attachment to see its details.";
            }
            catch (InvalidDataException exception)
            {
                visibleRecords = [];
                status = "This page couldn't be sorted, so nothing is shown. Choose Clear sorting, then choose Search.";
                Failure(logger, exception.GetType().Name);
            }
            Notify();
        }
    }
    public void ClearPageOrder() => PageOrder = PageOrders[0];
    private SessionAttachmentPageOrder RequirePageOrder()
    {
        if (pageOrder is not { Value: var order } || !Enum.IsDefined(order))
        { throw new InvalidDataException("Choose a defined loaded-page order; no fallback or read."); }
        return order;
    }
    public SessionAttachmentSummary? SelectedRecord => selected;
    public string SelectedDetails
    {
        get
        {
            SynchronizeAuthority();
            return selectedDetails;
        }
    }
    public string MetadataFindQuery
    {
        get => CurrentFind()?.Query ?? string.Empty;
        set
        {
            var find = CurrentFind();
            if (find is not null && string.Equals(find.Query, value, StringComparison.Ordinal)) { return; }
            find?.Edit(value);
            NotifyFind();
        }
    }
    public string MetadataFindStatus => CurrentFind()?.Status ?? string.Empty;
    public string MetadataFindMatch => CurrentFind()?.ExactMatch ?? string.Empty;
    public bool CanFindMetadata => CurrentFind()?.Available == true;
    public bool CanNavigateMetadataFind => CurrentFind()?.CanNavigate == true;
    public bool HasMetadataFindMatch => CurrentFind()?.Match is not null;

    private AdmittedMetadataFindState? CurrentFind()
    {
        SynchronizeAuthority();
        metadataFind?.CheckAdmission();
        return metadataFind;
    }

    public void FindMetadata(SnapshotFindDirection direction)
    {
        CurrentFind()?.Find(direction);
        NotifyFind();
    }

    public void ClearMetadataFind()
    {
        CurrentFind()?.Clear();
        NotifyFind();
    }

    internal void MetadataFindFocusUnavailable()
    {
        CurrentFind()?.ReportFocusUnavailable();
        NotifyFind();
    }
    public string Status => disposed ? string.Empty
        : !CanEdit ? UnavailableStatus
        : operation is not null ? busyStatus
        : InputProblem() ?? status;
    public string FilterSummary
    {
        get
        {
            var parts = new List<string> { mode == AttachmentCatalogueMode.ExactId ? "one session ID" : "all conversations" };
            if (filter != SessionAttachmentFilter.All) { parts.Add("session state " + filter); }
            parts.Add(includeRemoved ? "removed attachments included" : "removed attachments hidden");
            if (!string.Equals(mediaType, "All", StringComparison.Ordinal)) { parts.Add("file type " + mediaType); }
            if (copyStatus?.Status is { } copy) { parts.Add("copy status " + copy); }
            if (minimumBytesText.Length > 0) { parts.Add("at least " + minimumBytesText + " bytes"); }
            if (maximumBytesText.Length > 0) { parts.Add("at most " + maximumBytesText + " bytes"); }
            if (pageOrder is { Value: not SessionAttachmentPageOrder.Source } order) { parts.Add("page sorted " + order.Label.ToLowerInvariant()); }
            return "Filters in use: " + string.Join(", ", parts) + ".";
        }
    }
    public bool CanEdit => !disposed && access.CanInspect && admitted();
    public bool CanEditId => CanEdit && mode == AttachmentCatalogueMode.ExactId;
    public bool CanRead => CanEdit && operation is null;
    public bool CanSearch => CanRead && InputProblem() is null;
    public bool CanNext => CanSearch && page?.Next is not null;
    public bool CanCancel => !disposed && operation is not null;
    public bool CanNavigate => CanRead && selected?.CopyStatus == AttachmentCopyStatus.Confirmed;
    public bool HasInvalidMinimumBytes => !TryBytes(minimumBytesText, out _);
    public bool HasInvalidMaximumBytes => !TryBytes(maximumBytesText, out _)
        || TryBytes(minimumBytesText, out var minimum) && TryBytes(maximumBytesText, out var maximum) && minimum > maximum;
    public bool HasInvalidQueryText => mode == AttachmentCatalogueMode.ExactId && queryText.Length > 0
        && !SessionListSearch.IsValid(SessionListSearchKind.ExactId, SessionListFilter.All, queryText);
    public IReadOnlyList<AttachmentCatalogueMode> Modes { get; } = Enum.GetValues<AttachmentCatalogueMode>();
    public IReadOnlyList<SessionAttachmentFilter> Filters { get; } = Enum.GetValues<SessionAttachmentFilter>();
    public IReadOnlyList<string> MediaTypes { get; } = ["All", LocalFileMediaType.PlainText, LocalFileMediaType.Markdown];
    public IReadOnlyList<AttachmentCopyStatusChoice> CopyStatuses { get; } =
        [new(null), .. Enum.GetValues<AttachmentCopyStatus>().Select(value => new AttachmentCopyStatusChoice(value))];
    public AttachmentCopyStatusChoice CopyStatus
    {
        get => copyStatus;
        set
        {
            if (!CanEdit || copyStatus == value) { return; }
            InvalidateQuery();
            copyStatus = value;
            Notify();
        }
    }
    public string MinimumBytesText
    {
        get => minimumBytesText;
        set
        {
            if (!CanEdit || string.Equals(minimumBytesText, value, StringComparison.Ordinal)) { return; }
            InvalidateQuery();
            minimumBytesText = value;
            Notify();
        }
    }
    public string MaximumBytesText
    {
        get => maximumBytesText;
        set
        {
            if (!CanEdit || string.Equals(maximumBytesText, value, StringComparison.Ordinal)) { return; }
            InvalidateQuery();
            maximumBytesText = value;
            Notify();
        }
    }
    private SessionAttachmentQuery CopyAndBytesQuery()
    {
        if (copyStatus is null) { throw new InvalidDataException("Choose Any or a defined copy status."); }
        return new(copyStatus: copyStatus.Status, minimumStoredBytes: OptionalUnsignedDecimal.Parse(minimumBytesText),
            maximumStoredBytes: OptionalUnsignedDecimal.Parse(maximumBytesText));
    }
    private static bool TryBytes(string text, out long? value)
    {
        try { value = OptionalUnsignedDecimal.Parse(text); }
        catch (InvalidDataException) { value = null; return false; }
        return value is null or (>= 0 and <= LocalFilePolicy.MaximumBytes);
    }

    // The single owner of search-input validity; every message names the visible control and its accepted values.
    private string? InputProblem()
    {
        if (pageOrder is null || !Enum.IsDefined(pageOrder.Value))
        { return "The page order isn't valid. Choose Clear sorting, then choose Search."; }
        if (!Enum.IsDefined(filter)) { return "Choose a session state from the list before searching."; }
        if (!ValidMediaType) { return "Choose a file type from the list before searching."; }
        if (copyStatus is null || copyStatus.Status is { } copy && !Enum.IsDefined(copy))
        { return "Choose a copy status from the list before searching."; }
        if (mode == AttachmentCatalogueMode.ExactId && !SessionListSearch.IsValid(SessionListSearchKind.ExactId, SessionListFilter.All, queryText))
        {
            return queryText.Length == 0
                ? "Enter a session ID, or set Search by to All conversations, then choose Search."
                : "That session ID isn't valid. Enter it in lowercase with hyphens, like 0f8fad5b-d9cb-469f-a165-70867728950e, "
                    + "or set Search by to All conversations.";
        }
        var largest = LocalFilePolicy.MaximumBytes.ToString(CultureInfo.InvariantCulture);
        if (!TryBytes(minimumBytesText, out var minimum))
        { return "Smallest size must be a whole number of bytes from 0 to " + largest + ", or empty for any size."; }
        if (!TryBytes(maximumBytesText, out var maximum))
        { return "Largest size must be a whole number of bytes from 0 to " + largest + ", or empty for any size."; }
        return minimum > maximum ? "Smallest size can't be more than Largest size. Change one of them, then choose Search." : null;
    }
    public string MediaType
    {
        get => mediaType;
        set
        {
            if (!CanEdit || string.Equals(mediaType, value, StringComparison.Ordinal)) { return; }
            InvalidateQuery();
            mediaType = value;
            Notify();
        }
    }
    private bool ValidMediaType => string.Equals(mediaType, "All", StringComparison.Ordinal) || LocalFileMediaType.IsCanonical(mediaType);
    public SessionAttachmentFilter Filter
    {
        get => filter;
        set
        {
            if (!CanEdit || filter == value) { return; }
            InvalidateQuery();
            filter = value;
            Notify();
        }
    }
    public AttachmentCatalogueMode Mode
    {
        get => mode;
        set
        {
            if (!CanEdit || !Enum.IsDefined(value) || mode == value) { return; }
            InvalidateQuery();
            mode = value;
            Notify();
        }
    }
    public string QueryText
    {
        get => queryText;
        set
        {
            if (!CanEdit || string.Equals(queryText, value, StringComparison.Ordinal)) { return; }
            InvalidateQuery();
            queryText = value;
            Notify();
        }
    }
    public bool IncludeRemoved
    {
        get => includeRemoved;
        set
        {
            if (!CanEdit || includeRemoved == value) { return; }
            InvalidateQuery();
            includeRemoved = value;
            Notify();
        }
    }

    public void Select(SessionAttachmentSummary? summary)
    {
        SynchronizeAuthority();
        if (notifying || !CanRead || summary is not null && !Records.Any(row => ReferenceEquals(row, summary))) { return; }
        var previous = selected;
        RetireFind();
        selected = summary;
        selectedDetails = string.Empty;
        if (summary is not null)
        {
            var details = JsonSerializer.SerializeToNode(summary)!.AsObject();
            if (summary.CopyStatus == AttachmentCopyStatus.Unavailable)
            { details.Remove(nameof(SessionAttachmentSummary.StoredBytes)); }
            selectedDetails = details.ToJsonString();
            var originalEpoch = epoch;
            var originalControl = access.ControlRevision;
            metadataFind = new(selectedDetails, () => CanRead && epoch == originalEpoch
                && access.ControlRevision == originalControl && ReferenceEquals(selected, summary));
        }
        if (previous is not null && !ReferenceEquals(previous, summary)) { SelectionRevoked?.Invoke(previous); }
        Notify();
    }

    public Task Refresh(bool next = false) => CanSearch
        ? RefreshCore(next, RequestOrigin.LocalUi, static () => true, false)
        : Task.CompletedTask;

    internal Task Search(RequestOrigin origin, Func<bool> originalAdmission)
    {
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || HostActivity.RequireCurrent().Request.Origin != origin || !CanSearch || !originalAdmission())
        { throw new InvalidOperationException("Original catalogue search or visible filters are unavailable."); }
        return RefreshCore(false, origin, originalAdmission, true);
    }

    private Task RefreshCore(bool next, RequestOrigin origin, Func<bool> originalAdmission, bool reportFailure) => Run(async (current, token) =>
    {
        var order = RequirePageOrder();
        if (!ValidMediaType) { throw new InvalidDataException("Unknown or noncanonical exact media-type filter."); }
        var bounds = CopyAndBytesQuery();
        var query = new SessionAttachmentQuery(includeRemoved,
            mode == AttachmentCatalogueMode.Browse ? null : queryText, filter,
            exactMediaType: string.Equals(mediaType, "All", StringComparison.Ordinal) ? null : mediaType,
            copyStatus: bounds.CopyStatus, minimumStoredBytes: bounds.MinimumStoredBytes,
            maximumStoredBytes: bounds.MaximumStoredBytes);
        var cursor = next ? page?.Next ?? throw new InvalidOperationException("Refresh before Next.") : null;
        Clear();
        var result = await read(query, cursor, current, token);
        result.Validate();
        if (result.Query != query) { throw new InvalidDataException("The attachment page does not match the original native query."); }
        if (!current()) { throw new OperationCanceledException("Private metadata observation was revoked."); }
        visibleRecords = SessionAttachmentPageOrdering.Apply(result, order);
        page = result;
        status = ResultStatus(result, query, next);
    }, origin, originalAdmission, reportFailure, SearchWording);

    private static readonly RunWording SearchWording = new("Searching saved attachments. Choose Stop loading to cancel.",
        "Kora couldn't read the saved attachment list, so nothing is shown. This doesn't mean there are no attachments. "
            + "The cause isn't known. Choose Search to read the list again.",
        "The search took too long, so Kora stopped it and nothing is shown. This doesn't mean there are no attachments. "
            + "Choose Search to try again.",
        "The search stopped because this view was hidden or access changed, so nothing is shown. Choose Search to start again.",
        "The search stopped before it finished, so nothing is shown. The cause isn't known. Choose Search to start again.");

    private static readonly RunWording NavigateWording = new("Opening the attachment. Choose Stop loading to cancel.",
        "Kora couldn't open that attachment. It may have been removed or changed since the list was shown. "
            + "Choose Search to update the list.",
        "Opening the attachment took too long, so Kora stopped and cleared the list. Nothing was opened. "
            + "Choose Search to list attachments again, then open it again.",
        "Opening the attachment stopped because this view was hidden or access changed, so the list was cleared. "
            + "Choose Search to list attachments again.",
        "Opening the attachment stopped before it finished, so the list was cleared. The cause isn't known. "
            + "Choose Search to list attachments again.");

    private sealed record RunWording(string Busy, string Failed, string TimedOut, string AccessChanged, string Stopped);

    private static string ResultStatus(SessionAttachmentPage result, SessionAttachmentQuery query, bool next)
    {
        var count = result.Records.Length;
        var shown = count == 1 ? "Showing 1 attachment." : "Showing " + count.ToString(CultureInfo.InvariantCulture) + " attachments.";
        if (result.AuthorityValidationPending)
        { return "Kora is still checking permissions for saved attachments, so none are shown yet. Choose Next page to continue checking."; }
        if (result.Next is not null)
        {
            return count > 0 ? shown + " More may exist. Choose Next page to keep looking."
                : "No matches on this page, but more saved attachments remain to check. Choose Next page to keep looking.";
        }
        if (count > 0) { return shown + (next ? " This is the last page." : " There are no more pages."); }
        if (next) { return "No more matches. This is the last page. Choose Search to start again from the first page."; }
        if (query.ExactId is not null)
        { return "No attachments were found for that session ID with these filters. Check the ID and filters, then choose Search."; }
        var filtered = query.Filter != SessionAttachmentFilter.All || query.ExactMediaType is not null || query.CopyStatus is not null
            || query.MinimumStoredBytes is not null || query.MaximumStoredBytes is not null;
        return filtered ? "No attachments match these filters. Change the filters in More filters and sorting, then choose Search."
            : query.IncludeRemoved ? "There are no saved attachments."
            : "There are no saved attachments. Removed attachments are hidden; select Include removed attachments, then choose Search to show them.";
    }

    public Task Navigate() => Run(async (current, token) =>
    {
        var exact = selected ?? throw new InvalidOperationException("Select a confirmed exact retained slot.");
        bool Original() => current() && selected == exact;
        await navigate(exact, Original, token);
        if (!Original()) { throw new OperationCanceledException("The original exact navigation selection was revoked."); }
        status = "Opened the attachment in its conversation. The conversation wasn't resumed.";
    }, wording: NavigateWording);

    private async Task Run(Func<Func<bool>, CancellationToken, Task> action,
        RequestOrigin origin = RequestOrigin.LocalUi, Func<bool>? originalAdmission = null, bool reportFailure = false,
        RunWording? wording = null)
    {
        ArgumentNullException.ThrowIfNull(wording);
        if (!CanRead)
        {
            if (reportFailure) { throw new InvalidOperationException("The catalogue is busy or unavailable."); }
            return;
        }
        RetireFind();
        var originalEpoch = epoch;
        var control = access.ControlRevision;
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        busyStatus = wording.Busy;
        bool Current() => !disposed && epoch == originalEpoch && !cancellation.IsCancellationRequested
            && access.CanInspect && access.ControlRevision == control && admitted() && originalAdmission?.Invoke() != false;
        var request = new HostRequest(viewer.RequestId, viewer.SessionId, viewer.TaskId, origin);
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Request);
        Notify();
        try
        {
            await action(Current, cancellation.Token);
            if (!Current()) { throw new OperationCanceledException("Private attachment catalogue admission changed."); }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException exception)
        {
            if (epoch == originalEpoch) { Clear(); }
            // An explicit stop, filter change or revocation has already advanced the epoch and set its own status.
            if (!disposed && epoch == originalEpoch)
            {
                status = exception is AttachmentCatalogueTimeoutException ? wording.TimedOut
                    : !Current() ? wording.AccessChanged : wording.Stopped;
            }
            activity.Complete(HostOperationOutcome.Cancelled);
            if (reportFailure) { throw; }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (epoch == originalEpoch) { Clear(); }
            if (!disposed && epoch == originalEpoch)
            { status = exception is StorageLeaseTimeoutException ? wording.TimedOut : wording.Failed; }
            Failure(logger, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
            if (reportFailure) { throw; }
        }
        finally
        {
            operation = null;
            SynchronizeAuthority();
            Notify();
        }
    }

    public void Cancel() => Revoke("Search stopped and the list was cleared.");

    public void ClearQuery()
    {
        if (!CanEdit) { return; }
        InvalidateQuery();
        pageOrder = PageOrders[0];
        mode = AttachmentCatalogueMode.Browse;
        queryText = string.Empty;
        Notify();
    }

    private void InvalidateQuery()
    {
        epoch++;
        operation?.Cancel();
        Clear();
        status = "Filters changed. Choose Search to update the list.";
    }

    internal void PrepareExactSession(Guid sessionId)
    {
        var text = sessionId.ToString("D");
        if (!CanEdit || !SessionListSearch.IsValid(SessionListSearchKind.ExactId, SessionListFilter.All, text))
        { throw new InvalidOperationException("Exact metadata query preparation is unavailable."); }
        InvalidateQuery();
        mode = AttachmentCatalogueMode.ExactId;
        queryText = text;
        status = "Session ID added to the search. Nothing has been searched yet. Check the other filters too, because they all apply, "
            + "then choose Search. Adding the ID doesn't open that conversation, give access to it or show that it has attachments.";
        Notify();
    }

    internal void PreparationUnavailable()
    {
        if (disposed) { return; }
        InvalidateQuery();
        status = "Kora couldn't put the session ID in the Session ID box, so nothing was searched. "
            + "Check the filters in More filters and sorting, then choose Search.";
        Notify();
    }

    internal void SynchronizeAuthority()
    {
        if (disposed || synchronizingAuthority) { return; }
        var changed = controlRevision != access.ControlRevision;
        var editable = CanEdit;
        if (!changed && editable != unavailableRevoked) { return; }
        synchronizingAuthority = true;
        try
        {
            controlRevision = access.ControlRevision;
            if (changed || !editable) { Revoke(); }
            unavailableRevoked = !editable;
            // Regained admission must refresh command bindings captured while unavailable, without reading.
            if (!changed && editable) { Notify(); }
        }
        finally { synchronizingAuthority = false; }
    }

    internal void Revoke() => Revoke(RevokedReason);

    private void Revoke(string reason)
    {
        if (disposed) { return; }
        var observed = page is not null || operation is not null || selected is not null;
        var drafts = pageOrder != PageOrders[0] || mode != AttachmentCatalogueMode.Browse || queryText.Length > 0
            || copyStatus != CopyStatuses[0] || minimumBytesText.Length > 0 || maximumBytesText.Length > 0;
        epoch++;
        operation?.Cancel();
        Clear();
        pageOrder = PageOrders[0];
        mode = AttachmentCatalogueMode.Browse;
        queryText = string.Empty;
        copyStatus = CopyStatuses[0];
        minimumBytesText = string.Empty;
        maximumBytesText = string.Empty;
        if (observed || drafts)
        {
            const string Reset = "The session ID, copy status, size and sorting filters";
            status = (observed ? reason + (drafts ? " " + Reset + " were also reset." : string.Empty)
                : Reset + " were reset because this view was hidden or your conversations changed.") + SearchAgain;
        }
        unavailableRevoked = !CanEdit;
        Notify();
    }

    private void Clear()
    {
        page = null;
        visibleRecords = [];
        RetireSelection();
    }

    private void RetireSelection()
    {
        RetireFind();
        selectedDetails = string.Empty;
        var previous = selected;
        selected = null;
        if (previous is not null) { SelectionRevoked?.Invoke(previous); }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        epoch++;
        operation?.Cancel();
        Clear();
        pageOrder = PageOrders[0];
        status = string.Empty;
        includeRemoved = false;
        filter = SessionAttachmentFilter.All;
        mediaType = "All";
        copyStatus = CopyStatuses[0];
        minimumBytesText = string.Empty;
        maximumBytesText = string.Empty;
        mode = AttachmentCatalogueMode.Browse;
        queryText = string.Empty;
        Notify();
    }

    private void Notify()
    {
        notifying = true;
        try
        {
            NotifyFind();
            OnPropertyChanged(nameof(PageOrder));
            OnPropertyChanged(nameof(CanOrderPage));
            OnPropertyChanged(nameof(Records));
            OnPropertyChanged(nameof(SelectedRecord));
            OnPropertyChanged(nameof(SelectedDetails));
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(CanEdit));
            OnPropertyChanged(nameof(CanEditId));
            OnPropertyChanged(nameof(CanRead));
            OnPropertyChanged(nameof(CanSearch));
            OnPropertyChanged(nameof(CanNext));
            OnPropertyChanged(nameof(CanCancel));
            OnPropertyChanged(nameof(CanNavigate));
            OnPropertyChanged(nameof(IncludeRemoved));
            OnPropertyChanged(nameof(Filter));
            OnPropertyChanged(nameof(MediaType));
            OnPropertyChanged(nameof(CopyStatus));
            OnPropertyChanged(nameof(MinimumBytesText));
            OnPropertyChanged(nameof(MaximumBytesText));
            OnPropertyChanged(nameof(Mode));
            OnPropertyChanged(nameof(QueryText));
            OnPropertyChanged(nameof(HasRecords));
            OnPropertyChanged(nameof(FilterSummary));
            OnPropertyChanged(nameof(HasInvalidMinimumBytes));
            OnPropertyChanged(nameof(HasInvalidMaximumBytes));
            OnPropertyChanged(nameof(HasInvalidQueryText));
        }
        finally { notifying = false; }
    }

    private void RetireFind()
    {
        metadataFind?.Dispose();
        metadataFind = null;
    }

    private void NotifyFind()
    {
        OnPropertyChanged(nameof(MetadataFindQuery));
        OnPropertyChanged(nameof(MetadataFindStatus));
        OnPropertyChanged(nameof(MetadataFindMatch));
        OnPropertyChanged(nameof(CanFindMetadata));
        OnPropertyChanged(nameof(CanNavigateMetadataFind));
        OnPropertyChanged(nameof(HasMetadataFindMatch));
    }
}
