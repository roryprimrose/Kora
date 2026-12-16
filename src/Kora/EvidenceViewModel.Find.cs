using Kora.Core.Context;
using Kora.Core.Diagnostics;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    internal void BindLiteralFindVoice(Kora.Application.ViewModels.MainViewModel host,
        Func<bool> focused, Func<bool> focusQuery, Action<SnapshotFindDirection> reveal)
    {
        host.BindLiteralFindVoice(this, new Kora.Application.Presentation.LiteralFindVoiceTarget(
            () => focused() && CanFind,
            (command, admitted) =>
            {
                if (!admitted()) { return Task.FromResult(false); }
                if (!focusQuery() || !admitted()) { return Task.FromResult(false); }
                if (command.Action == LiteralFindVoiceCommand.Operation.Clear) { ClearFind(); }
                else
                {
                    if (command.Action == LiteralFindVoiceCommand.Operation.First) { FindQuery = command.Literal!; }
                    if (!admitted()) { return Task.FromResult(false); }
                    reveal(command.Action switch
                    {
                        LiteralFindVoiceCommand.Operation.First => SnapshotFindDirection.First,
                        LiteralFindVoiceCommand.Operation.Next => SnapshotFindDirection.Next,
                        _ => SnapshotFindDirection.Previous,
                    });
                }
                return Task.FromResult(admitted());
            }));
    }

    private string findQuery = string.Empty;
    private string findStatus = string.Empty;
    private SnapshotLiteralSpan? findSelection;
    private SnapshotLiteralSpan? findAnchor;
    private long findRevision;

    public string FindQuery
    {
        get => findQuery;
        set
        {
            if (!EnsureFindAdmission()) { return; }
            if (!CanFind) { ClearFind(); return; }
            if (string.Equals(findQuery, value, StringComparison.Ordinal)) { return; }
            findQuery = value;
            RetireFind(clearQuery: false);
        }
    }

    public string FindStatus => findStatus;
    public static string FindQueryHint => $"Literal Find: max {LocalFileRetrievalPolicy.MaximumQueryCharacters} UTF-16 characters / "
        + $"{LocalFileRetrievalPolicy.MaximumQueryUtf8Bytes} UTF-8 bytes";
    public SnapshotLiteralSpan? FindSelection => findSelection;
    public string FindMatchText => findSelection is { } span ? resultText.Substring(span.Start, span.Length) : string.Empty;
    public bool HasFindSelection => findSelection is not null;
    public bool CanFind => CanQuery && page?.Status == EvidencePageStatus.Available
        && !page.Records.Any(record => record.ContentOmitted)
        && !HasUnavailableSource(page, currentQuery?.Source);
    public bool CanMoveFind => CanFind && findAnchor is not null;
    internal long FindRevision => findRevision;

    public void ClearFind() => RetireFind(clearQuery: true);

    public bool EnsureFindAdmission()
    {
        if (!closed && canInspect()) { RefreshIssueAdmission(); return true; }
        Clear("Diagnostic records were cleared because this view or private app access is no longer available. Open Diagnostics in the unlocked app, then choose Search for a fresh read.");
        Notify();
        return false;
    }

    public void FindLiteral(SnapshotFindDirection direction)
    {
        if (!EnsureFindAdmission()) { return; }
        var text = resultText;
        var literal = findQuery;
        var anchor = findAnchor;
        var admitted = CanFind;
        RetireFind(clearQuery: false);
        var revision = findRevision;
        if (!EnsureFindAdmission()) { return; }
        if (!admitted || !CanFind)
        {
            findStatus = "Find is unavailable until a complete Evidence page has been read successfully. Read an Evidence page first.";
            NotifyFind();
            return;
        }
        try
        {
            var match = SnapshotLiteralFind.Find(text, literal, direction, anchor);
            if (!IsFindCurrent(revision) || !ReferenceEquals(text, resultText)
                || !string.Equals(literal, findQuery, StringComparison.Ordinal)) { return; }
            findAnchor = match ?? (direction == SnapshotFindDirection.First ? null : anchor);
            findSelection = match;
            findStatus = match is null
                ? direction == SnapshotFindDirection.First ? "No literal match in this exact serialized Evidence page; not a retained-source or all-clear result."
                    : direction == SnapshotFindDirection.Next ? "End of forward direction; no wrap. Earlier matches may remain."
                        : "End of backward direction; no wrap. Later matches may remain."
                : $"One exact literal match: UTF-16 [{match.Start}, {match.Start + match.Length}); end exclusive. This page only.";
            NotifyFind();
            if (!IsFindCurrent(revision)) { return; }
        }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentOutOfRangeException)
        {
            if (!IsFindCurrent(revision)) { return; }
            findStatus = "Find cannot use this query. Enter nonempty, valid text on one line within the displayed limits, without control or format characters. Nothing was shortened.";
            Failure(logger, exception.GetType().Name);
            NotifyFind();
        }
    }

    internal bool IsFindCurrent(long revision) =>
        EnsureFindAdmission() && revision == findRevision && CanFind;

    internal void FindFocusFailed()
    {
        RetireFind(clearQuery: false);
        findStatus = "Literal Find focus unavailable; no selection or focus claimed.";
        Failure(logger, nameof(InvalidOperationException));
        NotifyFind();
    }

    private void RetireFind(bool clearQuery)
    {
        findRevision++;
        if (clearQuery) { findQuery = string.Empty; }
        findAnchor = null;
        findSelection = null;
        findStatus = string.Empty;
        NotifyFind();
    }

    private void NotifyFind()
    {
        OnPropertyChanged(nameof(FindQuery));
        OnPropertyChanged(nameof(FindStatus));
        OnPropertyChanged(nameof(FindSelection));
        OnPropertyChanged(nameof(FindMatchText));
        OnPropertyChanged(nameof(HasFindSelection));
        OnPropertyChanged(nameof(CanFind));
        OnPropertyChanged(nameof(CanMoveFind));
    }
}
