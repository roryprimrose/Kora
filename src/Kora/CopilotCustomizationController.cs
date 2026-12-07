using Kora.Application.Definitions;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.ViewModels;

namespace Kora;

internal sealed class CopilotCustomizationController(CopilotCustomizationWorkflow workflow)
{
    internal async Task RunAsync(CustomizationSnapshot saved, string target, string body, CustomizationView view,
        MainViewModel main, Func<bool> current, CancellationToken token)
    {
        var origin = Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin;
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Request);
        Func<bool>? voiceEligibility = origin == RequestOrigin.ActivatedVoice ? main.CaptureCustomizationHostedVoiceEligibility() : null;
        bool Live() => current() && (voiceEligibility is null || voiceEligibility());
        var description = HostedCustomizationController.Describe(saved, target, "Copilot");
        var review = await workflow.ReviewAsync(saved.Source, target, body, origin,
            async (disclosure, cancellation) => await Decide("Review exact selected source read",
                description + HostedCustomizationController.SourceReadback(saved, body) + "\n\n" + disclosure,
                "Read this exact source", cancellation),
            Live, token, () => continuation(), saved);
        Require();
        if (!await Decide("Review hosted source disclosure", description + "\n\n" + review.Text,
            "Authorize this exact hosted copy", token)) { return; }
        Require();
        using (var approval = continuation())
        {
            await workflow.ApproveHostedSourceAsync(review.Id, Live, token, origin);
            approval.Complete(HostOperationOutcome.Completed);
        }
        Require();
        if (!await Decide("Confirm exact conversation retention", description + "\n\n" + review.Text,
            "Retain and submit this one request", token)) { return; }
        Require();
        using var submission = continuation();
        var receipt = await workflow.ConfirmAsync(review.Id, Live, token, origin);
        submission.Complete(HostOperationOutcome.Completed);
        Require();
        view.Status.Text = "Original USER request retained in the reviewed Active conversation. HOST "
            + receipt.Message.Outcome + " / " + receipt.Message.Reason + "; task " + receipt.Task.State
            + ". It will not repeat automatically or continue customization.";
        await view.Review("Selected Copilot request receipt", view.Status.Text
            + (receipt.Message.AssistantResponse is { } answer ? "\n\nGenuine ASSISTANT answer\n" + answer.Body : "\nNo assistant answer retained."),
            token, "Close");

        async Task<bool> Decide(string title, string text, string choice, CancellationToken cancellation)
        {
            var decision = await view.ReviewHosted(title, text, choice, main, Live, cancellation);
            if (origin != RequestOrigin.ActivatedVoice || decision.Origin == RequestOrigin.ActivatedVoice)
            { origin = decision.Origin; continuation = decision.Continue; }
            voiceEligibility ??= decision.VoiceEligibility;
            return decision.Approved;
        }

        void Require()
        {
            token.ThrowIfCancellationRequested();
            if (!Live()) { throw new OperationCanceledException("Selected Copilot presentation or original request changed."); }
        }
    }
}
