using System.Globalization;
using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly AuditRetentionConfigurationService? auditRetentionConfiguration;
    private int selectedAuditRetentionDays = AuditRetentionDays.DefaultDays;
    private bool auditRetentionControlActive;
    private Func<bool> auditRetentionNativeLifetime = static () => false;

    public int? SavedAuditRetentionDays => auditRetentionConfiguration?.Get().Effective?.Days;
    public void BindAuditRetentionNativeLifetime(Func<bool> lifetime)
    {
        auditImpactPreview?.Retire("Settings changed or closed. The previous preview was retired.");
        auditRetentionNativeLifetime = lifetime;
        OnPropertyChanged(nameof(CanChangeAuditRetentionNative));
        NotifyAuditImpactPreview();
    }

    public IReadOnlyList<int> AuditRetentionChoices { get; } =
        Enumerable.Range(AuditRetentionDays.Minimum, AuditRetentionDays.Maximum - AuditRetentionDays.Minimum + 1).ToArray();
    public int SelectedAuditRetentionDays
    {
        get => selectedAuditRetentionDays;
        set => SetProperty(ref selectedAuditRetentionDays, new AuditRetentionDays(value).Days);
    }
    public AsyncCommand RefreshAuditRetentionCommand { get; }
    public AsyncCommand SaveAuditRetentionCommand { get; }
    public AsyncCommand ResetAuditRetentionCommand { get; }
    public bool CanChangeAuditRetention => auditRetentionConfiguration is not null && IsCallMutationHostEligible
        && !auditRetentionControlActive && !diagnosticRetentionControlActive && !IsResponseInteractionPending;
    public bool CanChangeAuditRetentionNative => CanChangeAuditRetention && auditRetentionNativeLifetime();
    public string AuditRetentionStatus => auditRetentionConfiguration is null
        ? "Security record settings are unavailable. No settings were changed."
        : SettingsText.Describe(auditRetentionConfiguration.Get());

    private void OnAuditRetentionChanged(object? sender, EventArgs args) => uiDispatcher.Post(SynchronizeAuditRetention);

    private void SynchronizeAuditRetention()
    {
        if (disposed) { return; }
        auditImpactPreview?.Retire("Preference refreshed or changed; preview retired.");
        SelectedAuditRetentionDays = auditRetentionConfiguration!.Get().Desired.Days;
        OnPropertyChanged(nameof(AuditRetentionStatus));
        OnPropertyChanged(nameof(SavedAuditRetentionDays));
        OnPropertyChanged(nameof(CanChangeAuditRetention));
        OnPropertyChanged(nameof(CanChangeAuditRetentionNative));
        OnPropertyChanged(nameof(CanChangeDiagnosticRetention));
        OnPropertyChanged(nameof(CanChangeDiagnosticRetentionNative));
    }

    internal async Task ExecuteAuditRetentionCommandAsync(AuditRetentionCommand command,
        SecurityAuditInitiator initiator, CancellationToken cancellationToken = default)
    {
        auditImpactPreview?.Retire("Retention control request changed; preview retired.");
        var nativeLifetime = auditRetentionNativeLifetime;
        if (!CanChangeAuditRetention || initiator == SecurityAuditInitiator.LocalUser && !nativeLifetime())
        {
            if (!disposed) { Transcript = "To change security record storage, finish the pending question or approval and use the unlocked window that owns Settings."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify audit retention.", command.Error!);
            return;
        }
        var origin = OriginalOrigin(initiator);
        var hostEligible = CaptureConfigurationControlEligibility(origin);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var generation = voiceRecognition.Generation;
        bool Eligible() => hostEligible() && (initiator != SecurityAuditInitiator.LocalUser
            || ReferenceEquals(nativeLifetime, auditRetentionNativeLifetime) && nativeLifetime())
            && assistantNameConfiguration.Get().Revision == nameRevision
            && (origin != RequestOrigin.ActivatedVoice || voiceRecognition.Generation == generation);
        Func<bool> eligible = Eligible;
        if (command.Preview is { } preview)
        {
            await ExecuteAuditImpactPreviewAsync(preview, command.ActivationPrefixed, origin, initiator, eligible, cancellationToken);
            return;
        }
        auditRetentionControlActive = true;
        OnPropertyChanged(nameof(CanChangeAuditRetention));
        try
        {
            await auditRetentionConfiguration!.RefreshAsync(origin, eligible, cancellationToken);
            var saved = false;
            if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                var proposal = auditRetentionConfiguration.Propose(command.Operation == AppearanceCommandOperation.Reset ? null
                    : command.Value ?? throw new InvalidOperationException("Exact integer days are required."),
                    auditRetentionConfiguration.Get().Revision, CallPolicyRevision);
                saved = await auditRetentionConfiguration.ApplyAsync(proposal, origin, initiator, communicationPolicy, eligible, cancellationToken);
            }
            if (!eligible()) { return; }
            var result = AuditRetentionState.Serialize(auditRetentionConfiguration.Get(), CallPolicyRevision,
                command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset ? saved ? "saved" : "denied" : "observed");
            if (IsSpeaking) { Transcript = result; }
            else
            {
                PresentSettingResult(initiator, AuditRetentionCommand.OptionId, command.Operation, saved,
                    "Future-only audit retention.", result);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            PresentAuditRetentionFailure(initiator, "Choose exact integer audit days from 30 through 365.", "Enter a whole-number security record storage period from 30 through 365 days. Check the saved period before making another change.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
            or OperationCanceledException or TimeoutException)
        {
            auditRetentionConfiguration!.HoldUnavailable();
            ApplicationLog.Error(logger, exception, "Configuring future-only audit retention");
            PresentAuditRetentionFailure(initiator, "Security record storage period not confirmed.",
                "In Settings > Logging, choose Refresh from the Keep security records menu before making another change.");
        }
        finally
        {
            auditRetentionControlActive = false;
            SynchronizeAuditRetention();
        }
    }

    private void PresentAuditRetentionFailure(SecurityAuditInitiator initiator, string title, string error)
    {
        if (disposed) { return; }
        if (IsResponseInteractionPending || IsSpeaking) { Transcript = title + " " + error; }
        else { ShowSettingFailure(initiator, AuditRetentionCommand.OptionId, title, error); }
    }

    private async Task ExecuteAuditImpactPreviewAsync(AuditRetentionDays days, bool activationPrefixed,
        RequestOrigin origin, SecurityAuditInitiator initiator, Func<bool> eligible, CancellationToken token)
    {
        const string refused = "Security record preview needs a shorter storage period and current access. In Settings > Logging, choose a shorter Security audit period and use Refresh from its menu. Nothing was saved or deleted.";
        var owner = auditImpactOwnerRevision();
        var control = auditImpactControlRevision;
        bool Eligible() => eligible() && owner == auditImpactOwnerRevision() && control == auditImpactControlRevision
            && !IsProtectedCall && CanRevealPrivatePresentation
            && (origin != RequestOrigin.ActivatedVoice || activationPrefixed && voiceOwnershipEligible());
        if (auditImpactPreview is null || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || !Eligible()
            || origin == RequestOrigin.ActivatedVoice && (!IsSpeechResponseEnabled || IsSpeaking || textToSpeech.IsSpeaking))
        {
            ReportTranscriptFeedback(refused,
                actions: [new(ResponseActionKind.OpenSettings, "Open security record storage", "settings.logging.security-audit.audit-retention-days")]);
            return;
        }
        auditRetentionControlActive = true;
        auditImpactEligibility = Eligible;
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
            "retention.audit-impact-preview", SecurityAuditOutcome.Requested, initiator, "content-free-observation");
        try
        {
            await WriteAuditAsync(audit);
            await auditImpactPreview.PreviewAsync(days.Days.ToString(CultureInfo.InvariantCulture), origin, Eligible, token);
            var result = auditImpactPreview.Get();
            bool Current() => Eligible() && ReferenceEquals(result, auditImpactPreview.Get());
            if (result.RequiredAuthority is null || !Current())
            { throw new InvalidOperationException("Preview retired before readback."); }
            var text = $"Security record preview for {days.Days.ToString(CultureInfo.InvariantCulture)} days, at {LocalTimeDisplay.Format(result.CutoffUtc)}."
                + DescribeAuditImpact(result.RequiredAuthority) + DescribeAuditImpact(result.DiagnosticProjection)
                + " Nothing is saved or deleted.";
            if (origin == RequestOrigin.ActivatedVoice) { await SpeakExactQuestionAsync(text, Current, token); }
            if (!Current()) { throw new InvalidOperationException("Preview retired during readback."); }
            await CompleteAuditAsync(audit, SecurityAuditOutcome.Succeeded);
            if (Eligible()) { Transcript = text; }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException or TimeoutException or ArgumentOutOfRangeException)
        {
            auditImpactPreview.Retire(refused, reportWhenIdle: true);
            await CompleteAuditAsync(audit, SecurityAuditOutcome.Failed, "preview-unavailable");
            if (!disposed) { ReportTranscriptFeedback(refused,
                actions: [new(ResponseActionKind.OpenSettings, "Open security record storage", "settings.logging.security-audit.audit-retention-days")]); }
        }
        finally
        {
            auditRetentionControlActive = false;
            if (!disposed) { NotifyAuditImpactPreview(); }
        }
    }

    private async Task RefreshLoggingAuditDiscoveryAsync(RequestOrigin origin, Func<bool> eligible, CancellationToken token)
    {
        try { await auditRetentionConfiguration!.RefreshAsync(origin, eligible, token); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            auditRetentionConfiguration!.HoldUnavailable();
            ApplicationLog.Error(logger, exception, "Discovering independent audit-retention availability");
        }
    }
}
