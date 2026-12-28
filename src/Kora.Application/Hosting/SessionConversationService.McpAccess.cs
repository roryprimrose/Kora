using Kora.Application.Mcp;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Mcp;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    private async Task ValidateMcpAccessAsync(McpConnectionIdentity identity, CancellationToken token)
    {
        if (identity.Account is not { ServerId: { } id } expected) { return; }
        var choices = await ReadMcpAccountsAsync(token, id).ConfigureAwait(false);
        if (!choices.Any(choice => choice.Reference == expected))
        { throw new InvalidOperationException("The original MCP access has changed. Select the server again in Tools."); }
    }

    public McpAccessStatus ReadMcpAccess(string serverId) =>
        access.CanInspect && access.CanControl && mcpConfiguration is not null && mcpBroker?.Access is { } broker
            ? broker.ReadStatus(serverId, mcpConfiguration.SourceControlRevision(serverId))
            : McpAccessStatus.Unavailable;

    public async Task<McpAccessStatus> ChangeMcpAccessAsync(string serverId, McpAccessAction action,
        McpAccessPresenter present, Func<bool> admitted, CancellationToken token)
    {
        var activity = HostActivity.RequireCurrent();
        var control = access.ControlRevision;
        if (activity.Request.Origin != RequestOrigin.LocalUi || cancellationAudit is null
            || mcpConfiguration is null || mcpBroker?.Access is not { } broker)
        { throw new McpUnavailableException(); }

        void RequireCurrent(CancellationToken current)
        {
            current.ThrowIfCancellationRequested();
            if (!admitted() || !access.CanInspect || !access.CanControl || access.ControlRevision != control
                || HostActivity.Current != activity || activity.Outcome != HostOperationOutcome.Unknown || activity.Activity!.IsStopped)
            { throw new OperationCanceledException("The native MCP access request is no longer current.", current); }
        }

        RequireCurrent(token);
        var operation = action switch
        {
            McpAccessAction.Check => "mcp.access.check",
            McpAccessAction.SignIn => "mcp.access.sign-in",
            McpAccessAction.SignOut => "mcp.access.sign-out",
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
        var request = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation, operation,
            SecurityAuditOutcome.Requested, SecurityAuditInitiator.LocalUser, serverId);
        cancellationAudit.Write(request);
        var outcome = SecurityAuditOutcome.Failed;
        try
        {
            McpAccessStatus result;
            if (action == McpAccessAction.SignOut)
            {
                // Local deletion must not depend on inclusion, a valid token or a working server.
                RequireCurrent(token);
                result = await broker.SignOutAsync(serverId, token).ConfigureAwait(false);
            }
            else
            {
                var source = await mcpConfiguration.ResolveAccessAsync(serverId, token).ConfigureAwait(false);
                async Task Validate(CancellationToken current)
                {
                    RequireCurrent(current);
                    await mcpConfiguration.ValidateCurrentAsync(source, current).ConfigureAwait(false);
                    RequireCurrent(current);
                }
                RequireCurrent(token);
                if (action == McpAccessAction.Check && await present(new(source.Endpoint), token).ConfigureAwait(false) is null)
                { throw new OperationCanceledException("MCP access check declined.", token); }
                await Validate(token).ConfigureAwait(false);
                result = await broker.AuthorizeAsync(serverId, source.SourceControlRevision, source.Endpoint,
                    action, present, Validate, token).ConfigureAwait(false);
            }
            outcome = SecurityAuditOutcome.Succeeded;
            return result;
        }
        catch (OperationCanceledException) { outcome = SecurityAuditOutcome.Cancelled; throw; }
        finally { cancellationAudit.Write(request.WithOutcome(outcome)); }
    }
}
