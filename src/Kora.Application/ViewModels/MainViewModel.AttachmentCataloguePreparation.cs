using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private IAttachmentCataloguePreparation? attachmentCataloguePreparation;
    private long attachmentCatalogueBindingRevision;
    private long attachmentCatalogueComposerRevision;

    public void BindAttachmentCataloguePreparation(IAttachmentCataloguePreparation? presenter)
    {
        attachmentCataloguePreparation = presenter;
        Interlocked.Increment(ref attachmentCatalogueBindingRevision);
    }

    private Func<bool> CaptureCatalogueVoiceEligibility(AttachmentCataloguePreparationCommand command)
    {
        var name = assistantNameConfiguration.Get().Revision;
        var voiceOwner = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var binding = Interlocked.Read(ref attachmentCatalogueBindingRevision);
        var composer = Interlocked.Read(ref attachmentCatalogueComposerRevision);
        var owner = settingsOwnershipRevision();
        var ownerBinding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var inputRevision = Interlocked.Read(ref workspaceSurfaceInputRevision);
        Func<bool> lifetime = static () => true;
        SessionSelectedTarget? selection = null;
        try
        {
            if (command.UseSelectedTarget) { selection = CaptureSessionSelectedTarget(static () => true); }
            if ((command.SessionId is not null || command.IsSearch || command.UseSelectedTarget)
                && attachmentCataloguePreparation is { } presenter)
            { lifetime = presenter.CaptureLifetime(); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Capturing attachment catalogue native lifetime");
            return static () => false;
        }
        return () => assistantNameConfiguration.Get().Revision == name
            && Interlocked.Read(ref voiceOwnershipBindingRevision) == voiceOwner
            && Interlocked.Read(ref attachmentCatalogueBindingRevision) == binding
            && Interlocked.Read(ref attachmentCatalogueComposerRevision) == composer
            && settingsOwnershipRevision() == owner
            && Interlocked.Read(ref settingsOwnershipBindingRevision) == ownerBinding
            && Interlocked.Read(ref workspaceSurfaceInputRevision) == inputRevision + 1 && lifetime()
            && (selection is null || selection.IsCurrent());
    }

    private async Task PrepareAttachmentCatalogue(AttachmentCataloguePreparationCommand command,
        SecurityAuditInitiator initiator, ManualCallInput? originalInput)
    {
        var origin = OriginalOrigin(initiator);
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || !isAssistantNameAvailable || origin == RequestOrigin.ActivatedVoice && !command.IsActivated)
        {
            Transcript = "To prepare the attachment search, type the request or begin speaking with the current assistant name.";
            return;
        }
        if (command.IsHelp)
        {
            Transcript = AttachmentCataloguePreparationCommand.Syntax;
            return;
        }
        if (!command.IsSearch && command.SessionId is null && !command.UseSelectedTarget)
        {
            Transcript = "Attachment catalogue preparation refused. " + AttachmentCataloguePreparationCommand.Syntax;
            return;
        }
        var presenter = attachmentCataloguePreparation;
        if (presenter is null)
        {
            Transcript = "The attachment search window isn't available in this app instance. No search or file read was started.";
            return;
        }
        var input = originalInput ?? CaptureManualCallInput(origin, CallPolicyRevision);
        var owner = settingsOwnershipRevision();
        var ownerBinding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var binding = Interlocked.Read(ref attachmentCatalogueBindingRevision);
        var composer = Interlocked.Read(ref attachmentCatalogueComposerRevision);
        var revision = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var name = assistantNameConfiguration.Get().Revision;
        var initiallyAdmitted = input.NavigationInitiallyAdmitted && input.CatalogueEligible() && input.Eligible();
        SessionSelectedTarget? selection = null;
        bool Admitted() => initiallyAdmitted && input.Origin == origin && input.CatalogueEligible() && input.Eligible()
            && input.Revision == CallPolicyRevision && !IsProtectedCall && CanRevealPrivatePresentation
            && (origin != RequestOrigin.ActivatedVoice || voiceOwnershipEligible())
            && settingsOwnershipRevision() == owner
            && Interlocked.Read(ref settingsOwnershipBindingRevision) == ownerBinding
            && Interlocked.Read(ref attachmentCatalogueBindingRevision) == binding
            && Interlocked.Read(ref attachmentCatalogueComposerRevision) == composer
            && Interlocked.Read(ref workspaceSurfaceInputRevision) == revision
            && assistantNameConfiguration.Get().Revision == name
            && (selection is null || selection.IsCurrent());
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation, origin);
        try
        {
            if (command.UseSelectedTarget)
            {
                if (!Admitted()) { throw new InvalidOperationException("The selected conversation is unavailable."); }
                selection = CaptureSessionSelectedTarget(() => initiallyAdmitted && input.Eligible()
                    && input.CatalogueEligible() && (origin != RequestOrigin.ActivatedVoice
                        || IsPrivateSpeechPresentationEligible && IsSpeechOutputAvailable
                        && EffectiveResponseMode != Kora.Core.Voice.ResponseOutputMode.VisualOnly && !IsCallVisualOverrideActive));
                if (origin == RequestOrigin.ActivatedVoice)
                {
                    await SpeakExactQuestionAsync(selection.Readback, Admitted, CancellationToken.None);
                }
                if (!Admitted()) { throw new OperationCanceledException("The selected conversation changed."); }
                command = command with { SessionId = selection.Target.Authority.SessionId.Value };
            }
            var lifetime = presenter.CaptureLifetime();
            await uiDispatcher.InvokeAsync(async () =>
            {
                using var activity = continuation();
                if (!Admitted() || !lifetime())
                {
                    Transcript = "The attachment search window or access to it changed. Open the current search window before making a new request.";
                    activity.Complete(HostOperationOutcome.Cancelled);
                    return;
                }
                try
                {
                    if (command.IsSearch)
                    {
                        var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation,
                            "attachment.catalogue.search", initiator, "retained-attachment-metadata");
                        try
                        {
                            if (!Admitted() || !lifetime())
                            { throw new OperationCanceledException("Original catalogue search admission was revoked."); }
                            await presenter.Search(origin, () => Admitted() && lifetime());
                            if (!Admitted() || !lifetime())
                            { throw new OperationCanceledException("Original catalogue search admission was revoked."); }
                            await CompleteAuditAsync(audit, SecurityAuditOutcome.Succeeded);
                            Transcript = "Attachment search completed using all the visible filters together. "
                                + "Review metadata results on screen; results are not spoken. No file content was read.";
                        }
                        catch (Exception exception)
                        {
                            await CompleteAuditAsync(audit, exception is OperationCanceledException
                                ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed, "catalogue-search-unavailable");
                            throw;
                        }
                        activity.Complete(HostOperationOutcome.Completed);
                        return;
                    }
                    if (command.UseSelectedTarget)
                    {
                        var audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation,
                            "attachment.catalogue.prepare", initiator, "selected-conversation-filter");
                        try
                        {
                            if (!Admitted() || !lifetime())
                            { throw new OperationCanceledException("Selected catalogue preparation was revoked."); }
                            presenter.Prepare(command.SessionId!.Value, () => Admitted() && lifetime());
                            if (!Admitted() || !lifetime())
                            { throw new OperationCanceledException("Selected catalogue preparation was revoked."); }
                            await CompleteAuditAsync(audit, SecurityAuditOutcome.Succeeded);
                        }
                        catch (Exception exception)
                        {
                            await CompleteAuditAsync(audit, exception is OperationCanceledException
                                ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed, "catalogue-preparation-unavailable");
                            throw;
                        }
                    }
                    else { presenter.Prepare(command.SessionId!.Value, () => Admitted() && lifetime()); }
                    if (!Admitted() || !lifetime())
                    { throw new InvalidOperationException("Original catalogue preparation admission was revoked."); }
                    Transcript = "Attachment search filters are ready for review. No search or read has run. "
                        + "The other filters still apply together. Check every visible filter, then choose Search. "
                        + "The ID is only a search filter. It does not select a conversation, grant access or confirm that a saved copy exists.";
                    activity.Complete(HostOperationOutcome.Completed);
                }
                catch
                {
                    activity.Complete(HostOperationOutcome.Failed);
                    throw;
                }
            });
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Preparing the native attachment metadata catalogue");
            Transcript = command.IsSearch
                ? "Attachment catalogue search unavailable or revoked. No completion is claimed; review the open catalogue before retrying."
                : "Attachment catalogue preparation unavailable: native focus/preparation was not acknowledged. No search or read was authorized.";
        }
    }
}
