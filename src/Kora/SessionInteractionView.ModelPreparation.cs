using System.ComponentModel;
using Avalonia.Controls;
using Kora.Application.ViewModels;
using Kora.Core.Authorization;
using Kora.Core.Configuration;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private NativeViewLifetime? modelPreparationLifetime;
    private MainViewModel? modelPreparationHost;
    private SessionsViewModel? preparedModelSource;
    private WorkSessionAuthorization? preparedModelSession;
    private ModelExecutionSettings? preparedModelExecution;
    private long modelPreparationVisibility;
    private long preparedModelVisibility = -1;
    private long preparedModelPresentation = -1;
    private bool startingModelPreparation;
    private long preparedCatalogueGeneration = -1;
    internal Task ModelPreparationOperation { get; private set; } = Task.CompletedTask;

    private void BindChatModelPreparation()
    {
        AttachedToVisualTree += (_, _) =>
        {
            modelPreparationLifetime?.Dispose();
            if (TopLevel.GetTopLevel(this) is not Window owner) { return; }
            modelPreparationLifetime = new(this, owner, () => observedModel?.CanPresentDetails == true);
            modelPreparationLifetime.PresentationChanged += (_, _) =>
            {
                modelPreparationVisibility++;
                ScheduleChatModelPreparation();
            };
            ScheduleChatModelPreparation();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            modelPreparationVisibility++;
            modelPreparationLifetime?.Dispose();
            modelPreparationLifetime = null;
            ObserveModelPreparationHost();
        };
        PresentationChanged += (_, _) => ScheduleChatModelPreparation();
    }

    private void ScheduleChatModelPreparation()
    {
        ObserveModelPreparationHost();
        modelPreparationLifetime?.Refresh();
        if (startingModelPreparation || modelPreparationLifetime?.IsPresented != true || !IsConversationPresented
            || observedModel is not { CanPrepareChatModel: true, CanCompose: true } model
            || model.SelectedSessionRecord is not { } target)
        { return; }
        var execution = model.SettingsFeedbackModel!.ObserveChatModelExecution();
        if (ReferenceEquals(preparedModelSource, model) && preparedModelSession == target.Authority
            && preparedModelVisibility == modelPreparationVisibility
            && preparedModelPresentation == ConversationPresentationRevision && preparedModelExecution == execution
            && preparedCatalogueGeneration == model.ProviderCatalogueGeneration)
        { return; }
        startingModelPreparation = true;
        try
        {
            preparedModelSource = model;
            preparedModelSession = target.Authority;
            preparedModelExecution = execution;
            preparedCatalogueGeneration = model.ProviderCatalogueGeneration;
            preparedModelVisibility = modelPreparationVisibility;
            preparedModelPresentation = ConversationPresentationRevision;
            var visibility = modelPreparationVisibility;
            var presentation = ConversationPresentationRevision;
            var current = modelPreparationLifetime.Capture();
            bool SameView() => current() && visibility == modelPreparationVisibility && ReferenceEquals(model, observedModel);
            ModelPreparationOperation = PreparePresentedChatModelAsync(model,
                () => SameView() && presentation == ConversationPresentationRevision,
                () => SameView() && presentation != ConversationPresentationRevision
                    && IsConversationPresented && HasConversationPermissions);
        }
        finally { startingModelPreparation = false; }
    }

    private void ObserveModelPreparationHost()
    {
        var host = modelPreparationLifetime is null ? null : observedModel?.SettingsFeedbackModel;
        if (ReferenceEquals(host, modelPreparationHost)) { return; }
        if (modelPreparationHost is not null) { modelPreparationHost.PropertyChanged -= OnModelPreparationEligibilityChanged; }
        modelPreparationHost = host;
        if (host is not null) { host.PropertyChanged += OnModelPreparationEligibilityChanged; }
    }

    private void OnModelPreparationEligibilityChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.CopilotAccountStatus) or nameof(MainViewModel.ClaudeAccountStatus)
            or nameof(MainViewModel.CopilotCliDependency) or nameof(MainViewModel.IsCopilotSignInActive)
            or nameof(MainViewModel.ProviderCatalogueGeneration)
            or nameof(MainViewModel.HostedModelsEnabled) or nameof(MainViewModel.CanChangeProviderProfile))
        { observedModel?.NotifyChatModelAccounts(); }
        if (args.PropertyName is nameof(MainViewModel.IsProviderCataloguePreparationAvailable)
            or nameof(MainViewModel.ProviderProfileConfigurationStatus))
        { preparedModelVisibility = -1; ScheduleChatModelPreparation(); }
        if (args.PropertyName is nameof(MainViewModel.LocalModelsEnabled) or nameof(MainViewModel.HostedModelsEnabled)
            or nameof(MainViewModel.ProviderCatalogueGeneration))
        { ScheduleChatModelPreparation(); }
    }

    private static async Task PreparePresentedChatModelAsync(SessionsViewModel model, Func<bool> current, Func<bool> reflowed)
    {
        try { await model.PrepareChatModelAsync(current, reflowed); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            model.SettingsFeedbackModel?.ReportHostInteractionFailure(exception, "Models couldn't be checked.",
                "Open this conversation again to check its models. No replacement model was selected.");
        }
    }
}
