using System.Text.Json;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionProviderDraft? providerDraft;
    private SessionProviderProposal? providerProposal;
    private long providerEpoch;
    private long providerReviewRevision;
    private SessionWorkspaceEntry? providerCopySource;
    private ProviderService providerService;
    private ProviderCatalogueModel? providerModel;
    private ProviderProfileOption? providerReasoning;
    private ProviderProfileOption? providerContext;
    private ProviderCatalogueModel? providerFieldModel;
    private ProviderProfileOption? providerFieldReasoning;
    private ProviderProfileOption? providerFieldContext;
    private string providerStatus = "Select a session and refresh. Until you change them, this session uses the model settings from Settings.";
    private bool providerSurfaceOpen = true;
    public void SetProviderSurfaceOpen(bool open)
    {
        providerSurfaceOpen = open;
        if (!open) { ClearProviderReview(); }
    }
    public IReadOnlyList<ProviderService> ProviderServices => ProviderProfileRules.ServiceChoices;
    public ProviderService ProviderService { get => providerService; set { providerService = value; InvalidateProviderProposal(); OnPropertyChanged(); } }
    public IReadOnlyList<ProviderCatalogueModel> ProviderModels => providerDraft?.Catalogue?.Models ?? [];
    public ProviderCatalogueModel? ProviderModel
    {
        get => providerModel;
        set
        {
            providerModel = value;
            providerReasoning = null;
            providerContext = null;
            InvalidateProviderProposal();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ProviderReasonings));
            OnPropertyChanged(nameof(ProviderContexts));
            OnPropertyChanged(nameof(ProviderReasoning));
            OnPropertyChanged(nameof(ProviderContext));
            OnPropertyChanged(nameof(CanReviewProviderModel));
        }
    }
    public IReadOnlyList<ProviderProfileOption> ProviderReasonings => providerModel?.Reasoning ?? [];
    public IReadOnlyList<ProviderProfileOption> ProviderContexts => providerModel?.Context ?? [];
    public ProviderProfileOption? ProviderReasoning { get => providerReasoning; set { providerReasoning = value; InvalidateProviderProposal(); OnPropertyChanged(); OnPropertyChanged(nameof(CanReviewProviderModel)); } }
    public ProviderProfileOption? ProviderContext { get => providerContext; set { providerContext = value; InvalidateProviderProposal(); OnPropertyChanged(); OnPropertyChanged(nameof(CanReviewProviderModel)); } }
    public ProviderCatalogueModel? ProviderFieldModel { get => providerFieldModel; set { providerFieldModel = value; InvalidateProviderProposal(); OnPropertyChanged(); OnPropertyChanged(nameof(CanReviewProviderModelField)); } }
    public ProviderProfileOption? ProviderFieldReasoning { get => providerFieldReasoning; set { providerFieldReasoning = value; InvalidateProviderProposal(); OnPropertyChanged(); OnPropertyChanged(nameof(CanReviewProviderReasoningField)); } }
    public ProviderProfileOption? ProviderFieldContext { get => providerFieldContext; set { providerFieldContext = value; InvalidateProviderProposal(); OnPropertyChanged(); OnPropertyChanged(nameof(CanReviewProviderContextField)); } }
    private ProviderCatalogueModel? EffectiveProviderModel => providerDraft?.Catalogue?.Models.SingleOrDefault(model => model.Id == providerDraft.Effective?.Model);
    public IReadOnlyList<ProviderProfileOption> ProviderFieldReasonings => EffectiveProviderModel?.Reasoning ?? [];
    public IReadOnlyList<ProviderProfileOption> ProviderFieldContexts => EffectiveProviderModel?.Context ?? [];
    public bool CanSelectProviderField => CanReviewProviders && providerDraft?.Effective is not null;
    public bool CanReviewProviderModelField => CanSelectProviderField && ProviderFieldModel is not null;
    public bool CanReviewProviderReasoningField => CanSelectProviderField && ProviderFieldReasoning is not null;
    public bool CanReviewProviderContextField => CanSelectProviderField && ProviderFieldContext is not null;
    public bool CanInspectProviders => CanRead && providers is not null && selected is not null;
    public IReadOnlyList<SessionWorkspaceEntry> ProviderCopySources => closed || !access.CanInspect ? [] : sessions?.Records ?? [];
    public SessionWorkspaceEntry? ProviderCopySource
    {
        get => closed || !access.CanInspect ? null : providerCopySource;
        set
        {
            if (ReferenceEquals(providerCopySource, value)) { return; }
            ClearProviderReview();
            providerCopySource = value is not null && ProviderCopySources.Any(entry => ReferenceEquals(entry, value)) ? value : null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanReviewProviderCopy));
        }
    }
    public bool CanReviewProviderCopy => CanRead && ProviderCopyAdmitted;
    private bool ProviderCopyAdmitted => !closed && access.CanInspect && providers is not null && providerSurfaceOpen && access.CanControl
        && selected?.Authority.IsActive == true && providerCopySource is not null
        && providerCopySource.Authority.SessionId != selected.Authority.SessionId
        && ProviderCopySources.Any(entry => ReferenceEquals(entry, providerCopySource));
    public bool CanReviewProviders => CanInspectProviders && access.CanControl && selected?.Authority.IsActive == true
        && providerDraft is { Saved.Held: false } && providerEpoch == selectionEpoch && providerDraft.Saved.Session == selected.Authority;
    public bool CanConfirmProviders => CanReviewProviders && providerProposal is not null;
    public string ChatCopyReview => CanConfirmProviders && providerProposal is { Source: not null } proposal
        && ProviderCopyAdmitted
        ? $"From: {providerCopySource!.Metadata?.Name.Value ?? SessionName.Default}\nTo: {InteractionTarget}"
            + "\nCurrent choices: " + DescribeCopy(proposal.Draft.Saved.Desired, proposal.PreviousEffective, proposal.Draft)
            + "\nAfter copying: " + DescribeCopy(proposal.Desired, proposal.ResultingEffective, proposal.Draft)
            + "\nOnly the saved choices change. Sign-ins and permissions aren't copied."
            + "\nConfirm by " + LocalTimeDisplay.Format(proposal.ExpiresAt) + "."
        : "Choose another conversation on this page. Review the changes before applying them.";

    private static string DescribeCopy(SessionProviderOverrides choices, ProviderProfileTuple? tuple, SessionProviderDraft draft)
    {
        var service = choices.Service is { } chosen ? ModelSelectionText.SpokenService(chosen) : "starting service";
        var result = $"{service}, {choices.Model?.Value ?? "starting model"}, "
            + $"{choices.Reasoning?.Value ?? "starting effort"}, {choices.Context?.Value ?? "starting context size"}.";
        return result + (tuple is null ? " No model is available." : "\n"
            + SettingsText.Describe(tuple, draft.Observation.For(tuple.Service), distinguishChoices: true));
    }

    internal Func<Task> CaptureProviderCopyDecision()
    {
        var expected = providerProposal;
        return () =>
        {
            if (ReferenceEquals(expected, providerProposal) && ProviderCopyAdmitted && CanConfirmProviders)
            { return ConfirmProviders(); }
            ReportNavigationStatus("The source or destination changed. Select the source again and review the model choices.");
            return Task.CompletedTask;
        };
    }
    public bool CanSelectProviderModel => CanReviewProviders && ProviderModels.Count != 0;
    public bool CanReviewProviderModel => CanReviewProviders && ProviderModels.Count != 0 && ProviderModel is not null
        && ProviderReasoning is not null && ProviderContext is not null;
    public string ProviderStatus => !closed && providerSurfaceOpen && access.CanInspect
        && providerEpoch == selectionEpoch && providerDraft?.Saved.Session == selected?.Authority
        ? providerStatus : "Select a session and refresh to see its model settings.";

    public Task RefreshProviders() => RefreshProviders(ListReloadTrigger.Native);

    private Task RefreshProviders(ListReloadTrigger trigger) => RunAsync(async () =>
    {
        var target = RequireSelected().Authority;
        var retained = providerDraft is not null && providerEpoch == selectionEpoch && providerDraft.Saved.Session == target;
        if (!retained) { ClearProviderReview(); }
        providerEpoch = selectionEpoch;
        var epoch = providerEpoch;
        var reviewRevision = providerReviewRevision;
        BeginChatModelCheck();
        var draft = await providers!.Inspect(target.SessionId, trigger.Origin,
            () => !closed && providerSurfaceOpen && access.CanInspect && providerReviewRevision == reviewRevision
                && selectionEpoch == epoch && selected?.Authority == target, lifetime.Token);
        if (closed || !providerSurfaceOpen || providerReviewRevision != reviewRevision
            || selectionEpoch != epoch || selected?.Authority != target) { providers.Discard(draft); return; }
        PublishProviderDraft(draft);
        }, origin: trigger.Origin, activityLinks: trigger.Links);

    private void PublishProviderDraft(SessionProviderDraft draft)
    {
        chatModelDraftRetired = false;
        if (providerDraft is { } previous && !ReferenceEquals(previous, draft)) { providers!.Discard(previous); }
        providerDraft = draft;
        ProviderService = draft.EffectiveService;
        ProviderModel = null;
        providerStatus = JsonSerializer.Serialize(new
        {
            scope = "This exact session only", draft.Saved, inherited = new
            {
                service = draft.Saved.Desired.Service is null, model = draft.Saved.Desired.Model is null,
                reasoning = draft.Saved.Desired.Reasoning is null, context = draft.Saved.Desired.Context is null,
            },
            draft.App, draft.Effective, draft.Status, catalogue = Provenance(draft),
            });
        CaptureChatModelLabel();
        OnPropertyChanged(nameof(ProviderModels));
        NotifyProviderReview();
    }

    public Task ReviewProviderCopy() => RunAsync(async () =>
    {
        if (!ProviderCopyAdmitted) { throw new InvalidOperationException("Choose an admitted source and a distinct active destination from the exact session metadata."); }
        var source = providerCopySource!;
        var destination = RequireSelected().Authority;
        ClearProviderReview();
        var epoch = selectionEpoch;
        var reviewRevision = providerReviewRevision;
        bool Eligible() => !closed && providerSurfaceOpen && access.CanControl && access.CanInspect
            && selectionEpoch == epoch && providerReviewRevision == reviewRevision && selected?.Authority == destination
            && ReferenceEquals(providerCopySource, source) && ProviderCopySources.Any(entry => ReferenceEquals(entry, source));
        var proposal = await providers!.ReviewCopy(source.Authority.SessionId, destination.SessionId,
            RequestOrigin.LocalUi, Eligible, lifetime.Token);
        if (!Eligible() || proposal.Source!.Saved.Session != source.Authority || proposal.Draft.Saved.Session != destination)
        {
            providers.Discard(proposal.Draft);
            providers.Retire(proposal);
            throw new InvalidOperationException("The source or destination metadata generation changed. Refresh and review exact sessions again.");
        }
        providerEpoch = epoch;
        providerDraft = proposal.Draft;
        providerProposal = proposal;
        providerStatus = JsonSerializer.Serialize(new
        {
            scope = "Review exact sparse copy: only this explicit active destination changes; source supplies no authority.",
            source = proposal.Source!.Saved, destination = proposal.Draft.Saved,
            previous = proposal.Draft.Saved.Desired, proposed = proposal.Desired,
            sourceEffective = proposal.Source.Effective, sourceStatus = proposal.Source.Status,
            proposal.PreviousEffective, proposal.ResultingEffective, destinationStatus = proposal.Draft.Status,
            proposal.AppRevision, proposal.ExpiresAt, sourceCatalogue = Provenance(proposal.Source),
            destinationCatalogue = Provenance(proposal.Draft),
        });
        NotifyProviderReview();
    });

    public Task ReviewProviderField(SessionProviderField? field, bool reset) => RunAsync(() =>
    {
        var draft = providerDraft ?? throw new InvalidOperationException("Refresh exact session provider policy first.");
        if (!access.CanControl || providerEpoch != selectionEpoch || draft.Saved.Session != selected?.Authority)
        { throw new InvalidOperationException("The native selected session, generation or review changed."); }
        providerProposal = reset ? providers!.Reset(draft, field)
            : field == SessionProviderField.Service ? providers!.SelectService(draft, ProviderService)
            : field is { } selectedField ? providers!.SelectField(draft, selectedField, selectedField switch
            {
                SessionProviderField.Model => ProviderFieldModel?.Id,
                SessionProviderField.Reasoning => ProviderFieldReasoning?.Id,
                SessionProviderField.Context => ProviderFieldContext?.Id,
                _ => null,
            } ?? throw new InvalidOperationException("Choose one exact advertised field. Missing/unavailable effective tuples require complete-profile review."))
            : providers!.Select(draft, field,
                ProviderModel ?? throw new InvalidOperationException("No current exact model selection. Production has no qualified catalogue."),
                ProviderReasoning ?? throw new InvalidOperationException("Choose exact advertised reasoning."),
                ProviderContext ?? throw new InvalidOperationException("Choose exact advertised context."));
        providerStatus = JsonSerializer.Serialize(new { scope = "Review only: this exact session; app preferences never written",
            session = draft.Saved.Session, revision = draft.Saved.Revision, saved = draft.Saved.Desired,
            proposed = providerProposal.Desired, field = providerProposal.Field?.ToString(), providerProposal.PreviousEffective,
            providerProposal.ResultingEffective, providerProposal.AppRevision, draft.Status, catalogue = Provenance(draft) });
        NotifyProviderReview();
        return Task.CompletedTask;
    });

    public Task ConfirmProviders() => RunAsync(async () =>
    {
        var proposal = providerProposal ?? throw new InvalidOperationException("Review one exact provider proposal first.");
        var target = RequireSelected().Authority;
        var epoch = selectionEpoch;
        var saved = await providers!.Confirm(proposal, RequestOrigin.LocalUi,
            () => !closed && providerSurfaceOpen && access.CanControl && selectionEpoch == epoch && selected?.Authority == target, lifetime.Token);
        if (closed || !providerSurfaceOpen || !access.CanInspect || selectionEpoch != epoch || selected?.Authority != target)
        { ClearProviderReview(); return; }
        ClearProviderReview();
        status = string.Empty;
        Detail = JsonSerializer.Serialize(saved);
    });

    public void ClearProviderReview()
    {
        RetireChatModelCheck();
        CancelLocalRequestProfile();
        localRequestModel = null;
        localRequestReasoning = null;
        localRequestContext = null;
        providerReviewRevision++;
        if (providerProposal is { } proposal) { providers?.Retire(proposal); }
        if (providerDraft is { } draft) { providers?.Discard(draft); }
        providerDraft = null;
        providerProposal = null;
        providerModel = null;
        providerReasoning = null;
        providerContext = null;
        providerFieldModel = null;
        providerFieldReasoning = null;
        providerFieldContext = null;
        NotifyProviderReview();
    }

    private void InvalidateProviderProposal()
    {
        if (providerDraft is null || providerProposal?.Source is not null) { providerReviewRevision++; }
        if (providerProposal is { } proposal) { providers?.Retire(proposal); }
        providerProposal = null;
        OnPropertyChanged(nameof(CanConfirmProviders));
        OnPropertyChanged(nameof(ChatCopyReview));
    }

    private void NotifyProviderReview()
    {
        NotifyLocalRequestProfile();
        OnPropertyChanged(nameof(ModelChipLabel));
        OnPropertyChanged(nameof(ProviderStatus));
        OnPropertyChanged(nameof(CanInspectProviders));
        OnPropertyChanged(nameof(ProviderCopySources));
        OnPropertyChanged(nameof(ProviderCopySource));
        OnPropertyChanged(nameof(CanReviewProviderCopy));
        OnPropertyChanged(nameof(CanReviewProviders));
        OnPropertyChanged(nameof(CanConfirmProviders));
        OnPropertyChanged(nameof(ChatCopyReview));
        OnPropertyChanged(nameof(CanReviewProviderModel));
        OnPropertyChanged(nameof(CanSelectProviderModel));
        OnPropertyChanged(nameof(ProviderFieldModel));
        OnPropertyChanged(nameof(ProviderFieldReasoning));
        OnPropertyChanged(nameof(ProviderFieldContext));
        OnPropertyChanged(nameof(ProviderFieldReasonings));
        OnPropertyChanged(nameof(ProviderFieldContexts));
        OnPropertyChanged(nameof(CanSelectProviderField));
        OnPropertyChanged(nameof(CanReviewProviderModelField));
        OnPropertyChanged(nameof(CanReviewProviderReasoningField));
        OnPropertyChanged(nameof(CanReviewProviderContextField));
    }
    private static ProviderCatalogueProvenance? Provenance(SessionProviderDraft draft) =>
        draft.Catalogue is { } current ? new(current.Service, current.Account, current.Revision,
            current.Status, current.ObservedAt, current.ValidUntil, current.Models.Count) : null;

    private sealed record ProviderCatalogueProvenance(ProviderService Service, ProviderAccountId? Account,
        HostRevision Revision, ProviderCatalogueStatus Status, DateTimeOffset ObservedAt, DateTimeOffset ValidUntil, int ModelCount);
}
