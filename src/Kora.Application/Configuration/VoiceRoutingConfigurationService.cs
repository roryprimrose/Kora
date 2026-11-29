using Kora.Application.Communication;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Hosting;

namespace Kora.Application.Configuration;

/// <summary>Owns the audited device-local voice destination preferences. Values shape proposals, never submission authority.</summary>
public sealed class VoiceRoutingConfigurationService(
    LocalVoiceRoutingPreferences preferences, AudioControlAdmission admission, ISecurityAuditLog auditLog)
{
    public sealed record State(VoiceRoutingPreferences Effective, bool Saved, long Revision);
    private readonly Lock gate = new();
    private VoiceRoutingPreferences? saved;
    private volatile State? current;
    private bool applying;
    private long revision;
    public State? Get() => current;

    public void Observe()
    {
        lock (gate)
        {
            if (applying) { throw new InvalidOperationException("The voice routing preference is committing."); }
            try
            {
                saved = preferences.Load();
                current = new(saved ?? VoiceRoutingPreferences.Default, saved is not null, checked(++revision));
            }
            catch { HoldUnavailable(); throw; }
        }
    }

    private void HoldUnavailable()
    {
        current = null;
        revision = checked(revision + 1);
    }

    public async Task<bool> SetAsync(VoiceRoutingPreferences value, long expectedRevision, long callRevision,
        RequestOrigin origin, SecurityAuditInitiator initiator, CallCommunicationPolicy policy,
        Func<bool> eligible, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || initiator == SecurityAuditInitiator.VoiceCommand && origin != RequestOrigin.ActivatedVoice)
        { throw new InvalidOperationException("Voice routing settings require original admitted user input."); }
        var entered = false;
        var originalOrigin = origin;
        try
        {
            var accepted = await admission.RunAsync(origin, eligible, (request, _) =>
            {
                lock (gate)
                {
                    if (applying || current is null || revision != expectedRevision)
                    { throw new InvalidOperationException("The voice routing preference changed or is unavailable."); }
                    try
                    {
                        if (preferences.Load() != saved)
                        { throw new InvalidDataException("The saved voice routing preference changed."); }
                    }
                    catch { HoldUnavailable(); throw; }
                    applying = true;
                    entered = true;
                    originalOrigin = request.Origin;
                    var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
                        "configuration.voice-routing", SecurityAuditOutcome.Requested,
                        request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : initiator,
                        "preferences.device-local");
                    auditLog.Write(audit);
                    var denied = policy.CommitVoiceSetting(request.Origin, callRevision,
                        () => eligible() && !token.IsCancellationRequested, () =>
                        {
                            HoldUnavailable();
                            try
                            {
                                preferences.BeginWrite();
                                preferences.Save(value);
                                RequireReadback();
                            }
                            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                            {
                                auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Failed, "preference-write-unconfirmed"));
                                throw;
                            }
                            auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Succeeded));
                            saved = value;
                        });
                    if (denied is { } reason)
                    {
                        auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Denied, reason.ToString().ToLowerInvariant()));
                        return false;
                    }
                    return true;
                }
            }, token).ConfigureAwait(false);
            if (accepted)
            {
                lock (gate)
                {
                    token.ThrowIfCancellationRequested();
                    var denied = policy.CommitVoiceSetting(originalOrigin, callRevision, eligible, () =>
                    {
                        RequireReadback();
                        try
                        {
                            preferences.ConfirmWrite();
                            if (preferences.Load() != value) { throw new InvalidDataException("Confirmed voice routing preference does not match."); }
                            token.ThrowIfCancellationRequested();
                            if (policy.CheckMutation(originalOrigin, callRevision, eligible) is not null)
                            { throw new InvalidOperationException("Voice routing setting lost original admission during confirmation."); }
                        }
                        catch { preferences.BeginWrite(); throw; }
                        current = new(value, true, revision);
                    });
                    if (denied is not null)
                    { throw new InvalidOperationException("Voice routing setting lost original admission before confirmation."); }
                }
            }
            return accepted;
        }
        catch { if (entered) { lock (gate) { HoldUnavailable(); } } throw; }
        finally { if (entered) { lock (gate) { applying = false; } } }

        void RequireReadback()
        {
            if (preferences.ReadBack() != value) { throw new InvalidDataException("Voice routing preference readback does not match."); }
        }
    }
}
