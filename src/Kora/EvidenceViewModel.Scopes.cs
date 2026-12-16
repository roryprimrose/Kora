using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class EvidenceViewModel
{
    internal sealed record ScopeChoice(string Label, HostId<SessionIdentity>? Session = null, bool Application = false)
    {
        public override string ToString() => Label;
    }

    private static readonly ScopeChoice AllActivity = new("All activity");
    private static readonly ScopeChoice ApplicationActivity = new("Application only", Application: true);
    private readonly List<ScopeChoice> scopes = [AllActivity, ApplicationActivity];
    private SessionWorkspaceService? scopeReader;
    private Guid? scopeAfter;
    private bool scopeLoaded;
    private bool readingScopes;
    private string scopeSearch = string.Empty;
    private ScopeChoice selectedScope = AllActivity;
    public IEnumerable<ScopeChoice> ScopeChoices => scopes.Where(choice =>
        choice == selectedScope || choice.Label.Contains(scopeSearch, StringComparison.OrdinalIgnoreCase));
    public string ScopeSearch
    {
        get => scopeSearch;
        set
        {
            if (scopeSearch == value) { return; }
            scopeSearch = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ScopeChoices));
        }
    }
    public ScopeChoice SelectedScope
    {
        get => selectedScope;
        set
        {
            if (value is null || !scopes.Contains(value) || selectedScope == value) { return; }
            selectedScope = value;
            ApplicationOnly = value.Application;
            SessionFilter = value.Session?.Value.ToString("D") ?? string.Empty;
            OnPropertyChanged();
        }
    }
    public bool CanLoadMoreScopes => !readingScopes && scopeReader is not null && (!scopeLoaded || scopeAfter is not null);
    internal void BindScopes(SessionWorkspaceService reader) => scopeReader = reader;

    internal async Task LoadScopesAsync()
    {
        if (!CanLoadMoreScopes || !canInspect() || closed) { return; }
        var revision = accessRevision?.Invoke();
        using var activity = HostActivity.BeginRoot(viewer, HostActivityLayer.Desktop, HostOperation.Evidence);
        readingScopes = true;
        OnPropertyChanged(nameof(CanLoadMoreScopes));
        try
        {
            var result = await scopeReader!.ReadMetadataAsync(scopeAfter, SessionPage<SessionWorkspaceEntry>.MaximumRecords, lifetime.Token);
            if (closed || !canInspect() || revision != accessRevision?.Invoke())
            { throw new OperationCanceledException("Session scope inspection retired."); }
            foreach (var entry in result.Records)
            {
                var name = entry.Metadata?.Name.Value ?? "Unnamed session";
                var label = (entry.Authority.IsActive ? "Active: " : "Done: ") + name;
                var choice = new ScopeChoice(label, entry.Authority.SessionId);
                if (!scopes.Any(existing => existing.Session == choice.Session)) { scopes.Add(choice); }
            }
            scopeAfter = result.Next;
            scopeLoaded = true;
            OnPropertyChanged(nameof(ScopeChoices));
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SearchFailure(logger, SearchStage.Read, Source, false, exception.GetType().Name);
            status = "Session choices couldn't be read. Refresh the session choices explicitly; no names were substituted.";
            Notify();
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            readingScopes = false;
            OnPropertyChanged(nameof(CanLoadMoreScopes));
        }
    }
}
