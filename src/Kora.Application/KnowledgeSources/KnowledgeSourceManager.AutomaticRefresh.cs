using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.Application.KnowledgeSources;

public sealed partial class KnowledgeSourceManager
{
    internal async Task<KnowledgeSourceRefreshIssue> RefreshAutomaticallyAsync(KnowledgeSource exact,
        bool reconcileOnly, Func<bool> eligible, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var host = HostActivity.RequireCurrent();
        if (host.Request.Origin != RequestOrigin.HostSystem || host.Request.InvocationId is not null
            || exact.State is not (KnowledgeSourceState.Enabled or KnowledgeSourceState.AutomaticRefreshPending))
        { throw new InvalidOperationException("Automatic refresh requires an enabled registered source and a private host request."); }
        token.ThrowIfCancellationRequested();
        if (!eligible() || host.Outcome != HostOperationOutcome.Unknown) { return KnowledgeSourceRefreshIssue.Interrupted; }
        if (!TryEnter()) { return KnowledgeSourceRefreshIssue.Busy; }

        using var deadline = new CancellationTokenSource(KnowledgeSourcePolicy.MaximumOperationTime, time);
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var work = operation.Token;
        KnowledgeSource? published = null;
        try
        {
            if (reconcileOnly && exact.State == KnowledgeSourceState.Enabled
                && await MatchesCurrentFolderAsync(exact, work).ConfigureAwait(false))
            { CheckAdmission(work); return KnowledgeSourceRefreshIssue.None; }

            await Audited("refresh.automatic", async () =>
            {
                CheckAdmission(work);
                await Ownership.RevokeAsync(exact.Id).ConfigureAwait(false);
                CheckAdmission(work);
                var prior = await store.BeginRefreshAsync(exact, work, automatic: true).ConfigureAwait(false);
                Ownership.NotifyInventoryChanged();
                CheckAdmission(work);
                var limits = captureLimitsPreferences?.Load(exact.Id) ?? KnowledgeSourceCaptureLimits.HardMaximum;
                selection = await inspector.InspectRegisteredSourceAsync(exact.Folder, limits, work).ConfigureAwait(false);
                CheckAdmission(work);
                var observed = selection.Metadata;
                if (!string.Equals(observed.DirectoryIdentity, exact.Folder.DirectoryIdentity, StringComparison.Ordinal))
                { throw new KnowledgeSourceRootChangedException(); }
                if (!string.Equals(observed.CanonicalPath, exact.Folder.CanonicalPath, StringComparison.Ordinal)
                    || observed.Scope != exact.Folder.Scope || observed.CaptureLimits != limits
                    || !prior.Folder.Matches(exact.Folder) || prior.Id != exact.Id
                    || prior.State != KnowledgeSourceState.AutomaticRefreshPending)
                { throw new InvalidOperationException("The registered source or automatic refresh policy changed."); }

                var review = new KnowledgeSourceReview(Guid.NewGuid(), exact.Id, host.Request, observed, host.Activity!.Context);
                var revision = await CaptureExactAsync(review, () => CheckAdmission(work), work).ConfigureAwait(false);
                CheckAdmission(work);
                published = await PublishExactAsync(prior, exact.Name, revision, work, () => CheckAdmission(work))
                    .ConfigureAwait(false);
                CheckAdmission(work);
                return true;
            }).ConfigureAwait(false);
            return KnowledgeSourceRefreshIssue.None;
        }
        catch (Exception exception) when (IsRefreshFailure(exception))
        {
            if (published is not null)
            { await store.DisableAsync(published, CancellationToken.None).ConfigureAwait(false); }
            return exception switch
            {
                KnowledgeSourceRootChangedException => KnowledgeSourceRefreshIssue.Replaced,
                DirectoryNotFoundException or FileNotFoundException => KnowledgeSourceRefreshIssue.Missing,
                UnauthorizedAccessException => KnowledgeSourceRefreshIssue.AccessDenied,
                InvalidDataException or System.Text.DecoderFallbackException => KnowledgeSourceRefreshIssue.FolderContents,
                OperationCanceledException => KnowledgeSourceRefreshIssue.Interrupted,
                _ => KnowledgeSourceRefreshIssue.Unverified,
            };
        }
        finally
        {
            Clear();
            Leave();
        }

        void CheckAdmission(CancellationToken cancellationToken)
        {
            // Shutdown cancels the linked token through a callback that can run after the host lifetime is cancelled.
            token.ThrowIfCancellationRequested();
            cancellationToken.ThrowIfCancellationRequested();
            if (!eligible() || host.Outcome != HostOperationOutcome.Unknown)
            { throw new OperationCanceledException("Private host admission for automatic source refresh ended."); }
        }
    }

    private async Task<bool> MatchesCurrentFolderAsync(KnowledgeSource exact, CancellationToken token)
    {
        try
        {
            using var observed = await inspector.InspectRegisteredSourceAsync(exact.Folder, exact.Folder.CaptureLimits, token)
                .ConfigureAwait(false);
            return observed.Metadata.Matches(exact.Folder);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Definitive failures are handled by the audited refresh after the old revision is retired.
            return false;
        }
    }

    internal static bool IsRefreshFailure(Exception exception) => exception is IOException or InvalidDataException
        or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException
        or System.Text.DecoderFallbackException or System.Security.Cryptography.CryptographicException or System.Data.Common.DbException;
}
