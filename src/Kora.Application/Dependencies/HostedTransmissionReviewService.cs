using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Storage;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Kora.Application.Dependencies;

/// <summary>
/// Automatic hosted final-request admission. Choosing a hosted service in Settings is the disclosure decision;
/// each physical send still revalidates exact authorization, account/profile and host authority and is audited.
/// </summary>
public sealed class HostedTransmissionReviewService(ISecurityAuditLog audit, TimeProvider time,
    ISessionPermissionStore? permissions = null)
{
    internal const string AutomaticReason = "hosted-provider-settings";

    public CopilotTurnAuthorization PrepareTurn(ModelContextEnvelope context, ProviderProfileTuple profile,
        CopilotCustomizationSelection? selection = null,
        Func<CancellationToken, ValueTask<bool>>? sourceCurrent = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(profile);
        var current = ValidatePreparation(context, profile, ProviderService.Copilot);
        if (selection is not null && (sourceCurrent is null || context.ToolMode != ModelToolMode.None))
        { throw new InvalidOperationException("Selected native Copilot intent requires exact source validation and no tools."); }
        return new(this, current, context, profile, selection, sourceCurrent);
    }

    public ClaudeTurnAuthorization PrepareClaudeTurn(ModelContextEnvelope context, ProviderProfileTuple profile,
        bool streamAnswer = false, SelectedHostedDefinition? selection = null,
        Func<CancellationToken, ValueTask<bool>>? sourceCurrent = null)
    {
        var current = ValidatePreparation(context, profile, ProviderService.Claude);
        if (!ClaudeObservationTools.Supports(context) || streamAnswer && context.ToolMode != ModelToolMode.None)
        { throw new InvalidOperationException("Claude requires an explicit text, observation or dedicated clarification operation, without evidence; streaming is text-only."); }
        if (selection is not null && (sourceCurrent is null || streamAnswer || context.ToolMode != ModelToolMode.None))
        { throw new InvalidOperationException("Selected Claude USER copy requires exact source validation and no streaming, tools or evidence."); }
        return new(this, current, context, profile, streamAnswer, selection, sourceCurrent);
    }

    internal HostedTurnAuthorization PrepareScheduled(ModelContextEnvelope context, ProviderProfileTuple profile,
        Hosting.ScheduledConversation scheduled, Func<CancellationToken, ValueTask<bool>> sourceCurrent)
    {
        var issuer = ValidatePreparation(context, profile, scheduled.Model.Service, scheduled);
        if (!context.Evidence.IsEmpty || !ProviderProfileRules.SameChoice(scheduled.Model, profile))
        { throw new InvalidOperationException("Scheduled disclosure requires the reviewed model and a fresh request."); }
        return profile.Service switch
        {
            ProviderService.Copilot => new CopilotTurnAuthorization(this, issuer, context, profile, sourceCurrent: sourceCurrent)
                { Scheduled = scheduled, Used = 1 },
            ProviderService.Claude when ClaudeObservationTools.Supports(context) =>
                new ClaudeTurnAuthorization(this, issuer, context, profile, sourceCurrent: sourceCurrent)
                    { Scheduled = scheduled, Used = 1 },
            _ => throw new InvalidOperationException("This service cannot submit the scheduled context."),
        };
    }

    private HostActivity ValidatePreparation(ModelContextEnvelope context, ProviderProfileTuple profile, ProviderService service,
        Hosting.ScheduledConversation? scheduled = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(profile);
        var current = HostActivity.RequireCurrent();
        if (!Live(current, context, scheduled) || profile.Service != service || profile.CatalogueRevision.Value <= 0
            || context.ToolMode == ModelToolMode.HostedClarification && service != ProviderService.Claude
            || context.Evidence.Any(item => item.Disclosure != ModelEvidenceDisclosure.HostedEligible))
        {
            throw new InvalidOperationException("An original-user request with an exact Copilot profile and hosted-eligible context is required.");
        }
        context.RequireCompleteInputLimit();
        return current;
    }

    internal bool Current(HostedTurnAuthorization authorization) =>
        ReferenceEquals(authorization.Owner, this) && IssuerLive(authorization.Issuer, authorization.Context, authorization.Scheduled)
        && authorization.ContextCurrent(time);

    internal async ValueTask<bool> PermissionCurrentAsync(HostedTurnAuthorization authorization, CancellationToken token) =>
        authorization.AutomaticPermission is not { } expected
            || await ReadPermissionAsync(authorization, expected.Store, token).ConfigureAwait(false) == expected.Policy;

    private async ValueTask<SessionPermissionPolicy> ReadPermissionAsync(HostedTurnAuthorization authorization,
        ISessionPermissionStore store, CancellationToken token)
    {
        using var timing = authorization is CopilotTurnAuthorization
            ? ModelDispatchTiming.Begin(ModelDispatchStage.CopilotPermissionRead, token, time) : null;
        var policy = await store.ReadSessionPermissionAsync(authorization.Context.Request.SessionId, token).ConfigureAwait(false);
        timing?.Complete();
        return policy;
    }

    private bool Live(HostActivity issuer, ModelContextEnvelope context, Hosting.ScheduledConversation? scheduled) =>
        IssuerLive(issuer, context, scheduled) && context.CreatedAt <= time.GetUtcNow() && context.ExpiresAt > time.GetUtcNow();

    private static bool IssuerLive(HostActivity issuer, ModelContextEnvelope context, Hosting.ScheduledConversation? scheduled) =>
        !issuer.Activity!.IsStopped && issuer.Outcome == HostOperationOutcome.Unknown
        && ReferenceEquals(issuer.Request, context.Request)
        && (scheduled is null ? issuer.Request.Origin is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice
            : issuer.Request.Origin == RequestOrigin.Scheduled && ReferenceEquals(issuer.Request, scheduled.Request) && scheduled.Current());

    internal ValueTask<bool> ReviewAsync(ClaudeTurnAuthorization authorization, ClaudeTransmission transmission,
        Func<CancellationToken, ValueTask<bool>> current, CancellationToken token) =>
        ReviewAsync(authorization, new CopilotTransmission(transmission.Provenance, transmission.Profile,
            transmission.Destination, transmission.Body.ToArray(), transmission.Headers), current, token);

    internal async ValueTask<bool> ReviewAsync(HostedTurnAuthorization authorization, CopilotTransmission transmission,
        Func<CancellationToken, ValueTask<bool>> current, CancellationToken token)
    {
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Policy);
        void WriteAudit(SecurityAuditEvent record)
        {
            using var timing = authorization is CopilotTurnAuthorization
                ? ModelDispatchTiming.Begin(ModelDispatchStage.CopilotAuditWrite, CancellationToken.None, time) : null;
            audit.Write(record);
            timing?.Complete();
        }

        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
            authorization.Profile.Service == ProviderService.Claude ? "model.claude.transmission" : "model.copilot.transmission",
            SecurityAuditOutcome.Requested, SecurityAuditInitiator.System,
            transmission.Provenance.Turn.Value.ToString("D"));
        WriteAudit(requested);
        var outcome = SecurityAuditOutcome.Denied;
        string? reason = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!Current(authorization) || authorization.Profile != transmission.Profile
                || !ReferenceEquals(authorization.Context.Request, transmission.Provenance.Request)
                || !await current(token).ConfigureAwait(false))
            { return false; }
            if (permissions is not null)
            {
                var policy = await ReadPermissionAsync(authorization, permissions, token).ConfigureAwait(false);
                if (!Current(authorization) || !await current(token).ConfigureAwait(false)) { return false; }
                if (policy.Level == SessionPermissionLevel.ApproveAll)
                {
                    var bodyDigest = Convert.ToHexStringLower(SHA256.HashData(transmission.Body.AsSpan()));
                    var details = new AutomaticApprovalAudit(authorization.Context.Request, policy,
                        requested.ActionId, HostOperationEffect.BoundedRead, "hosted-final-request-disclosure", bodyDigest,
                        destinationDigest: Hash(transmission.Destination.AbsoluteUri),
                        accountDigest: Hash(JsonSerializer.Serialize(transmission.Profile.Account)),
                        profileDigest: Hash(JsonSerializer.Serialize(transmission.Profile)),
                        requestBodyDigest: bodyDigest);
                    using var timing = authorization is CopilotTurnAuthorization
                        ? ModelDispatchTiming.Begin(ModelDispatchStage.CopilotAuditWrite, token, time) : null;
                    await permissions.RecordAutomaticApprovalAsync(authorization.Context.Request, policy, details,
                        () => Current(authorization) && !token.IsCancellationRequested, token).ConfigureAwait(false);
                    authorization.AutomaticPermission = (permissions, policy);
                    timing?.Complete();
                }
            }
            var admitted = Current(authorization) && await current(token).ConfigureAwait(false)
                && await PermissionCurrentAsync(authorization, token).ConfigureAwait(false)
                && Current(authorization) && await current(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            outcome = admitted ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied;
            reason = admitted ? AutomaticReason : null;
            return admitted;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { outcome = SecurityAuditOutcome.Cancelled; throw; }
        catch
        { outcome = SecurityAuditOutcome.Unknown; throw; }
        finally
        {
            WriteAudit(requested.WithOutcome(outcome, reason));
            activity.Complete(outcome == SecurityAuditOutcome.Succeeded ? HostOperationOutcome.Completed
                : outcome == SecurityAuditOutcome.Cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
        }
    }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
