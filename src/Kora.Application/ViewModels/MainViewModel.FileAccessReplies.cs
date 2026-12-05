using Kora.Application.Diagnostics;
using Kora.Application.Interaction.FileAccess;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Commands;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<FileAccessCardViewModel?> currentFileAccessCard = static () => null;
    private bool fileAccessReplyPending;

    /// <summary>Binds the single current script file-access card for exact typed and spoken answers.</summary>
    public void BindFileAccessCards(Func<FileAccessCardViewModel?> current)
    {
        ArgumentNullException.ThrowIfNull(current);
        currentFileAccessCard = current;
    }

    private bool HasCurrentFileAccessCard => currentFileAccessCard() is { IsCompleted: false };

    private async Task ExecuteFileAccessReplyAsync(FileAccessSpokenReply reply, string input, SecurityAuditInitiator initiator)
    {
        const string unavailable = "File access reply refused. Answer the one current file-access card exactly; nothing was allowed, denied or remembered.";
        var origin = OriginalOrigin(initiator);
        var callRevision = CallPolicyRevision;
        var card = currentFileAccessCard();
        // Never allow is as durable as Always, so a spoken Never needs the spoken-Always call setting too.
        var scope = reply.Decision is { } chosen ? FileAccessReview.RuleFor(chosen).Lifetime : OperationGrantScope.Once;
        bool Admitted() => !disposed && CanRevealPrivatePresentation && IsHostInputEligible && callRevision == CallPolicyRevision
            && card is { IsCompleted: false } && ReferenceEquals(card, currentFileAccessCard())
            && (origin != RequestOrigin.ActivatedVoice || IsVoiceEnabled && voiceOwnershipEligible())
            && new HostAuthorizationPolicy(true, true, IsProtectedCall, false,
                CallObservation.Settings.AllowSpokenApprovalsDuringCalls,
                CallObservation.Settings.AllowSpokenAlwaysApprovalsDuringCalls).AllowsApprovalChannel(origin, scope);
        if (fileAccessReplyPending || initiator is not (SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand)
            || origin == RequestOrigin.ActivatedVoice && !HasCurrentNameActivation(input) || !Admitted())
        { Transcript = unavailable; return; }

        fileAccessReplyPending = true;
        try
        {
            if (reply.ChooseAnotherFolder)
            {
                Transcript = "Choose the folder in the folder dialog, then answer the file-access card.";
                await card!.BrowseAsync(CancellationToken.None);
                return;
            }
            var choice = reply.Scope switch
            {
                FileAccessSpokenScope.ParentFolder => FileAccessScopeChoice.ParentFolder,
                FileAccessSpokenScope.SelectedFolder => FileAccessScopeChoice.OtherFolder,
                _ => FileAccessScopeChoice.Target,
            };
            if (reply.Decision is not { } decision || choice == FileAccessScopeChoice.ParentFolder && !card!.IsParentOffered
                || choice == FileAccessScopeChoice.OtherFolder && card!.OtherFolder is null)
            { Transcript = unavailable; return; }
            card!.Choice = choice;
            var readback = FileAccessReadback.For(card, decision);
            Transcript = readback;
            if (origin == RequestOrigin.ActivatedVoice)
            {
                await SpeakExactQuestionAsync(readback, () => Admitted() && card.Choice == choice, CancellationToken.None);
            }
            Transcript = card.Answer(decision, origin, Admitted)
                ? "File access answer recorded for the current card only."
                : card.Explanation.Length == 0 ? unavailable : card.Explanation;
        }
        catch (InvalidOperationException exception)
        {
            ApplicationLog.Error(logger, exception, "Answering the file-access card");
            Transcript = unavailable;
        }
        finally { fileAccessReplyPending = false; }
    }
}
