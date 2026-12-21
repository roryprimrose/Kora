using Kora.Core.Providers;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private void BindRequestChoices()
    {
        NativeSessionGesture.Bind(UseModelOnce, () =>
        {
            var current = CaptureChatSource();
            return () => current() && observedModel?.CanReviewComposerRequest == true
                ? Run(model => OpenRequestModelAsync(model, failed: false)) : Task.CompletedTask;
        });
        NativeSessionGesture.Bind(CopyModel, () =>
        {
            var current = CaptureChatSource();
            return () =>
            {
                if (current() && observedModel is { CanInspectProviders: true } model)
                {
                    OpenProfileChoice(model);
                    model.ProviderCopySource = null;
                    CopyProfilePanel.IsVisible = true;
                    CancelProviders.Focus();
                }
                return Task.CompletedTask;
            };
        });
        ReviewProviderCopy.Click += async (_, _) => await Run(model => model.ReviewProviderCopy());
        NativeSessionGesture.Bind(ConfirmProviders, () => CaptureDecision(model => model.CaptureProviderCopyDecision()));
        CancelProviders.Click += (_, _) => CloseProfileChoice();
        ReviewLocalRequestProfile.Click += async (_, _) => await Run(model => model.ReviewLocalRequestProfileAsync());
        ReviewFailedLocalProfile.Click += async (_, _) => await Run(model => model.ReviewFailedLocalProfileAsync());
        NativeSessionGesture.Bind(ConfirmLocalRequestProfile, () => CaptureDecision(model => model.CaptureLocalRequestProfileDecision(true)));
        CancelLocalRequestProfile.Click += (_, _) => CloseProfileChoice();
    }

    private void OpenProfileChoice(SessionsViewModel model)
    {
        ModelMenu.IsOpen = false;
        CloseProfileChoice();
        chatReviewOwner = model;
        model.SetProviderSurfaceOpen(true);
    }

    private async Task OpenRequestModelAsync(SessionsViewModel model, bool failed)
    {
        if (!model.CanCompose || !model.CanInspectProviders || !IsConversationPresented) { return; }
        OpenProfileChoice(model);
        RequestModelTitle.Text = failed ? "Try the failed request with an on-device model" : "Use a model for this message only";
        RequestProfileService.IsVisible = !failed;
        ReviewFailedLocalProfile.IsVisible = failed;
        ReviewLocalRequestProfile.IsVisible = !failed;
        model.RequestProfileService = ProviderService.Local;
        RequestModelPanel.IsVisible = true;
        await model.RefreshProviders();
        if (RequestModelPanel.IsVisible && chatReviewOwner == model) { CancelLocalRequestProfile.Focus(); }
    }

    private void CloseProfileChoice()
    {
        if (!RequestModelPanel.IsVisible && !CopyProfilePanel.IsVisible) { return; }
        RequestModelPanel.IsVisible = false;
        CopyProfilePanel.IsVisible = false;
        observedModel?.SetProviderSurfaceOpen(false);
    }
}
