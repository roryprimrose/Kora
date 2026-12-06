using Kora.Application.Skills;
using OwnedSkillConfirmation = Kora.Application.Skills.OwnedSkillAuthoringCommand.Confirmation;

namespace Kora;

internal sealed partial class OwnedSkillEditorController
{
    private OwnedSkillAuthoringAuthority? confirmationInput;
    private Task spokenConfirmation = Task.CompletedTask;
    private bool confirmingSpokenReview;

    private IDisposable BindConfirmation(OwnedSkillConfirmation review) =>
        main.BindOwnedSkillConfirmation(review, confirmationInput
            ?? throw new InvalidOperationException("The original skill operation is unavailable."));

    private async Task ConfirmSpokenReview(OwnedSkillAuthoringCommand command, OwnedSkillAuthoringAuthority authority)
    {
        try
        {
            var review = await main.ReadOwnedSkillConfirmation(command, authority);
            if (review is null) { return; }
            var confirmed = await ChooseConfirmation(review, review.Current);
            if (!confirmed)
            { main.ReportHostInteractionFailure("The skill review changed before confirmation. Open the operation again and review the current skill."); }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or OperationCanceledException)
        {
            AuthoringFailed(logger, exception.GetType().Name);
            main.ReportHostInteractionFailure("The skill wasn't confirmed by voice. Readback is unavailable or the review is out of date. Use the current on-screen review.");
        }
        finally { confirmingSpokenReview = false; }
    }

    private static async Task<bool> ChooseConfirmation(OwnedSkillConfirmation review, Func<bool> current) =>
        await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => current() && review.Confirm());
}
