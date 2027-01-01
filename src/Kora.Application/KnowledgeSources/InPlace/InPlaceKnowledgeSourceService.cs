using System.Security.Cryptography;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources.InPlace;

namespace Kora.Application.KnowledgeSources.InPlace;

/// <summary>
/// Owns explicitly registered folders indexed where they live. The index is volatile and derived: it keeps file
/// identities, digests, chunk locations and term postings, never original bytes or text. Every excerpt is re-read
/// through the registered folder's identity and shown only when it still matches the indexed revision.
/// </summary>
/// <remarks>
/// Each operation publishes in one step under <see cref="gate"/>: it rechecks that the source is still registered and
/// not superseded, applies its effect and writes the success audit before releasing the lock. Revocation, disposal
/// and commits take the same lock, so no result, commit or audit can describe a superseded state.
/// </remarks>
internal sealed class InPlaceKnowledgeSourceService(IInPlaceKnowledgeFileSystem fileSystem, ISecurityAuditLog audit,
    TimeProvider time, InPlaceKnowledgeLimits? limits = null) : IDisposable
{
    private readonly Lock gate = new();
    private readonly Dictionary<Guid, Entry> sources = [];
    private readonly InPlaceKnowledgeLimits limits = limits ?? InPlaceKnowledgeLimits.Default;
    private bool disposed;

    public IReadOnlyList<InPlaceKnowledgeSource> List()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return sources.Values.Select(entry => entry.Snapshot())
                .OrderBy(source => source.RootPath, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }

    public Task<InPlaceKnowledgeSource> RegisterAsync(string name, string rootPath, Func<bool> eligible,
        CancellationToken cancellationToken)
    {
        Check(eligible, cancellationToken);
        if (string.IsNullOrWhiteSpace(name) || name.Length > InPlaceKnowledgeLimits.MaximumNameCharacters || name.Any(char.IsControl))
        { throw new InvalidDataException("Use a nonempty source name of at most 80 characters without control characters."); }
        LocalFilePolicy.ValidateFolderPath(rootPath);
        lock (gate) { ObjectDisposedException.ThrowIf(disposed, this); }
        return Audited("register", async token =>
        {
            var root = new InPlaceRoot(rootPath, await fileSystem.IdentifyRootAsync(rootPath, token).ConfigureAwait(false));
            Check(eligible, token);
            return root;
        }, root =>
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (sources.Values.Any(entry => string.Equals(entry.Root.CanonicalPath, root.CanonicalPath, StringComparison.OrdinalIgnoreCase)))
            { throw new InvalidOperationException("This folder is already registered."); }
            var entry = new Entry(Guid.NewGuid(), name.Trim(), root);
            sources.Add(entry.Id, entry);
            return entry.Snapshot();
        }, InPlaceKnowledgeLimits.MaximumSearchTime, cancellationToken);
    }

    public async Task<InPlaceReconcileResult> ReconcileAsync(Guid sourceId, InPlaceReconcileMode mode, Func<bool> eligible,
        CancellationToken cancellationToken)
    {
        Check(eligible, cancellationToken);
        if (!Enum.IsDefined(mode)) { throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown reconcile mode."); }
        Entry entry;
        lock (gate)
        {
            entry = Require(sourceId);
            if (entry.Reconciling) { throw new InvalidOperationException("This source is already being indexed; wait for it to finish."); }
            entry.Reconciling = true;
            entry.Evicted.Clear();
        }
        try
        {
            return await Audited("reconcile", async token =>
            {
                var pass = new InPlaceReconcilePass(fileSystem, limits, entry.Root, mode,
                    path => { lock (gate) { return entry.Index.Find(path); } }, check => Check(eligible, check));
                try { await pass.RunAsync(token).ConfigureAwait(false); }
                catch (InPlaceRootChangedException)
                {
                    RevokeReplaced(entry);
                    throw;
                }
                Check(eligible, token);
                return pass;
            }, pass =>
            {
                RequireLive(entry, "The source was removed while indexing; nothing was kept.");
                pass.DropSuperseded(entry.Evicted);
                var removed = entry.Index.Commit(pass.Next);
                entry.Generation++;
                entry.Coverage = pass.Coverage;
                return new InPlaceReconcileResult(entry.Snapshot(), pass.Added, pass.Updated, pass.Unchanged, removed,
                    pass.SkippedEntries, pass.Issues.ToArray(), pass.TotalIssues);
            }, InPlaceKnowledgeLimits.MaximumReconcileTime, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (gate) { entry.Reconciling = false; }
        }
    }

    public Task<InPlaceSearchResult> SearchAsync(Guid sourceId, string query, Func<bool> eligible,
        CancellationToken cancellationToken)
    {
        Check(eligible, cancellationToken);
        if (!LocalFileRetrievalPolicy.TryQuery(query, out var terms))
        { throw new InvalidDataException("Use a search of up to 256 characters with between 1 and 32 different words."); }
        Entry entry;
        lock (gate) { entry = Require(sourceId); }
        const string removed = "The source was removed while reading; nothing was shown.";
        // Ranking and every reread share one audited deadline.
        return Audited("read", async token =>
        {
            InPlaceSearchMatches matches;
            long generation;
            lock (gate)
            {
                matches = entry.Index.Search(terms, LocalFileRetrievalPolicy.MaximumCitations, token);
                generation = entry.Generation;
            }
            var citations = new List<(InPlaceIndexedFile File, InPlaceKnowledgeCitation Citation)>();
            foreach (var hit in matches.Hits)
            {
                Check(eligible, token);
                lock (gate) { RequireLive(entry, removed); }
                citations.Add((hit.File, await VerifyAsync(entry, generation, hit, token).ConfigureAwait(false)));
            }
            Check(eligible, token);
            return (matches.TotalMatches, Generation: generation, Citations: citations);
        }, staged =>
        {
            RequireLive(entry, removed);
            if (entry.Generation != staged.Generation)
            { throw new InvalidOperationException("The source was indexed again while reading; search again for current results."); }
            return new InPlaceSearchResult(entry.Snapshot(),
                staged.Citations.Select(item => Current(entry, item.File, item.Citation)).ToArray(), staged.TotalMatches);
        }, InPlaceKnowledgeLimits.MaximumSearchTime, cancellationToken);
    }

    public Task RevokeAsync(Guid sourceId, Func<bool> eligible, CancellationToken cancellationToken)
    {
        Check(eligible, cancellationToken);
        return Audited("revoke", token =>
        {
            Check(eligible, token);
            return Task.FromResult(sourceId);
        }, id =>
        {
            Revoke(Require(id));
            return true;
        }, InPlaceKnowledgeLimits.MaximumSearchTime, cancellationToken);
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            foreach (var entry in sources.Values.ToArray()) { Revoke(entry); }
        }
    }

    private async Task<InPlaceKnowledgeCitation> VerifyAsync(Entry entry, long generation, InPlaceSearchHit hit,
        CancellationToken token)
    {
        var file = hit.File;
        var chunk = file.Chunks[hit.Chunk];
        InPlaceKnowledgeCitation Citation(InPlaceCitationStatus status, InPlaceExcerpt? excerpt) =>
            new(entry.Id, generation, file.Metadata, entry.Root.Relative(file.Metadata.CanonicalPath), file.Digest,
                chunk.Start, chunk.Length, excerpt?.Heading, status, excerpt?.Text, excerpt?.StartLine, excerpt?.EndLine);
        byte[]? bytes = null;
        try
        {
            bytes = await fileSystem.ReadFileAsync(entry.Root, file.Metadata, token).ConfigureAwait(false);
            return Citation(InPlaceCitationStatus.Verified, file.ReadExcerpt(bytes, hit.Chunk, token));
        }
        catch (InPlaceRootChangedException)
        {
            RevokeReplaced(entry);
            throw;
        }
        catch (InvalidDataException)
        {
            Evict(entry, file);
            return Citation(InPlaceCitationStatus.Changed, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Evict(entry, file);
            return Citation(InPlaceCitationStatus.Unavailable, null);
        }
        finally
        {
            if (bytes is not null) { CryptographicOperations.ZeroMemory(bytes); }
        }
    }

    // A later read in this or another search can evict an entry after its excerpt was verified; that excerpt no longer
    // describes the current index, so it is withdrawn rather than shown.
    private static InPlaceKnowledgeCitation Current(Entry entry, InPlaceIndexedFile file, InPlaceKnowledgeCitation citation) =>
        citation.Status != InPlaceCitationStatus.Verified || ReferenceEquals(entry.Index.Find(file.Metadata.CanonicalPath), file)
            ? citation
            : citation with { Status = InPlaceCitationStatus.Changed, Heading = null, Excerpt = null, StartLine = null, EndLine = null };

    // A changed or unreadable file stops being searchable until a reconcile reads and indexes it again. Recording the
    // exact entry stops an in-flight reconcile that staged it as unchanged from restoring its postings.
    private void Evict(Entry entry, InPlaceIndexedFile file)
    {
        lock (gate)
        {
            entry.Evicted.Add(file);
            if (entry.Index.Evict(file)) { entry.Coverage = InPlaceCoverage.Partial; }
        }
    }

    // A replaced registered folder removes every derived entry; the user must register the new folder explicitly.
    private void RevokeReplaced(Entry entry)
    {
        lock (gate) { Revoke(entry); }
    }

    private void RequireLive(Entry entry, string message)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (entry.Revoked) { throw new InvalidOperationException(message); }
    }

    private Entry Require(Guid sourceId)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return sources.GetValueOrDefault(sourceId)
            ?? throw new InvalidOperationException("This source is not registered.");
    }

    private void Revoke(Entry entry)
    {
        entry.Revoked = true;
        entry.Index.Clear();
        entry.Evicted.Clear();
        sources.Remove(entry.Id);
    }

    private static void Check(Func<bool> eligible, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var host = HostActivity.RequireCurrent();
        if (!eligible() || host.Request.Origin != RequestOrigin.LocalUi || host.Request.InvocationId is not null
            || host.Outcome != HostOperationOutcome.Unknown)
        { throw new InvalidOperationException("Local source indexing is available only for a current local request."); }
    }

    private async Task<TResult> Audited<TWork, TResult>(string operation, Func<CancellationToken, Task<TWork>> work,
        Func<TWork, TResult> publish, TimeSpan limit, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(limit, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Storage);
        var entry = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            "knowledge.in-place." + operation, SecurityAuditOutcome.Requested, SecurityAuditInitiator.LocalUser,
            "knowledge.in-place-local");
        audit.Write(entry);
        try
        {
            var staged = await work(linked.Token).ConfigureAwait(false);
            TResult result;
            lock (gate)
            {
                linked.Token.ThrowIfCancellationRequested();
                result = publish(staged);
                audit.Write(entry.WithOutcome(SecurityAuditOutcome.Succeeded));
            }
            activity.Complete(HostOperationOutcome.Completed);
            return result;
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            audit.Write(entry.WithOutcome(SecurityAuditOutcome.Cancelled));
            throw;
        }
        catch
        {
            activity.Complete(HostOperationOutcome.Failed);
            audit.Write(entry.WithOutcome(SecurityAuditOutcome.Failed));
            throw;
        }
    }

    private sealed class Entry(Guid id, string name, InPlaceRoot root)
    {
        public Guid Id { get; } = id;
        public string Name { get; } = name;
        public InPlaceRoot Root { get; } = root;
        public InPlaceKnowledgeIndex Index { get; } = new();
        public HashSet<InPlaceIndexedFile> Evicted { get; } = [];
        public long Generation { get; set; }
        public InPlaceCoverage Coverage { get; set; } = InPlaceCoverage.NotIndexed;
        public bool Reconciling { get; set; }
        public bool Revoked { get; set; }

        public InPlaceKnowledgeSource Snapshot() => new(Id, Name, Root.CanonicalPath, Generation, Index.FileCount, Coverage);
    }
}
