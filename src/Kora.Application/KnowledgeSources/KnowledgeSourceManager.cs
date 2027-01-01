using System.Diagnostics;
using System.Security.Cryptography;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.Application.KnowledgeSources;

public sealed partial class KnowledgeSourceManager(
    IKnowledgeSourceInspector inspector, IKnowledgeSourceStore store, ISecurityAuditLog audit, TimeProvider time,
    IKnowledgeSourceCaptureLimitsPreferences? captureLimitsPreferences = null) : IDisposable
{
    private IKnowledgeSourceSelection? selection;
    private KnowledgeSource? expected;
    private DateTimeOffset expires;
    private HostRequest? original;
    private ActivityContext cause;
    private string name = string.Empty;
    private bool disposed;
    private int busy;
    private readonly List<byte[]> capturedBytes = [];
    internal KnowledgeSourceOperations Ownership { get; init; } = new();
    public KnowledgeSourceReview? Review { get; private set; }
    public KnowledgeSourceRevision? Candidate { get; private set; }

    public Task<KnowledgeSourceReview> ReviewAsync(string displayName, string selectedPath,
        KnowledgeSource? refresh, Func<bool> eligible, CancellationToken cancellationToken) =>
        ReviewAsync(displayName, selectedPath, refresh, refresh?.Folder.Scope ?? KnowledgeSourceScope.ImmediateFiles,
            eligible, cancellationToken);

    public async Task<KnowledgeSourceReview> ReviewAsync(string displayName, string selectedPath,
        KnowledgeSource? refresh, KnowledgeSourceScope scope, Func<bool> eligible, CancellationToken cancellationToken)
    {
        Enter(eligible);
        using var deadline = new CancellationTokenSource(KnowledgeSourcePolicy.MaximumOperationTime, time);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        cancellationToken = operation.Token;
        try
        {
            Clear();
            KnowledgeSourcePolicy.ValidateScope(scope);
            if (string.IsNullOrWhiteSpace(displayName) || displayName.Length > 80
                || displayName.Any(char.IsControl))
            { throw new InvalidDataException("Use a nonempty source name of at most 80 characters without control characters."); }
            name = displayName.Trim();
            var host = HostActivity.RequireCurrent();
            original = host.Request;
            cause = host.Activity!.Context;
            var limits = refresh is null ? KnowledgeSourceCaptureLimits.HardMaximum
                : captureLimitsPreferences?.Load(refresh.Id) ?? KnowledgeSourceCaptureLimits.HardMaximum;
            if (refresh is not null)
            {
                if (!string.Equals(selectedPath, refresh.Folder.CanonicalPath, StringComparison.OrdinalIgnoreCase)
                    || scope != refresh.Folder.Scope)
                { throw new InvalidDataException("Refresh cannot change the registered root or traversal policy; remove and add with a full fresh review."); }
                // Once the exact native refresh is admitted, join revocation even if later work is cancelled.
                await Ownership.RevokeAsync(refresh.Id).ConfigureAwait(false);
                expected = await Audited("refresh", () => store.BeginRefreshAsync(refresh, CancellationToken.None)).ConfigureAwait(false);
                if (expected.Folder.Scope != scope
                    || !string.Equals(expected.Folder.CanonicalPath, refresh.Folder.CanonicalPath, StringComparison.Ordinal)
                    || !string.Equals(expected.Folder.DirectoryIdentity, refresh.Folder.DirectoryIdentity, StringComparison.Ordinal))
                { throw new InvalidDataException("Refresh admission disagrees with the exact registered root and policy."); }
            }
            Check(eligible, cancellationToken);
            selection = await inspector.InspectSourceAsync(selectedPath, scope, limits, cancellationToken).ConfigureAwait(false);
            Check(eligible, cancellationToken);
            if (selection.Metadata.Scope != scope || selection.Metadata.CaptureLimits != limits
                || !string.Equals(selection.Metadata.CanonicalPath, selectedPath, StringComparison.OrdinalIgnoreCase))
            { throw new InvalidDataException("Discovery did not return the exact selected root and policy."); }
            if (refresh is not null && !string.Equals(selection.Metadata.DirectoryIdentity,
                refresh.Folder.DirectoryIdentity, StringComparison.Ordinal))
            { throw new InvalidDataException("The registered physical root changed; remove it and explicitly add a new source."); }
            expires = time.GetUtcNow().AddMinutes(2);
            Review = new(Guid.NewGuid(), refresh?.Id ?? Guid.NewGuid(), original, selection.Metadata, cause);
            return Review;
        }
        catch
        {
            var retired = expected is not null;
            Clear();
            if (retired) { Ownership.NotifyInventoryChanged(); }
            throw;
        }
        finally { Leave(); }
    }

    public async Task<KnowledgeSourceRevision> CaptureAsync(Guid reviewId, Func<bool> eligible, CancellationToken cancellationToken)
    {
        Enter(eligible);
        using var deadline = new CancellationTokenSource(KnowledgeSourcePolicy.MaximumOperationTime, time);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        cancellationToken = operation.Token;
        try
        {
            var review = Review;
            CheckReview(reviewId, eligible, cancellationToken);
            Review = null; // Native read consent is one-shot, including failed capture.
            return await Audited("capture", async () =>
            {
                Candidate = await CaptureExactAsync(review!, () => Check(eligible, cancellationToken), cancellationToken)
                    .ConfigureAwait(false);
                expires = time.GetUtcNow().AddMinutes(2);
                return Candidate;
            }).ConfigureAwait(false);
        }
        catch { Clear(); throw; }
        finally { Leave(); }
    }

    private async Task<KnowledgeSourceRevision> CaptureExactAsync(KnowledgeSourceReview review, Action check,
        CancellationToken token)
    {
        await selection!.ValidateAsync(token).ConfigureAwait(false);
        var files = new List<LocalFileRevision>();
        foreach (var item in review.Metadata.Files)
        {
            check();
            var bytes = await selection.ReadAsync(item, token).ConfigureAwait(false);
            capturedBytes.Add(bytes);
            files.Add(new(new(review.ReviewId, review.SourceId, review.Request, item, review.Cause), bytes, time.GetUtcNow()));
        }
        await selection.ValidateAsync(token).ConfigureAwait(false);
        check();
        return new(review, files);
    }

    private Task<KnowledgeSource> PublishExactAsync(KnowledgeSource? prior, string sourceName,
        KnowledgeSourceRevision revision, CancellationToken token, Action? checkAutomaticAdmission = null) =>
        store.PublishAsync(prior, sourceName, revision, capturedBytes.Select(bytes => (ReadOnlyMemory<byte>)bytes).ToArray(),
            token, checkAutomaticAdmission);

    public async Task<KnowledgeSource> PublishAsync(KnowledgeSourceRevision exactCandidate, Func<bool> eligible,
        CancellationToken cancellationToken)
    {
        Enter(eligible);
        using var deadline = new CancellationTokenSource(KnowledgeSourcePolicy.MaximumOperationTime, time);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        cancellationToken = operation.Token;
        KnowledgeSource result;
        KnowledgeSource? published = null;
        try
        {
            Check(eligible, cancellationToken);
            if (!ReferenceEquals(Candidate, exactCandidate) || time.GetUtcNow() >= expires)
            { throw new InvalidOperationException("The exact snapshot confirmation is stale."); }
            Candidate = null;
            await selection!.ValidateAsync(cancellationToken).ConfigureAwait(false);
            Check(eligible, cancellationToken);
            result = await Audited("publish", async () =>
            {
                published = await PublishExactAsync(expected, name, exactCandidate, cancellationToken).ConfigureAwait(false);
                Check(eligible, cancellationToken);
                return published;
            }).ConfigureAwait(false);
        }
        catch
        {
            if (published is not null)
            { await store.DisableAsync(published, CancellationToken.None).ConfigureAwait(false); }
            throw;
        }
        finally { Clear(); Leave(); Ownership.NotifyInventoryChanged(); }
        return result;
    }

    public async Task<IReadOnlyList<KnowledgeSource>> ListAsync(Func<bool> eligible, CancellationToken cancellationToken)
    {
        Enter(eligible, share: false);
        try
        {
            var sources = await store.ListAsync(cancellationToken).ConfigureAwait(false);
            Check(eligible, cancellationToken);
            return sources;
        }
        finally { Leave(share: false); }
    }

    public async Task<KnowledgeSourceRevision> OpenAsync(KnowledgeSource exact, Func<bool> eligible, CancellationToken cancellationToken)
    {
        Enter(eligible);
        using var deadline = new CancellationTokenSource(KnowledgeSourcePolicy.MaximumOperationTime, time);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        cancellationToken = operation.Token;
        try
        {
            return await Audited("inspect", async () =>
            {
                using var access = await inspector.InspectSourceAsync(exact.Folder.CanonicalPath, exact.Folder.Scope,
                    exact.Folder.CaptureLimits, cancellationToken).ConfigureAwait(false);
                if (!access.Metadata.Matches(exact.Folder))
                { throw new InvalidDataException("The original source membership or access changed; an updated revision is required."); }
                var snapshot = await store.ReadAsync(exact, cancellationToken).ConfigureAwait(false);
                Check(eligible, cancellationToken);
                if (snapshot.Review.SourceId != exact.Id || !snapshot.Review.Metadata.Matches(exact.Folder))
                { throw new InvalidDataException("The retained snapshot does not match the exact registered source."); }
                await access.ValidateAsync(cancellationToken).ConfigureAwait(false);
                Check(eligible, cancellationToken);
                return snapshot;
            }).ConfigureAwait(false);
        }
        finally { Leave(); }
    }

    public async Task DisableAsync(KnowledgeSource exact, Func<bool> eligible, CancellationToken cancellationToken)
    {
        Enter(eligible, allowVoice: true);
        try
        {
            var host = HostActivity.RequireCurrent();
            bool Current() => eligible() && host.Outcome == HostOperationOutcome.Unknown;
            await Ownership.RevokeAsync(exact.Id).ConfigureAwait(false);
            await Audited("disable", async () =>
            {
                Check(Current, cancellationToken, allowVoice: true);
                await store.DisableAsync(exact, cancellationToken).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }
        finally { Leave(); Ownership.NotifyInventoryChanged(); }
    }

    public async Task RemoveAsync(KnowledgeSource exact, DateTimeOffset reviewedAt, Func<bool> eligible,
        CancellationToken cancellationToken)
    {
        Enter(eligible, allowVoice: true);
        try
        {
            var host = HostActivity.RequireCurrent();
            bool Current() => eligible() && host.Outcome == HostOperationOutcome.Unknown;
            CheckRemovalReview(reviewedAt, Current, cancellationToken);
            await Ownership.RevokeAsync(exact.Id).ConfigureAwait(false);
            await Audited("remove", async () =>
            {
                CheckRemovalReview(reviewedAt, Current, cancellationToken);
                await store.RemoveAsync(exact, cancellationToken).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
        }
        finally { Leave(); Ownership.NotifyInventoryChanged(); }
    }

    private void CheckRemovalReview(DateTimeOffset reviewedAt, Func<bool> eligible, CancellationToken cancellationToken)
    {
        Check(eligible, cancellationToken, allowVoice: true);
        var now = time.GetUtcNow();
        if (reviewedAt > now || now - reviewedAt >= TimeSpan.FromMinutes(2))
        { throw new InvalidOperationException("Removal inventory review expired; inspect the current inventory again."); }
    }

    private async Task<T> Audited<T>(string operation, Func<Task<T>> action)
    {
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Storage);
        var entry = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            "knowledge." + operation, SecurityAuditOutcome.Requested,
            HostActivity.RequireCurrent().Request.Origin switch
            {
                RequestOrigin.HostSystem => SecurityAuditInitiator.System,
                RequestOrigin.ActivatedVoice when operation is "disable" or "remove" => SecurityAuditInitiator.VoiceCommand,
                _ => SecurityAuditInitiator.LocalUser,
            }, "knowledge.device-local");
        audit.Write(entry);
        try
        {
            var result = await action().ConfigureAwait(false);
            audit.Write(entry.WithOutcome(SecurityAuditOutcome.Succeeded));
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

    public async Task<KnowledgeSource> SelectForManagementAsync(string displayName, Func<bool> eligible, CancellationToken token)
    {
        Enter(eligible, allowVoice: true);
        try
        {
            var sources = await store.ListAsync(token).ConfigureAwait(false);
            Check(eligible, token, allowVoice: true);
            var matches = sources.Where(item => string.Equals(item.Name, displayName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1)
            { throw new InvalidOperationException("Use one exact, unambiguous registered source name."); }
            return matches[0];
        }
        finally { Leave(); }
    }

    private void Enter(Func<bool> eligible, bool allowVoice = false, bool share = true)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Check(eligible, CancellationToken.None, allowVoice);
        if (!TryEnter(share))
        { throw new InvalidOperationException("A knowledge source operation is still owned; wait for it to finish."); }
    }

    private bool TryEnter(bool share = true)
    {
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
        { return false; }
        if (!share || Ownership.TryEnter()) { return true; }
        Volatile.Write(ref busy, 0);
        return false;
    }

    private void Leave(bool share = true)
    {
        if (share) { Ownership.Leave(); }
        Volatile.Write(ref busy, 0);
    }

    private static void Check(Func<bool> eligible, CancellationToken cancellationToken, bool allowVoice = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var host = HostActivity.RequireCurrent();
        if (!eligible() || host.Request.Origin != RequestOrigin.LocalUi
                && !(allowVoice && host.Request.Origin == RequestOrigin.ActivatedVoice)
            || host.Request.InvocationId is not null
            || host.Outcome != HostOperationOutcome.Unknown)
        { throw new InvalidOperationException("Original private native source admission is unavailable."); }
    }

    private void CheckReview(Guid id, Func<bool> eligible, CancellationToken cancellationToken)
    {
        Check(eligible, cancellationToken);
        if (Review?.ReviewId != id || time.GetUtcNow() >= expires)
        { throw new InvalidOperationException("The exact native read review is stale."); }
    }

    private void Clear()
    {
        selection?.Dispose();
        selection = null;
        expected = null;
        Review = null;
        Candidate = null;
        original = null;
        foreach (var bytes in capturedBytes) { CryptographicOperations.ZeroMemory(bytes); }
        capturedBytes.Clear();
    }

    public void Dispose()
    {
        if (Volatile.Read(ref busy) != 0)
        { throw new InvalidOperationException("Join the owned source operation before disposal."); }
        if (answerUse is { } use)
        {
            use.Dispose();
            Ownership.Release(use);
        }
        answerUse = null;
        disposed = true;
        var retired = expected is not null;
        Clear();
        if (retired) { Ownership.NotifyInventoryChanged(); }
    }
}
