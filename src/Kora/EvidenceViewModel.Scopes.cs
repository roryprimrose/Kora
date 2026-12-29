using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.Storage;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    internal sealed record ScopeChoice(string Label, HostId<SessionIdentity>? Session = null, bool Application = false,
        bool Archived = false, bool IsHeading = false, bool Contextual = false)
    {
        public override string ToString() => Label;
    }

    private static readonly ScopeChoice AllActivity = new("All activity");
    private static readonly ScopeChoice ApplicationActivity = new("Application only", Application: true);
    private static readonly ScopeChoice ActiveSessions = new("Active sessions", IsHeading: true);
    private static readonly ScopeChoice ArchivedSessions = new("Done sessions", IsHeading: true);
    private readonly List<ScopeChoice> scopes = [AllActivity, ApplicationActivity];
    private SessionWorkspaceService? scopeReader;
    private readonly Lock scopeNameGate = new();
    private readonly Dictionary<HostId<SessionIdentity>, SessionName> scopeNames = [];
    private long scopeNameRevision;
    private long? scopeNameAccessRevision;
    private SessionListSearchCursor? scopeAfter;
    private bool scopeLoaded;
    private long? scopeInventoryAccessRevision;
    private bool readingScopes;
    private string scopeSearch = string.Empty;
    private ScopeChoice selectedScope = AllActivity;
    public IEnumerable<ScopeChoice> ScopeChoices
    {
        get
        {
            if (closed || !canInspect() || !ScopeInventoryCurrent)
            {
                yield return AllActivity;
                yield return ApplicationActivity;
                yield break;
            }
            var matching = scopes.Where(choice => choice.Session is null || choice.Contextual
                || choice.Label.Contains(scopeSearch, StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach (var choice in matching.Where(choice => choice.Session is null || choice.Contextual)) { yield return choice; }
            foreach (var archived in new[] { false, true })
            {
                var group = matching.Where(choice => choice.Session is not null && !choice.Contextual && choice.Archived == archived).ToArray();
                if (group.Length == 0) { continue; }
                yield return archived ? ArchivedSessions : ActiveSessions;
                foreach (var choice in group) { yield return choice; }
            }
        }
    }
    public string ScopeSearch
    {
        get => scopeSearch;
        set
        {
            if (string.Equals(scopeSearch, value, StringComparison.Ordinal)) { return; }
            scopeSearch = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ScopeChoices));
            OnPropertyChanged(nameof(ScopeChoicesStatus));
        }
    }
    public ScopeChoice SelectedScope
    {
        get => selectedScope;
        set
        {
            if (value is null || value.IsHeading || !scopes.Contains(value) || selectedScope == value) { return; }
            selectedScope = value;
            ApplicationOnly = value.Application;
            SessionFilter = value.Session?.Value.ToString("D") ?? string.Empty;
            OnPropertyChanged();
        }
    }
    public bool CanLoadMoreScopes => !readingScopes && scopeReader is not null && (!scopeLoaded || scopeAfter is not null);
    public bool HasScopeLoadAction => scopeReader is not null && (!scopeLoaded || scopeAfter is not null);
    public string ScopeLoadLabel => scopeLoaded ? "Load more sessions" : "Load sessions";
    public string ScopeChoicesStatus => readingScopes ? "Loading session choices..."
        : !ScopeChoices.Any(choice => choice.Session is not null && !choice.Contextual && !choice.IsHeading)
            ? !string.IsNullOrEmpty(scopeSearch)
                ? CanLoadMoreScopes ? $"No matching sessions loaded. Clear Search sessions or choose {ScopeLoadLabel} to look for more."
                    : "No matching sessions. Clear Search sessions to see all choices."
                : scopeReader is null ? "Session choices are unavailable here. Choose All activity or Application only."
                : CanLoadMoreScopes ? $"No sessions loaded. Choose {ScopeLoadLabel} to see more choices."
                : "No sessions are listed. Choose All activity or Application only."
            : string.Empty;
    private bool ScopeInventoryCurrent => !scopeLoaded || scopeInventoryAccessRevision == accessRevision?.Invoke();

    internal Func<bool> CaptureScopeAdmission()
    {
        var revision = accessRevision?.Invoke();
        long names;
        lock (scopeNameGate) { names = scopeNameRevision; }
        return () =>
        {
            if (closed || !canInspect() || !ScopeCurrent() || !ScopeInventoryCurrent || revision != accessRevision?.Invoke()) { return false; }
            lock (scopeNameGate) { return names == scopeNameRevision; }
        };
    }

    internal bool TryChooseScope(ScopeChoice choice)
    {
        if (!EnsurePresentationAdmission() || choice.IsHeading || !scopes.Any(owned => ReferenceEquals(owned, choice))) { return false; }
        SelectedScope = choice;
        return true;
    }
    internal void BindScopes(SessionWorkspaceService reader)
    {
        if (scopeReader is not null) { throw new InvalidOperationException("Session choices are already bound."); }
        scopeReader = reader;
        reader.SessionListChanged += OnScopeListChanged;
        reader.SessionMetadataChanging += OnScopeNameChanging;
        reader.SessionRetired += OnScopeNameChanging;
        NotifyScopeChoices();
    }
    private void UnbindScopes()
    {
        if (scopeReader is null) { return; }
        scopeReader.SessionListChanged -= OnScopeListChanged;
        scopeReader.SessionMetadataChanging -= OnScopeNameChanging;
        scopeReader.SessionRetired -= OnScopeNameChanging;
    }
    private void OnScopeListChanged(object? sender, EventArgs args) => InvalidateScopeInventory();
    private void OnScopeNameChanging(HostId<SessionIdentity> session) => InvalidateScopeInventory();
    private void InvalidateScopeInventory()
    {
        InvalidateScopeNames();
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { ResetScopeInventory(); }
        else { Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (!closed) { ResetScopeInventory(); } }); }
    }
    private void ResetScopeInventory()
    {
        scopes.Clear();
        scopes.Add(AllActivity);
        scopes.Add(ApplicationActivity);
        scopeAfter = null;
        scopeLoaded = false;
        SynchronizeScopeChoice();
        OnPropertyChanged(nameof(CanLoadMoreScopes));
        OnPropertyChanged(nameof(ScopeLoadLabel));
        NotifyScopeChoices();
    }
    private void InvalidateScopeNames()
    {
        lock (scopeNameGate) { scopeNames.Clear(); scopeNameRevision++; }
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { NotifyScopeChoices(); }
        else { Avalonia.Threading.Dispatcher.UIThread.Post(NotifyScopeChoices); }
    }
    internal string RecordStatement(EvidenceRecord record)
    {
        var statement = ActivityDisplay.Statement(record, StartingAudit);
        if (record.Audit?.ActionId is not ("session.retention.archive" or "session.retention.delete")) { return statement; }
        SessionName? name = null;
        if (!closed && canInspect() && ScopeCurrent() && ActivityDisplay.AffectedConversation(record) is { } affected)
        {
            lock (scopeNameGate)
            {
                if (scopeNameAccessRevision == accessRevision?.Invoke()) { scopeNames.TryGetValue(affected, out name); }
            }
        }
        if (SessionName.IsPlaceholder(name) || name is null)
        {
            return string.Equals(record.Audit.ActionId, "session.retention.archive", StringComparison.Ordinal)
                ? statement : statement + " The conversation name is unavailable.";
        }
        return statement + " Current name: " + name.Value + ".";
    }
    internal Task LoadInitialScopesAsync() => !scopeLoaded ? LoadScopesAsync() : Task.CompletedTask;

    private void ClearScopes()
    {
        InvalidateScopeNames();
        scopes.Clear();
        scopes.Add(AllActivity);
        scopes.Add(ApplicationActivity);
        scopeAfter = null;
        scopeLoaded = false;
        scopeSearch = string.Empty;
        selectedScope = AllActivity;
        OnPropertyChanged(nameof(ScopeSearch));
        OnPropertyChanged(nameof(ScopeChoices));
        OnPropertyChanged(nameof(SelectedScope));
        OnPropertyChanged(nameof(CanLoadMoreScopes));
        OnPropertyChanged(nameof(ScopeLoadLabel));
        NotifyScopeChoices();
    }

    private void SynchronizeScopeChoice()
    {
        if (ApplicationOnly) { selectedScope = ApplicationActivity; }
        else if (Guid.TryParseExact(SessionFilter, "D", out var id) && id != Guid.Empty)
        {
            var session = new HostId<SessionIdentity>(id);
            selectedScope = scopes.FirstOrDefault(choice => choice.Session == session)
                ?? new ScopeChoice("Selected conversation; load sessions to check its current name", session, Contextual: true);
            if (!scopes.Contains(selectedScope)) { scopes.Add(selectedScope); }
        }
        else { selectedScope = AllActivity; }
        OnPropertyChanged(nameof(SelectedScope));
        OnPropertyChanged(nameof(ScopeChoices));
        OnPropertyChanged(nameof(ScopeChoicesStatus));
    }

    internal async Task LoadScopesAsync()
    {
        if (!CanLoadMoreScopes || !canInspect() || closed) { return; }
        var revision = accessRevision?.Invoke();
        long nameRevision;
        lock (scopeNameGate) { nameRevision = scopeNameRevision; }
        using var activity = HostActivity.BeginRoot(viewer, HostActivityLayer.Desktop, HostOperation.Evidence);
        readingScopes = true;
        NotifyScopeChoices();
        try
        {
            var result = await scopeReader!.SearchListAsync(SessionListSearchKind.Browse, SessionListFilter.All,
                string.Empty, scopeAfter, SessionPage<SessionWorkspaceEntry>.MaximumRecords, lifetime.Token);
            if (closed || !canInspect() || revision != accessRevision?.Invoke())
            { throw new OperationCanceledException("Session scope inspection retired."); }
            lock (scopeNameGate)
            {
                if (nameRevision != scopeNameRevision)
                { throw new OperationCanceledException("Session choices changed during inspection."); }
            }
            foreach (var entry in result.Records)
            {
                var name = entry.Metadata?.Name.Value ?? SessionName.Default;
                var choice = new ScopeChoice(name, entry.Authority.SessionId, Archived: !entry.Authority.IsActive);
                var existing = scopes.FindIndex(item => item.Session == choice.Session);
                if (existing < 0) { scopes.Add(choice); }
                else { scopes[existing] = choice; }
                lock (scopeNameGate)
                {
                    if (scopeNameRevision == nameRevision && entry.Metadata is { } metadata)
                    {
                        scopeNames[entry.Authority.SessionId] = metadata.Name;
                        scopeNameAccessRevision = revision;
                    }
                }
            }
            scopeAfter = result.Next;
            scopeInventoryAccessRevision = revision;
            scopeLoaded = true;
            SynchronizeScopeChoice();
            OnPropertyChanged(nameof(ScopeChoices));
            OnPropertyChanged(nameof(ScopeLoadLabel));
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            if (!closed && canInspect() && revision == accessRevision?.Invoke()) { ResetScopeInventory(); }
            else { ClearScopes(); }
            activity.Complete(HostOperationOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SearchFailure(logger, SearchStage.Read, Source, false, exception.GetType().Name);
            if (closed || !canInspect() || revision != accessRevision?.Invoke()) { ClearScopes(); }
            status = exception is StorageLeaseTimeoutException
                ? $"Session choices couldn't be loaded because saved records are still in use. Choose {ScopeLoadLabel} to read them again."
                : $"Session choices couldn't be loaded. Choose {ScopeLoadLabel} to read them again; no names were substituted.";
            Notify();
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            readingScopes = false;
            NotifyScopeChoices();
        }
    }

    private void NotifyScopeChoices()
    {
        OnPropertyChanged(nameof(ScopeChoices));
        OnPropertyChanged(nameof(ScopeChoicesStatus));
        OnPropertyChanged(nameof(HasScopeLoadAction));
        OnPropertyChanged(nameof(CanLoadMoreScopes));
    }
}
