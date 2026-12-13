using Kora.Application.Presentation;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    public bool IsHostedModelReviewOpen => providerProposal is { AuthorizesHostedProcessing: true };
    public bool IsChatModelListOpen => !IsChatModelDetailOpen && !IsHostedModelReviewOpen;
    public string HostedModelReviewDescription => IsHostedModelReviewOpen
        ? ModelSelectionText.HostedModelReview(providerProposal!) : string.Empty;
    public bool CanConfirmHostedModel => IsHostedModelReviewOpen && CanConfirmProviders
        && HostedModelExecutionAvailable;
    private bool HostedModelExecutionAvailable => SettingsFeedbackModel is null
        || SettingsFeedbackModel.CanObserveChatModelExecution && SettingsFeedbackModel.ObserveChatModelExecution().HostedModelsEnabled;

    public void CancelHostedModelReview()
    {
        if (providerProposal is { AuthorizesHostedProcessing: true } proposal)
        {
            providers!.Retire(proposal);
            providerProposal = null;
        }
        chatModelStatus = null;
        NotifyHostedModelReview();
    }

    public async Task ConfirmHostedModelAsync()
    {
        if (!CanConfirmHostedModel || providerProposal is not { AuthorizesHostedProcessing: true } proposal)
        {
            chatModelStatus = "Online processing couldn't be confirmed. Check online models in Settings > Models, then choose the model again. Nothing was sent.";
            NotifyHostedModelReview();
            return;
        }
        var applied = false;
        await RunAsync(async () =>
        {
            var target = RequireSelected().Authority;
            var epoch = selectionEpoch;
            await providers!.Confirm(proposal, RequestOrigin.LocalUi,
                () => !closed && providerSurfaceOpen && access.CanControl && selected?.Authority == target
                    && selectionEpoch == epoch && ReferenceEquals(providerProposal, proposal)
                    && HostedModelExecutionAvailable,
                lifetime.Token);
            applied = true;
        });
        await RefreshProviders();
        chatModelStatus = applied ? null : "The model change couldn't be confirmed. " + Status;
        NotifyHostedModelReview();
    }

    private void NotifyHostedModelReview()
    {
        OnPropertyChanged(nameof(IsHostedModelReviewOpen));
        OnPropertyChanged(nameof(IsChatModelListOpen));
        OnPropertyChanged(nameof(HostedModelReviewDescription));
        OnPropertyChanged(nameof(CanConfirmHostedModel));
        OnPropertyChanged(nameof(ChatModelStatus));
    }
}
