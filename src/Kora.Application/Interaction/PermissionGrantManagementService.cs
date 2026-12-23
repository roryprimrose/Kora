using System.Collections.Immutable;

using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Network;
using Kora.Core.Storage;

namespace Kora.Application.Interaction;

/// <summary>Shared management inventory; each grant kind retains its own authoritative enforcement and persistence.</summary>
public sealed class PermissionGrantManagementService(IExactGrantStore exact, IPreapprovedUriConfiguration? uris = null,
    IFileAccessRuleStore? fileAccess = null, ISessionWorkspaceStore? sessions = null)
{
    public bool CanManageUriRules => uris is not null;

    public async Task<PermissionGrantInventory> ReadAsync(ExactGrantQuery query, ExactGrantCursor? cursor, CancellationToken token,
        HostId<ApprovalIdentity>? afterFileRule = null)
    {
        var page = cursor is null && afterFileRule is not null ? new ExactGrantPage([], null)
            : await exact.ReadExactGrantPageAsync(query, cursor, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var rules = uris is null || query.ManagementSession is not null ? [] : PreapprovedUriSettings.Create(uris.GetSettings().Patterns).Patterns;
        var files = fileAccess is null || cursor is not null && afterFileRule is null ? null
            : await fileAccess.ReadActivePageAsync(afterFileRule, token).ConfigureAwait(false);
        WorkSessionAuthorization? session = null;
        if (query.ManagementView && query.ManagementSession is { } target && files is not null
            && files.Rules.Any(rule => rule.Lifetime == OperationGrantScope.Session && rule.SessionId == target))
        {
            var workspace = sessions ?? throw new InvalidOperationException("The conversation's current permissions could not be checked.");
            session = (await workspace.ReadMetadataAsync(target, token).ConfigureAwait(false)).Authority;
        }
        token.ThrowIfCancellationRequested();
        if (query is { ManagementView: true, Status: OperationGrantStatus.Active, IncludeOnceHistory: false })
        {
            var current = page.Records.Where(item => query.Matches(item.Grant)
                && (query.ManagementSession is null ? item.Grant.Scope is OperationGrantScope.Perpetual or OperationGrantScope.Never
                    : item.Grant.Scope == OperationGrantScope.Session && !item.OriginSessionRemoved
                    && item.OriginSession is { IsActive: true } origin && origin.SessionId == query.ManagementSession
                    && origin.Generation == item.Grant.SessionGeneration)).ToImmutableArray();
            page = page with { Records = current, OmittedRecords = page.OmittedRecords + page.Records.Length - current.Length };
        }
        var records = page.Records.Select(item => (PermissionGrantRecord)new ExactOperationPermissionGrant(item))
            .Concat(rules.Select(pattern => new UriPermissionGrant(pattern)))
            .Concat(files?.Rules.Where(rule => rule.IsActive && (!query.ManagementView
                || query.ManagementSession is null && rule.Lifetime == OperationGrantScope.Perpetual
                || rule.Lifetime == OperationGrantScope.Session && rule.SessionId == query.ManagementSession
                    && session is { IsActive: true } && session.SessionId == rule.SessionId && session.Generation == rule.SessionGeneration))
                .Select(rule => new FileAccessPermissionGrant(rule)) ?? []).ToImmutableArray();
        return new(page, records, files?.Next);
    }

    internal bool IsCurrent(UriPermissionGrant grant) => uris?.GetSettings().Patterns
        .Contains(grant.Pattern, StringComparer.Ordinal) == true;

    internal async Task<bool> IsCurrentAsync(FileAccessRule rule, CancellationToken token, HostId<ApprovalIdentity>? after = null)
    {
        if (fileAccess is null || !(await fileAccess.ReadActivePageAsync(after, token).ConfigureAwait(false)).Rules.Contains(rule))
        { return false; }
        if (rule.Lifetime != OperationGrantScope.Session) { return true; }
        if (sessions is null) { return false; }
        var current = (await sessions.ReadMetadataAsync(rule.SessionId, token).ConfigureAwait(false)).Authority;
        return current.IsActive && current.SessionId == rule.SessionId && current.Generation == rule.SessionGeneration;
    }

    public void AddUriRule(string pattern, Func<bool> admitted) =>
        ChangeUriRules(source => source.Add(pattern, SecurityAuditInitiator.LocalUser), admitted);

    public void RemoveUriRule(UriPermissionGrant grant, Func<bool> admitted) =>
        ChangeUriRules(source => source.Remove(grant.Pattern, SecurityAuditInitiator.LocalUser), admitted);

    public void ClearUriRules(Func<bool> admitted) =>
        ChangeUriRules(source => source.Clear(SecurityAuditInitiator.LocalUser), admitted);

    private void ChangeUriRules(Action<IPreapprovedUriConfiguration> change, Func<bool> admitted)
    {
        if (uris is null || HostActivity.HasScope || !admitted())
        {
            throw new InvalidOperationException("URI permission changes require fresh original native input and current owning unlocked host control.");
        }
        HostRequestRunner.Run(RequestOrigin.LocalUi, () =>
        {
            if (!admitted()) { throw new InvalidOperationException("URI permission control changed before commit."); }
            change(uris);
        });
    }
}
