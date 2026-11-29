using Kora.Application.Communication;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora.Application.Configuration;

/// <summary>Owns the audited device-local Send button and Voice submission defaults.</summary>
public sealed class PromptSubmissionConfigurationService(
    LocalPromptSubmissionPreferences preferences, AudioControlAdmission admission, ISecurityAuditLog auditLog)
{
    public sealed record State(PromptSubmissionDefaults Defaults, long Revision);
    private readonly Lock gate = new();
    private PromptSubmissionDefaults? saved;
    private volatile State? current;
    private bool applying;
    private long revision;
    public event EventHandler? Changed;
    public State? Get() => current;

    public void Observe()
    {
        lock (gate)
        {
            if (applying) { throw new InvalidOperationException("The prompt submission defaults are committing."); }
            try
            {
                saved = preferences.Load();
                current = new(saved ?? PromptSubmissionDefaults.Default, checked(++revision));
                Changed?.Invoke(this, EventArgs.Empty);
            }
            catch { HoldUnavailable(); throw; }
        }
    }

    private void HoldUnavailable()
    {
        current = null;
        revision = checked(revision + 1);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<bool> SetAsync(PromptSubmissionDefaults defaults, long expectedRevision, long callRevision,
        RequestOrigin origin, SecurityAuditInitiator initiator, CallCommunicationPolicy policy,
        Func<bool> eligible, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        _ = defaults.Format();
        if (initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || initiator == SecurityAuditInitiator.VoiceCommand && origin != RequestOrigin.ActivatedVoice)
        { throw new InvalidOperationException("Prompt submission defaults require original admitted user input."); }
        var entered = false;
        var originalOrigin = origin;
        try
        {
            var accepted = await admission.RunAsync(origin, eligible, (request, _) =>
            {
                lock (gate)
                {
                    if (applying || current is null || revision != expectedRevision)
                    { throw new InvalidOperationException("The prompt submission defaults changed or are unavailable."); }
                    try
                    {
                        if (preferences.Load() != saved)
                        { throw new InvalidDataException("The saved prompt submission defaults changed."); }
                    }
                    catch { HoldUnavailable(); throw; }
                    applying = true;
                    entered = true;
                    originalOrigin = request.Origin;
                    var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
                        "configuration.prompt-submission-defaults", SecurityAuditOutcome.Requested,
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
                                preferences.Save(defaults);
                                RequireReadback();
                            }
                            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                            {
                                auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Failed, "preference-write-unconfirmed"));
                                throw;
                            }
                            auditLog.Write(audit.WithOutcome(SecurityAuditOutcome.Succeeded));
                            saved = defaults;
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
                            if (preferences.Load() != defaults) { throw new InvalidDataException("Confirmed prompt submission defaults do not match."); }
                            token.ThrowIfCancellationRequested();
                            if (policy.CheckMutation(originalOrigin, callRevision, eligible) is not null)
                            { throw new InvalidOperationException("Prompt submission defaults lost original admission during confirmation."); }
                        }
                        catch { preferences.BeginWrite(); throw; }
                        current = new(defaults, revision);
                        Changed?.Invoke(this, EventArgs.Empty);
                    });
                    if (denied is not null)
                    { throw new InvalidOperationException("Prompt submission defaults lost original admission before confirmation."); }
                }
            }
            return accepted;
        }
        catch { if (entered) { lock (gate) { HoldUnavailable(); } } throw; }
        finally { if (entered) { lock (gate) { applying = false; } } }

        void RequireReadback()
        {
            if (preferences.ReadBack() != defaults) { throw new InvalidDataException("Prompt submission defaults readback does not match."); }
        }
    }
}
