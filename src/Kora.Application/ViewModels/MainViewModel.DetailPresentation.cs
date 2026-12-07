using System.ComponentModel;

using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Presentation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private DetailPresentationConfigurationService? detailPresentation;
    private DetailPresentationReview? detailPresentationReview;
    private Func<bool> detailPresentationNativeLifetime = static () => false;
    private bool detailPresentationActive;
    private bool detailPresentationAvailable;
    private bool detailPresentationNativeAvailable;
    public AsyncCommand InspectDetailPresentationCommand { get; private set; } = null!;
    public AsyncCommand OfferDetailPresentationCommand { get; private set; } = null!;
    public AsyncCommand LinkOnlyDetailPresentationCommand { get; private set; } = null!;
    public AsyncCommand AutomaticDetailPresentationCommand { get; private set; } = null!;
    public AsyncCommand ResetDetailPresentationCommand { get; private set; } = null!;
    public AsyncCommand ConfirmDetailPresentationCommand { get; private set; } = null!;
    public AsyncCommand CancelDetailPresentationCommand { get; private set; } = null!;
    public string DetailPresentationStatus => detailPresentation?.Description ?? "Extra-details settings aren't available in this app instance. There is no available setup action here.";

    /// <summary>A plain note for Settings, shown only while the setting can't be used; the dropdown shows its value.</summary>
    public string? DetailPresentationNote => detailPresentation?.Current is null ? "This setting isn't available in this app instance. There is no available setup action here." : null;
    public string DetailPresentationReviewText => detailPresentationReview?.Description ?? "No detail preference change is awaiting confirmation.";
    public bool CanControlDetailPresentation => detailPresentation is not null && !disposed && !detailPresentationActive
        && IsCallMutationHostEligible && CanRevealPrivatePresentation && !IsResponseInteractionPending && !IsBusy && CanEnterRetainedAnswerRead;
    public bool CanControlDetailPresentationNative => CanControlDetailPresentation && detailPresentationNativeLifetime();

    public void BindDetailPresentationNativeLifetime(Func<bool> lifetime)
    {
        detailPresentationNativeLifetime = lifetime;
        CancelDetailPresentationReview();
        NotifyDetailPresentation();
    }

    private void InitializeDetailPresentation(DetailPresentationConfigurationService? service, Func<Func<Task>, AsyncCommand> create)
    {
        detailPresentation = service;
        PropertyChanged += OnDetailPresentationHostChanged;
        if (service is not null)
        {
            try { service.Observe(); }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            { ApplicationLog.Error(logger, exception, "Reading detail presentation preference"); }
            service.Changed += OnDetailPresentationChanged;
        }
        InspectDetailPresentationCommand = create(() => NativeDetailPresentation(new(DetailPresentationOperation.Inspect)));
        OfferDetailPresentationCommand = create(() => NativeDetailPresentation(new(DetailPresentationOperation.Review, DetailPresentationMode.Offer)));
        LinkOnlyDetailPresentationCommand = create(() => NativeDetailPresentation(new(DetailPresentationOperation.Review, DetailPresentationMode.LinkOnly)));
        AutomaticDetailPresentationCommand = create(() => NativeDetailPresentation(new(DetailPresentationOperation.Review, DetailPresentationMode.OpenAutomatically)));
        ResetDetailPresentationCommand = create(() => NativeDetailPresentation(new(DetailPresentationOperation.Reset)));
        ConfirmDetailPresentationCommand = create(() => NativeDetailPresentation(new(DetailPresentationOperation.Confirm)));
        CancelDetailPresentationCommand = create(() => NativeDetailPresentation(new(DetailPresentationOperation.Cancel)));
    }

    private Task NativeDetailPresentation(DetailPresentationCommand command) =>
        ExecuteDetailPresentation(command, SecurityAuditInitiator.LocalUser, null);

    private void CancelDetailPresentationReview()
    {
        detailPresentationReview = null;
        detailPresentation?.Cancel();
        OnPropertyChanged(nameof(DetailPresentationReviewText));
    }

    private void OnDetailPresentationChanged(object? sender, EventArgs args)
    {
        uiDispatcher.Post(() =>
        {
            if (disposed) { return; }
            if (Volatile.Read(ref ordinaryResponse) is { ModelAnswer: { } answer }
                && detailPresentation?.IsOfferCurrent(answer.OfferEpoch) == false)
            { DeclineCurrentDetailsOffer(); }
            NotifyDetailPresentation();
            OnPropertyChanged(nameof(IsDetailsOfferPending));
        });
    }

    private void NotifyDetailPresentation()
    {
        OnPropertyChanged(nameof(DetailPresentationStatus));
        OnPropertyChanged(nameof(DetailPresentationNote));
        OnPropertyChanged(nameof(SelectedDetailPresentationChoice));
        OnPropertyChanged(nameof(DetailPresentationReviewText));
        NotifyDetailPresentationAvailability();
    }

    public void NotifyResponseReadDecisionAvailability() => NotifyDetailPresentationAvailability();

    private void OnDetailPresentationHostChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (CanControlDetailPresentation != detailPresentationAvailable
            || CanControlDetailPresentationNative != detailPresentationNativeAvailable)
        { NotifyDetailPresentationAvailability(); }
    }

    private void OnDetailPresentationDecisionChanged(object? sender, EventArgs args) =>
        uiDispatcher.Post(() =>
        {
            if (!disposed) { NotifyDetailPresentationAvailability(); }
        });

    private void NotifyDetailPresentationAvailability()
    {
        detailPresentationAvailable = CanControlDetailPresentation;
        detailPresentationNativeAvailable = CanControlDetailPresentationNative;
        OnPropertyChanged(nameof(CanControlDetailPresentation));
        OnPropertyChanged(nameof(CanControlDetailPresentationNative));
    }

    private async Task ExecuteDetailPresentation(DetailPresentationCommand command, SecurityAuditInitiator initiator,
        ManualCallInput? originalInput)
    {
        var origin = OriginalOrigin(initiator);
        var native = detailPresentationNativeLifetime;
        if (!CanControlDetailPresentation || !detailPresentationSuggestionWork.IsCompleted || initiator is not
                (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || initiator == SecurityAuditInitiator.LocalUser && !native())
        {
            Transcript = "To change extra-details settings, use the unlocked window that owns this request. Finish the current task, dictation, question or approval first. Nothing was answered or cancelled.";
            return;
        }
        if (command.Operation == DetailPresentationOperation.Invalid)
        { Transcript = "Detail preference input not accepted. " + DetailPresentationCommand.Syntax; return; }
        if (command.Operation == DetailPresentationOperation.Cancel)
        {
            CancelDetailPresentationReview();
            Transcript = "Extra-details review cancelled. No setting was saved and no other interaction was cancelled.";
            return;
        }
        var service = detailPresentation!;
        var host = CaptureConfigurationControlEligibility(origin);
        var input = originalInput ?? CaptureManualCallInput(origin, CallPolicyRevision);
        var owner = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var name = assistantNameConfiguration.Get().Revision;
        var admittingInput = true;
        var admissionLost = false;
        string? refusal = null;
        bool Eligible()
        {
            var current = !disposed && host()
                && (!admittingInput || input.Eligible() && input.Origin == origin && input.Revision == CallPolicyRevision
                    && input.AssistantNameRevision == name && input.OwnershipBindingRevision == binding
                    && input.NavigationOwnerRevision == auditImpactOwnerRevision()
                    && input.InputRevision == Interlocked.Read(ref workspaceSurfaceInputRevision))
                && CanRevealPrivatePresentation && !IsBusy && CanEnterRetainedAnswerRead
                && settingsOwnershipRevision() == owner && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding
                && assistantNameConfiguration.Get().Revision == name
                && (initiator != SecurityAuditInitiator.LocalUser || ReferenceEquals(native, detailPresentationNativeLifetime) && native());
            admissionLost |= !current;
            return current;
        }
        detailPresentationActive = true;
        NotifyDetailPresentation();
        try
        {
            if (command.Operation == DetailPresentationOperation.Inspect)
            {
                CancelDetailPresentationReview();
                await service.InspectAsync(origin, Eligible, CancellationToken.None);
            }
            else if (command.Operation == DetailPresentationOperation.Confirm)
            {
                var candidate = detailPresentationReview ?? throw new InvalidOperationException("Review this exact change first; confirmation is separate.");
                detailPresentationReview = null;
                if (!await service.ConfirmAsync(candidate, origin, initiator, communicationPolicy, Eligible, CancellationToken.None))
                { throw new InvalidOperationException("Original call/channel policy denied detail preference confirmation."); }
            }
            else
            {
                CancelDetailPresentationReview();
                var value = command.Operation == DetailPresentationOperation.Reset ? DetailPresentationPreference.Default : command.Value;
                if (value is null)
                {
                    refusal = "Choose Offer, LinkOnly or OpenAutomatically for extra details, then review the change before confirming it.";
                    throw new InvalidOperationException("Choose a supported detail presentation mode.");
                }
                detailPresentationReview = await service.ReviewAsync(value.Value,
                    origin, CallPolicyRevision, communicationPolicy, Eligible, CancellationToken.None);
            }
            if (!Eligible()) { throw new InvalidOperationException("Detail preference host admission changed before presentation."); }
            Transcript = detailPresentationReview?.Description ?? service.Description;
            // A separate voice confirmation must supply its own freshly admitted capture generation.
            admittingInput = false;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            CancelDetailPresentationReview();
            ApplicationLog.Error(logger, exception, "Controlling reviewed detail presentation preference");
            if (!disposed)
            { ReportTranscriptFeedback("Detail preference not confirmed. " + (refusal ?? (admissionLost
                    ? "The original request or app access changed. Open the current extra-details setting and review the saved value and audit result before making another change."
                    : "The change or its saved outcome could not be confirmed. Review the saved value and audit result before making another change.")),
                actions: [new(ResponseActionKind.OpenSettings, "Open extra-details settings", "settings.responses.presentation.detail-presentation")]); }
        }
        finally { detailPresentationActive = false; NotifyDetailPresentation(); }
    }
}
