using Kora.Application.Communication;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Configuration;

public sealed class SessionRetentionConfigurationService(
    ISessionRetentionPreferences preferences, SessionRetentionPolicy policy,
    DiagnosticRetentionAdmission admission, ISecurityAuditLog auditLog)
{
    private readonly Lock gate = new();
    private SessionRetentionSettings? observed;
    private bool available;
    private bool applying;
    private long revision;

    public event EventHandler? Changed;

    public SessionRetentionConfigurationObservation GetObservation()
    {
        lock (gate)
        {
            if (!available || applying || preferences.Load() != observed || preferences.ReadBack() != observed)
            {
                throw new InvalidOperationException("Refresh confirmed session retention before requesting a preview.");
            }
            var (settings, policyRevision) = policy.Observe();
            if (settings != (observed ?? SessionRetentionSettings.Default))
            {
                throw new InvalidDataException("The session-retention policy changed during observation.");
            }
            return new(observed, settings, revision, policyRevision);
        }
    }

    public bool IsCurrentObservation(SessionRetentionConfigurationObservation value) =>
        GetObservation() == value;

    public bool Available { get { lock (gate) { return available; } } }
    public SessionRetentionSettings Settings => policy.Settings;

    internal (bool Checked, SessionRetentionSettings? Effective, bool UsingDefaults) GetDisplayState()
    {
        lock (gate) { return (revision != 0, available ? policy.Settings : null, available && observed is null); }
    }

    public void Observe()
    {
        try
        {
            lock (gate)
            {
                if (applying) { throw new InvalidOperationException("Session-retention preference is committing."); }
                revision = checked(revision + 1);
                available = false;
                policy.HoldUnavailable();
                observed = preferences.Load();
                policy.Activate(observed ?? SessionRetentionSettings.Default);
                available = true;
            }
        }
        finally { Changed?.Invoke(this, EventArgs.Empty); }
    }

    public Task<bool> SaveAsync(SessionRetentionSettings? value, CallCommunicationPolicy callPolicy,
        long callRevision, Func<bool> eligible, CancellationToken token) =>
        SaveAsync(value, RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser, callPolicy, callRevision, eligible, token);

    public async Task<bool> SaveAsync(SessionRetentionSettings? value, RequestOrigin origin, SecurityAuditInitiator initiator,
        CallCommunicationPolicy callPolicy, long callRevision, Func<bool> eligible, CancellationToken token,
        SessionRetentionConfigurationObservation? expected = null)
    {
        if (initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || initiator == SecurityAuditInitiator.VoiceCommand && origin != RequestOrigin.ActivatedVoice)
        {
            throw new InvalidOperationException("Original activated input provenance is required.");
        }
        value?.Validate();
        lock (gate)
        {
            if (applying) { throw new InvalidOperationException("Session-retention preference is committing."); }
            if (expected is not null && !IsCurrentObservation(expected))
            { throw new InvalidOperationException("Session retention changed. Start a fresh policy review."); }
            revision = checked(revision + 1);
            applying = true;
        }
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
            var accepted = await admission.RunAsync(origin, eligible, (request, _) =>
            {
                lock (gate)
                {
                    if (!available || preferences.Load() != observed)
                    {
                        throw new InvalidOperationException("Refresh session retention before changing its future policy.");
                    }
                    var audit = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.ConfigurationWrite,
                        "configuration.session-retention", SecurityAuditOutcome.Requested,
                        request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : initiator,
                        "preferences.device-local");
                    auditLog.Write(audit);
                    var denied = callPolicy.CommitVoiceSetting(request.Origin, callRevision,
                        () => eligible() && !token.IsCancellationRequested && preferences.Load() == observed
                            && (expected is null || policy.Observe() == (expected.Effective, expected.PolicyRevision)), () =>
                        {
                            try
                            {
                                available = false;
                                preferences.BeginWrite();
                                if (value is { } settings) { preferences.Save(settings); } else { preferences.Reset(); }
                                if (preferences.ReadBack() != value)
                                {
                                    throw new InvalidDataException("Session-retention readback differs from the requested preference.");
                                }
                                auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Succeeded));
                            }
                            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
                            {
                                auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Failed, "preference-unconfirmed"));
                                throw;
                            }
                        });
                    if (denied is { })
                    {
                        auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Denied, "host-admission-changed"));
                        return false;
                    }
                    return true;
                }
            }, token).ConfigureAwait(false);
            lock (gate)
            {
                if (accepted)
                {
                    if (!eligible() || preferences.ReadBack() != value)
                    {
                        throw new InvalidDataException("Session-retention preference or host admission changed before its durable receipt.");
                    }
                    preferences.ConfirmWrite();
                    try
                    {
                        if (preferences.Load() != value || !eligible())
                        {
                            throw new InvalidDataException("Confirmed session retention or admission changed before activation.");
                        }
                        observed = value;
                        policy.Activate(value ?? SessionRetentionSettings.Default);
                        available = true;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
                    {
                        preferences.BeginWrite();
                        throw;
                    }
                }
            }
            return accepted;
        }
        catch
        {
            lock (gate) { available = false; policy.HoldUnavailable(); }
            throw;
        }
        finally
        {
            lock (gate) { applying = false; }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
