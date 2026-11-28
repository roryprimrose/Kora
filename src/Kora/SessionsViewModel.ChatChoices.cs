using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Providers;

namespace Kora;

// Chat composer choices: the session permission level and model apply immediately when picked in the native UI.
internal sealed partial class SessionsViewModel
{
    private string? chatModelLabel;
    private long chatModelEpoch = -1;

    public string ModelChipLabel => chatModelEpoch == selectionEpoch && chatModelLabel is { } label ? label : "Model";
    public IReadOnlyList<ProviderCatalogueModel> ChatModels => ProviderModels;
    public bool HasChatModels => ProviderModels.Count != 0;

    public async Task LoadChatModelAsync()
    {
        if (!CanInspectProviders) { return; }
        await OpenChatModelsAsync();
        CloseChatModels();
    }

    public async Task OpenChatModelsAsync()
    {
        if (!CanInspectProviders) { return; }
        SetProviderSurfaceOpen(true);
        await RefreshProviders();
        CaptureChatModelLabel();
    }

    public void CloseChatModels() => SetProviderSurfaceOpen(false);

    public async Task ApplyChatModelAsync(ProviderCatalogueModel choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (providerDraft is not { } draft || !CanReviewProviders || Equals(draft.Effective?.Model, choice.Id)) { return; }
        if (draft.Effective is not null)
        {
            ProviderFieldModel = choice;
            await ReviewProviderField(SessionProviderField.Model, reset: false);
        }
        else
        {
            ProviderModel = choice;
            ProviderReasoning = choice.Reasoning.Count != 0 ? choice.Reasoning[0] : null;
            ProviderContext = choice.Context.Count != 0 ? choice.Context[0] : null;
            await ReviewProviderField(null, reset: false);
        }
        if (providerProposal is null) { return; }
        await ConfirmProviders();
        await RefreshProviders();
        CaptureChatModelLabel();
        if (chatModelEpoch == selectionEpoch)
        {
            status = "Model for this session: " + ModelChipLabel + ".";
            OnPropertyChanged(nameof(Status));
        }
    }

    public Task ApplyPermissionAsync(SessionPermissionLevel level)
    {
        if (!Enum.IsDefined(level)) { throw new ArgumentOutOfRangeException(nameof(level)); }
        if (!CanReviewPermission || permissionPolicy!.Level == level) { return Task.CompletedTask; }
        permissionChoice = level;
        reviewedPermission = level;
        return ConfirmPermissionAsync();
    }

    private void CaptureChatModelLabel()
    {
        if (providerDraft is not { } draft || providerEpoch != selectionEpoch) { return; }
        chatModelLabel = draft.Catalogue?.Models.FirstOrDefault(model => Equals(model.Id, draft.Effective?.Model))?.Label
            ?? draft.EffectiveService.ToString();
        chatModelEpoch = selectionEpoch;
        OnPropertyChanged(nameof(ModelChipLabel));
        OnPropertyChanged(nameof(ChatModels));
        OnPropertyChanged(nameof(HasChatModels));
    }
}
