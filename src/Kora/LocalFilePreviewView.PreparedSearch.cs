using Avalonia.Controls;
using Avalonia.Threading;
using Kora.Application.Presentation;
using Kora.Core.Context;

namespace Kora;

internal sealed partial class LocalFilePreviewView
{
    private Func<bool>? isSearchCurrent;
    private ComboBox? searchModes;
    private Func<Func<bool>, Task<LocalFileSearchResult?>>? preparedSearch;

    internal async Task<LocalFileSearchResult?> SearchPreparedAsync(string query, Func<bool> current)
    {
        if (!current() || !PrepareSearch(query) || preparedSearch is not { } execute) { return null; }
        return await execute(current);
    }

    private static async Task<LocalFileSearchResult?> ExecuteSearchAsync(TextBox query, TextBlock results, ListBox rows,
        LocalFileSearchSelection selection,
        Func<string, LocalFileRetrievalMode, CancellationToken, Task<LocalFileSearchResult>> search,
        Func<bool> current, Action clearResults)
    {
        clearResults();
        var result = await selection.Run(query.Text ?? string.Empty, search, current);
        if (result is null || !selection.IsCurrent(result, current)) { return null; }
        results.Text = $"Outcome: {result.Outcome} / observed: {LocalTimeDisplay.Format(result.ObservedAt)}\n"
            + $"Policy: {result.PolicyVersion}; source observation is admission, not a current-path refresh.\n"
            + $"Matching chunks: {result.MatchingChunks}; returned: {result.Citations.Count}; truncated: {result.Truncated}\n"
            + "OR ranking: unique matched terms, frequency capped at 16 per term, then canonical file order and source offset. "
            + "Locations are 1-based UTF-16 columns, exclusive end; CRLF is one newline. No semantic answer.";
        rows.ItemsSource = result.Outcome == LocalFileSearchOutcome.Matched ? result.Citations : null;
        return result;
    }

    internal bool PrepareSearch(string query)
    {
        if (!Dispatcher.UIThread.CheckAccess() || !IsNativePresented || queryBox is null || searchResults is null
            || searchModes is null || isSearchCurrent?.Invoke() != true)
        {
            return false;
        }
        // Text/mode edits only invalidate pending results; preparation itself never runs retrieval.
        searchModes.SelectedIndex = 0;
        queryBox.Text = null;
        queryBox.Text = query;
        searchSelection!.Invalidate();
        searchResults.Text = "PREPARED / REVIEW NEEDED. No search has run. Review this exact revision and click Search separately.";
        FocusSearch();
        return true;
    }
}
