using System.Globalization;
using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly DiagnosticRetentionConfigurationService? diagnosticRetentionConfiguration;
    private int selectedDiagnosticRetentionDays = DiagnosticRetentionDays.DefaultDays;
    private bool diagnosticRetentionControlActive;
    private Func<bool> diagnosticRetentionNativeLifetime = static () => false;

    public int? SavedDiagnosticRetentionDays => diagnosticRetentionConfiguration?.Get().Effective?.Days;
    public void BindDiagnosticRetentionNativeLifetime(Func<bool> lifetime)
    {
        diagnosticRetentionNativeLifetime = lifetime;
        Interlocked.Increment(ref diagnosticImpactControlRevision);
        diagnosticImpactPreview?.Retire("Native Settings lifetime changed; preview retired.");
        OnPropertyChanged(nameof(CanChangeDiagnosticRetentionNative));
        NotifyDiagnosticImpactPreview();
    }

    public IReadOnlyList<int> DiagnosticRetentionChoices { get; } =
        Enumerable.Range(DiagnosticRetentionDays.Minimum, DiagnosticRetentionDays.Maximum).ToArray();
    public int SelectedDiagnosticRetentionDays
    {
        get => selectedDiagnosticRetentionDays;
        set
        {
            var days = new DiagnosticRetentionDays(value).Days;
            if (selectedDiagnosticRetentionDays == days) { return; }
            selectedDiagnosticRetentionDays = days;
            Interlocked.Increment(ref diagnosticImpactControlRevision);
            diagnosticImpactPreview?.Retire("Future-only diagnostic draft edited; preview retired.");
            OnPropertyChanged(nameof(SelectedDiagnosticRetentionDays));
        }
    }
    public AsyncCommand RefreshDiagnosticRetentionCommand { get; }
    public AsyncCommand SaveDiagnosticRetentionCommand { get; }
    public AsyncCommand ResetDiagnosticRetentionCommand { get; }
    public bool CanChangeDiagnosticRetention => diagnosticRetentionConfiguration is not null && IsCallMutationHostEligible
        && !diagnosticRetentionControlActive && !auditRetentionControlActive && !IsResponseInteractionPending;
    public bool CanChangeDiagnosticRetentionNative => CanChangeDiagnosticRetention && diagnosticRetentionNativeLifetime();
    public string DiagnosticRetentionStatus => diagnosticRetentionConfiguration is null
        ? "Diagnostic storage settings are unavailable. No settings were changed."
        : SettingsText.Describe(diagnosticRetentionConfiguration.Get());

    private void OnDiagnosticRetentionChanged(object? sender, EventArgs args)
    {
        diagnosticImpactPreview?.Retire("Confirmed configuration changed; preview retired.");
        uiDispatcher.Post(SynchronizeDiagnosticRetention);
    }

    private void SynchronizeDiagnosticRetention()
    {
        if (disposed) { return; }
        if (diagnosticRetentionConfiguration!.Get().Desired is { } days) { SelectedDiagnosticRetentionDays = days.Days; }
        OnPropertyChanged(nameof(DiagnosticRetentionStatus));
        OnPropertyChanged(nameof(SavedDiagnosticRetentionDays));
        OnPropertyChanged(nameof(CanChangeDiagnosticRetention));
        OnPropertyChanged(nameof(CanChangeDiagnosticRetentionNative));
        NotifyDiagnosticImpactPreview();
    }

    internal async Task ExecuteDiagnosticRetentionCommandAsync(DiagnosticRetentionCommand command,
        SecurityAuditInitiator initiator, CancellationToken cancellationToken = default)
    {
        var nativeLifetime = diagnosticRetentionNativeLifetime;
        if (!CanChangeDiagnosticRetention || initiator == SecurityAuditInitiator.LocalUser && !nativeLifetime())
        {
            if (!disposed) { Transcript = "SQLite diagnostic retention requires the owning unlocked host and no pending exact question/approval."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify SQLite diagnostic retention.", command.Error!);
            return;
        }
        var origin = OriginalOrigin(initiator);
        var hostEligible = CaptureConfigurationControlEligibility(origin);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var generation = voiceRecognition.Generation;
        bool Eligible() => hostEligible() && (initiator != SecurityAuditInitiator.LocalUser
            || ReferenceEquals(nativeLifetime, diagnosticRetentionNativeLifetime) && nativeLifetime())
            && (command.Preview is null || assistantNameConfiguration.Get().Revision == nameRevision
                && (origin != RequestOrigin.ActivatedVoice || voiceRecognition.Generation == generation));
        Func<bool> eligible = Eligible;
        Interlocked.Increment(ref diagnosticImpactControlRevision);
        diagnosticImpactPreview?.Retire("Retention control request changed; preview retired.");
        if (command.Preview is { } preview)
        {
            await ExecuteDiagnosticImpactPreviewAsync(preview, command.ActivationPrefixed, origin, initiator, eligible, cancellationToken);
            return;
        }
        diagnosticRetentionControlActive = true;
        OnPropertyChanged(nameof(CanChangeDiagnosticRetention));
        try
        {
            await diagnosticRetentionConfiguration!.RefreshAsync(origin, eligible, cancellationToken);
            if (command.Operation == AppearanceCommandOperation.List && auditRetentionConfiguration is not null)
            {
                await RefreshLoggingAuditDiscoveryAsync(origin, eligible, cancellationToken);
            }
            var saved = false;
            if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                var proposal = diagnosticRetentionConfiguration.Propose(command.Operation == AppearanceCommandOperation.Reset ? null
                    : command.Value ?? throw new InvalidOperationException("Exact integer days are required."),
                    diagnosticRetentionConfiguration.Get().Revision, CallPolicyRevision);
                saved = await diagnosticRetentionConfiguration.ApplyAsync(proposal, origin, initiator, communicationPolicy, eligible, cancellationToken);
            }
            if (!eligible()) { return; }
            var result = DiagnosticRetentionState.Serialize(diagnosticRetentionConfiguration.Get(), CallPolicyRevision,
                command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset ? saved ? "saved" : "denied"
                    : command.Operation == AppearanceCommandOperation.List && auditRetentionConfiguration?.Get().Available == false ? "unavailable" : "observed",
                command.Operation == AppearanceCommandOperation.List ? auditRetentionConfiguration?.Get() : null);
            if (IsSpeaking) { Transcript = result; }
            else { PresentResponse(AssistantState.Information, "SQLite diagnostic retention.", result, refreshOutput: false); }
        }
        catch (ArgumentOutOfRangeException exception)
        {
            PresentDiagnosticRetentionFailure("Choose exact integer diagnostic days from 1 through 365.", exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException
            or OperationCanceledException or TimeoutException)
        {
            diagnosticRetentionConfiguration!.HoldUnavailable();
            ApplicationLog.Error(logger, exception, "Configuring SQLite diagnostic retention");
            PresentDiagnosticRetentionFailure("SQLite diagnostic retention not confirmed.", exception.Message);
        }
        finally
        {
            diagnosticRetentionControlActive = false;
            SynchronizeDiagnosticRetention();
        }

    }

    private void PresentDiagnosticRetentionFailure(string title, string error)
    {
        if (disposed) { return; }
        if (IsResponseInteractionPending || IsSpeaking) { Transcript = title + " " + error; }
        else { ShowFailure(title, error); }
    }

    private async Task ExecuteDiagnosticImpactPreviewAsync(DiagnosticRetentionDays days, bool activationPrefixed,
        RequestOrigin origin, SecurityAuditInitiator initiator, Func<bool> eligible, CancellationToken token)
    {
        const string refused = "Diagnostic record preview is unavailable. Choose a shorter period in Settings and refresh its retention setting. Nothing was saved or deleted.";
        var owner = auditImpactOwnerRevision();
        var control = Interlocked.Read(ref diagnosticImpactControlRevision);
        bool Eligible() => eligible() && owner == auditImpactOwnerRevision()
            && control == Interlocked.Read(ref diagnosticImpactControlRevision) && !IsProtectedCall && CanRevealPrivatePresentation
            && (origin != RequestOrigin.ActivatedVoice || activationPrefixed && voiceOwnershipEligible());
        if (diagnosticImpactPreview is null || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || !Eligible()
            || origin == RequestOrigin.ActivatedVoice && (!IsSpeechResponseEnabled || IsSpeaking || textToSpeech.IsSpeaking))
        {
            Transcript = refused;
            return;
        }
        diagnosticRetentionControlActive = true;
        diagnosticImpactEligibility = Eligible;
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
            "retention.diagnostic-impact-preview", SecurityAuditOutcome.Requested, initiator, "content-free-observation");
        try
        {
            await WriteAuditAsync(audit);
            await diagnosticImpactPreview.PreviewAsync(days.Days.ToString(CultureInfo.InvariantCulture), origin, Eligible, token);
            var result = diagnosticImpactPreview.Get();
            bool Current() => Eligible() && ReferenceEquals(result, diagnosticImpactPreview.Get());
            if (result.Result is not { } snapshot || !Current())
            { throw new InvalidOperationException("Preview retired before readback."); }
            var text = $"Diagnostic record preview for {days.Days.ToString(CultureInfo.InvariantCulture)} days, at {LocalTimeDisplay.Format(result.CutoffUtc)}."
                + DescribeDiagnosticImpact(snapshot.Logs) + DescribeDiagnosticImpact(snapshot.Spans) + DescribeDiagnosticImpact(snapshot.Links)
                + " Nothing is saved or deleted. Security records and sessions are not included.";
            if (origin == RequestOrigin.ActivatedVoice) { await SpeakExactQuestionAsync(text, Current, token); }
            if (!Current()) { throw new InvalidOperationException("Preview retired during readback."); }
            await CompleteAuditAsync(audit, SecurityAuditOutcome.Succeeded);
            if (Eligible()) { Transcript = text; }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException or TimeoutException or ArgumentOutOfRangeException)
        {
            diagnosticImpactPreview.Retire(refused);
            await CompleteAuditAsync(audit, SecurityAuditOutcome.Failed, "preview-unavailable");
            if (!disposed) { Transcript = refused; }
        }
        finally
        {
            diagnosticRetentionControlActive = false;
            if (!disposed) { NotifyDiagnosticImpactPreview(); }
        }
    }
}
