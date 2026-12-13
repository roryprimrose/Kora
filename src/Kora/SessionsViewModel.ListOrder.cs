using System.Collections.Immutable;

using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionListPageOrder listPageOrder;
    private ImmutableArray<SessionWorkspaceEntry> orderedListPage = [];
    private long listPageControlRevision;
    private long listPageOrderRevision;

    public IReadOnlyList<SessionListPageOrder> ListPageOrders { get; } = Enum.GetValues<SessionListPageOrder>();
    public string ListPageOrderScope =>     "Sorts only the search results on this page, not your full session list. "
            + "Source keeps the order they were found in. Unnamed sessions are listed last, "
        + "and sessions with the same name are ordered by ID. "
            + "Sorting isn't saved, and Next page continues in the original order.";
    public bool CanOrderListPage => CanRead && !refreshingWork && !conversationBusy
        && listSearchMode && listSearch is not null && sessions?.Records == listSearch.Records
        && listPageControlRevision == access.ControlRevision;
    public SessionListPageOrder ListPageOrder
    {
        get => listPageOrder;
        set
        {
            if (notifying || !CanOrderListPage) { return; }
            try
            {
                var projection = SessionListPageOrdering.Apply(listSearch!.Records, value);
                orderedListPage = projection;
                listPageOrder = value;
                listPageOrderRevision++;
                status = string.Empty;
            }
            catch (InvalidDataException exception)
            {
                InvalidateListSearch();
                status = "This session page could not be sorted. The cause is unknown. Search again to load a fresh page; no sorted result is confirmed.";
                Failure(logger, exception.GetType().Name);
            }
            Notify();
        }
    }

    public void ClearListPageOrder() => ListPageOrder = SessionListPageOrder.Source;

    private void NotifyListPageOrder()
    {
        OnPropertyChanged(nameof(ListPageOrder));
        OnPropertyChanged(nameof(CanOrderListPage));
    }
}
