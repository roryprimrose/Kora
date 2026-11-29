using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Tools.Screen;
using Kora.Tools.SystemInventory;

using Microsoft.Extensions.Logging;

namespace Kora.Application.Screen;

/// <summary>
/// The single admitted route for screen and inventory tools: exact grant, native read, revalidation before disclosure,
/// session retention of screenshots and truthful audit. A model call is a proposal, never authority.
/// </summary>
public sealed partial class ScreenToolWorkflow(
    ScreenToolPermissionPolicy permissions, ScreenCapture capture, ScreenListMonitors monitors,
    SystemListApplications applications, SystemListProcesses processes, SystemListServices services,
    ISessionScreenshotStore screenshots, ISecurityAuditLog audit, TimeProvider time, ILogger<ScreenToolWorkflow> logger)
{
    internal async ValueTask<CapabilityReply> InvokeAsync(ModelTurnProvenance provenance, ModelTurnLifetime turnLifetime,
        string id, string input, Func<bool> current, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        ArgumentNullException.ThrowIfNull(turnLifetime);
        ArgumentNullException.ThrowIfNull(current);
        token.ThrowIfCancellationRequested();
        if (ScreenTools.FindExact(id) is not { } descriptor) { return Denied(id, "screen-tool-unknown"); }
        var parsed = CapabilityInputPolicy.Read(descriptor, input);
        if (parsed.DenialReason is { } invalid) { return Denied(id, invalid); }
        var request = HostActivity.RequireCurrent().Request;
        if (!ReferenceEquals(request, provenance.Request) || turnLifetime.Request != provenance.Request
            || !ClipboardCommand.IsDeliberateOrigin(request.Origin) || !current())
        { return Denied(id, "screen-tool-origin-not-admitted"); }
        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
            ScreenTools.GrantActionId(id), SecurityAuditOutcome.Requested,
            request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            request.TaskId.Value.ToString("D"));
        audit.Write(requested);
        try
        {
            SessionPermissionAdmission? permission;
            // The permission card has no time limit; the owning turn's clocks pause until it is decided.
            using (turnLifetime.BeginHostWait())
            { permission = await permissions.AcquireAsync(id, provenance.Selection.Provider, current, token).ConfigureAwait(false); }
            if (permission is null) { return Complete(id, requested, SecurityAuditOutcome.Denied, new(CapabilityOutcome.Denied, "screen-tool-permission-denied")); }
            var reply = await ExecuteAsync(id, parsed, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            try { await permissions.ValidateAsync(permission, token).ConfigureAwait(false); }
            catch (InvalidOperationException)
            { return Complete(id, requested, SecurityAuditOutcome.Denied, new(CapabilityOutcome.Denied, "screen-tool-permission-revoked")); }
            if (!current()) { return Complete(id, requested, SecurityAuditOutcome.Denied, new(CapabilityOutcome.Denied, "screen-tool-turn-retired")); }
            if (reply.Outcome != CapabilityOutcome.Succeeded) { return Complete(id, requested, SecurityAuditOutcome.Failed, reply); }
            if (!reply.Images.IsDefaultOrEmpty)
            {
                try { _ = await screenshots.RetainAsync(request, reply.Images, time.GetUtcNow(), token).ConfigureAwait(false); }
                catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException)
                {
                    RetentionFailed(logger, exception.GetType().Name);
                    return Complete(id, requested, SecurityAuditOutcome.Failed,
                        new(CapabilityOutcome.Unavailable, "screenshot-retention-failed"));
                }
            }
            return Complete(id, requested, SecurityAuditOutcome.Succeeded, reply);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            audit.Write(requested.WithOutcome(SecurityAuditOutcome.Cancelled));
            throw;
        }
        catch (Exception exception)
        {
            Failure(logger, exception.GetType().Name);
            audit.Write(requested.WithOutcome(SecurityAuditOutcome.Unknown));
            throw;
        }
    }

    private Task<CapabilityReply> ExecuteAsync(string id, CapabilityInputResult input, CancellationToken token) => id switch
    {
        ScreenTools.Capture => capture.ExecuteAsync(input.ScreenCapture!, token),
        ScreenTools.Monitors => monitors.ExecuteAsync(token),
        ScreenTools.Applications => applications.ExecuteAsync(input.Inventory!, token),
        ScreenTools.Processes => processes.ExecuteAsync(input.Inventory!, token),
        _ => services.ExecuteAsync(input.Inventory!, token),
    };

    private CapabilityReply Complete(string id, SecurityAuditEvent requested, SecurityAuditOutcome outcome, CapabilityReply reply)
    {
        audit.Write(requested.WithOutcome(outcome));
        Outcome(logger, id, reply.Outcome, reply.Reason);
        return reply;
    }

    private CapabilityReply Denied(string id, string reason)
    {
        Outcome(logger, id, CapabilityOutcome.Denied, reason);
        return new(CapabilityOutcome.Denied, reason);
    }
}
