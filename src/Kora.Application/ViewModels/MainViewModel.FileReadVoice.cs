using System.Diagnostics;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private sealed record FileReadVoiceReview(LocalFileReview? File, LocalFolderReview? Folder,
        Func<bool> Eligible, long InputRevision, long SurfaceRevision);
    private FileReadVoiceReview? fileReadVoiceReview;
    private bool fileReadVoicePending;

    private async Task ExecuteFileReadVoiceAsync(LocalFileOperation operation, bool activationPrefixed)
    {
        const string refused = "File read not confirmed. Open a current file or folder review, then say confirm file read or confirm folder read. Kora must finish the readback before a separate exact confirmation.";
        var origin = HostActivity.RequireCurrent().Request.Origin;
        var call = CallPolicyRevision;
        var voice = Volatile.Read(ref voiceRecoveryRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var name = assistantNameConfiguration.Get().Revision;
        var owner = auditImpactOwnerRevision();
        var surface = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var input = Interlocked.Read(ref approvalPreparationRevision);
        bool Authority() => origin == RequestOrigin.ActivatedVoice && activationPrefixed
            && IsClipboardEligible(origin, call) && CanRevealPrivatePresentation
            && IsSpeechResponseEnabled
            && isAssistantNameAvailable && name == assistantNameConfiguration.Get().Revision
            && privacy == privacyObservation.Current.TopologyRevision && owner == auditImpactOwnerRevision()
            && IsVoiceEnabled && HasVoiceConsent && voiceOwnershipEligible()
            && voice == Volatile.Read(ref voiceRecoveryRevision)
            && !IsResponseInteractionPending && composerDictation?.IsActive != true
            && promptInputVoice?.IsActive != true && questionVoiceReplies?.IsActive != true
            && activeCustomizationVoice is null
            && (!IsProtectedCall || CallObservation.Settings.AllowSpokenApprovalsDuringCalls);
        bool Eligible() => Authority() && surface == Interlocked.Read(ref workspaceSurfaceInputRevision);
        if (filePreview is null || fileReadVoicePending || !Eligible())
        {
            fileReadVoiceReview = null;
            Transcript = refused;
            return;
        }
        fileReadVoicePending = true;
        try
        {
            var file = FileReview;
            var folder = FolderReview;
            if (operation == LocalFileOperation.CancelRead)
            {
                fileReadVoiceReview = null;
                filePreview.Clear();
                Transcript = "Local file read cancelled. No content was read.";
                return;
            }
            var isFolder = operation == LocalFileOperation.ConfirmFolderRead;
            if (isFolder ? folder is null || file is not null : file is null || folder is not null)
            {
                fileReadVoiceReview = null;
                Transcript = refused;
                return;
            }
            bool Reviewed() => Eligible() && ReferenceEquals(FileReview, file) && ReferenceEquals(FolderReview, folder);
            bool ReadEligible() => Eligible() && input == Interlocked.Read(ref approvalPreparationRevision);
            bool Current() => ReadEligible() && Reviewed();
            var previous = fileReadVoiceReview;
            fileReadVoiceReview = null;
            if (previous is not null)
            {
                if (!previous.Eligible() || input != previous.InputRevision + 1
                    || surface != previous.SurfaceRevision + 1
                    || !ReferenceEquals(previous.File, file) || !ReferenceEquals(previous.Folder, folder))
                { Transcript = refused; return; }
            }
            else
            {
                var path = file?.Metadata.CanonicalPath ?? folder!.Metadata.CanonicalPath;
                var targetName = path[(path.LastIndexOf('\\') + 1)..];
                var confirm = isFolder ? "confirm folder read" : "confirm file read";
                var readback = isFolder
                    ? $"Read folder {targetName}: {folder!.Metadata.CombinedBytes} bytes in {folder.Metadata.Files.Count} immediate files."
                    : $"Read file {targetName}: {file!.Metadata.ByteLength} bytes.";
                readback += " This review expires two minutes after it opens. One bounded local read of exactly the reviewed version follows."
                    + " Nothing is sent to a model. Say exactly " + confirm + " or cancel file read.";
                var reply = await SpeakExactQuestionAsync(readback, Current,
                    new(confirm, "cancel file read"), CancellationToken.None);
                if (!Current()) { Transcript = refused; return; }
                if (reply == false)
                {
                    filePreview.Clear();
                    Transcript = "Local file read cancelled. No content was read.";
                    return;
                }
                if (reply is null)
                {
                    if (!AreConversationalRepliesEnabled)
                    {
                        fileReadVoiceReview = new(file, folder, Authority, input, surface);
                        Transcript = "Readback complete. Use push-to-talk and separately say " + confirm + " or cancel file read.";
                    }
                    else { Transcript = refused; }
                    return;
                }
            }
            var original = file?.Request ?? folder!.Request;
            var cause = file?.Cause ?? folder!.Cause;
            var request = new HostRequest(new(Guid.NewGuid()), original.SessionId, original.TaskId, RequestOrigin.ActivatedVoice);
            using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request,
                [new ActivityLink(cause)]);
            // The broker owns exact review identity and generation during the read, when its public review is hidden.
            var outcome = isFolder
                ? await filePreview.ConfirmFolderAsync(folder!.ReviewId, ReadEligible, CancellationToken.None)
                : await filePreview.ConfirmAsync(file!.ReviewId, ReadEligible, CancellationToken.None);
            PresentFileOutcome(outcome);
            Transcript = outcome == LocalFileOutcome.Admitted ? "Exact local preview read completed. No content was sent to a model."
                : "Local preview read did not complete. Open a fresh review before confirming.";
            activity.Complete(outcome == LocalFileOutcome.Admitted ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            fileReadVoiceReview = null;
            // Playback/native exceptions can contain private source names; report only fixed recovery text.
            Transcript = refused;
        }
        finally { fileReadVoicePending = false; }
    }
}
