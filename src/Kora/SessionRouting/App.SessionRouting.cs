using Kora.Application.Hosting;
using Kora.Application.Configuration;
using Kora.Application.Hosting.SessionRouting;
using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Storage;

using Microsoft.Extensions.DependencyInjection;

namespace Kora;

public partial class App
{
    private SessionRoutingController? sessionRouting;

    private void BindSessionRouting(Kora.Application.ViewModels.MainViewModel main)
    {
        main.BindAutomationConversation(Services.GetRequiredService<AutomationConversationService>());
        main.BindSpokenSendReplyConfiguration(Services.GetRequiredService<SpokenSendReplyConfigurationService>());
        main.BindPromptSubmissionConfiguration(Services.GetRequiredService<PromptSubmissionConfigurationService>());
        main.BindRoutingAdviceConfiguration(Services.GetRequiredService<RoutingAdviceConfigurationService>());
        main.BindVoiceRoutingConfiguration(Services.GetRequiredService<VoiceRoutingConfigurationService>());
        main.BindSpokenSendReview(admitted =>
        {
            var workbench = (responseWindow
                ?? throw new InvalidOperationException("Spoken request review requires the owning response workbench.")).PrepareWorkbenchOwner();
            var panel = new SessionRequestReviewPanel();
            panel.Bind(main);
            var shown = false;
            workbench.ShowSessions(expanded: true, activate: false, preservePresentation: true);
            workbench.ShowNativeReview(panel, "Review original request", panel, admitted, value => shown = value, activate: false);
            return (() => shown && admitted(), () =>
            {
                workbench.RemoveNativeReview(panel);
                panel.Bind(null);
            });
        });
        main.BindSessionRoutingCaptureRelease(Kora.Application.Voice.HandsFreeVoiceContinuation.CaptureRelease.InvalidatedOnce);
        sessionRouting = new(main, Services.GetRequiredService<SessionWorkspaceService>(),
            Services.GetRequiredService<SessionConversationService>(), Services.GetRequiredService<ISessionWorkspaceAccess>(),
            Services.GetRequiredService<TimeProvider>(), Services.GetRequiredService<ISessionRelatednessMatcher>(),
            Services.GetRequiredService<SessionRoutingControlAdmission>(),
            () => sessionsWindow?.RetainRoutingPresentation());
        sessionRouting.Bind();
        sessionRouting.BindWorkbench((responseWindow
            ?? throw new InvalidOperationException("Session routing requires the owning response workbench.")).PrepareWorkbenchOwner);
    }
}
