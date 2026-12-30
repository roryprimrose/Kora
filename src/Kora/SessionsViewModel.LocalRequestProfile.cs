using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionRequestCommandService? localRequestCommands;
    private SessionRequestReview? localRequestReview;
    private ProviderCatalogueModel? localRequestModel;
    private ProviderProfileOption? localRequestReasoning;
    private ProviderProfileOption? localRequestContext;
    private long localRequestEpoch;
    private ProviderService requestProfileService = ProviderService.Local;

    public IReadOnlyList<ProviderService> RequestProfileServices { get; } =
        [ProviderService.Local, ProviderService.Copilot, ProviderService.Claude];
    public ProviderService RequestProfileService
    {
        get => requestProfileService;
        set
        {
            CancelLocalRequestProfile();
            requestProfileService = value;
            localRequestModel = null;
            localRequestReasoning = null;
            localRequestContext = null;
            NotifyLocalRequestProfile();
        }
    }

    private (ProviderCatalogueObservation? Observation, ProviderService Service) requestModelSource;
    public IReadOnlyList<ProviderCatalogueModel> LocalRequestModels
    {
        get
        {
            // Keep the bound list stable when choosing effort or context raises another notification.
            var observation = providerDraft?.Observation;
            if (requestModelSource != (observation, requestProfileService))
            {
                field = observation is not null && RequestProfileServices.Contains(requestProfileService)
                    && (requestProfileService != ProviderService.Local || observation.Installation == LocalProviderInstallation.Installed)
                    ? [.. ChatModelPicker.OrderForDisplay(observation.For(requestProfileService).Models, observation)] : [];
                requestModelSource = (observation, requestProfileService);
            }
            return field;
        }
    } = [];
    public ProviderCatalogueModel? LocalRequestModel
    {
        get => localRequestModel;
        set
        {
            CancelLocalRequestProfile();
            localRequestModel = value;
            localRequestReasoning = null;
            localRequestContext = null;
            NotifyLocalRequestProfile();
        }
    }
    public IReadOnlyList<ProviderProfileOption> LocalRequestReasonings => localRequestModel?.Reasoning ?? [];
    public IReadOnlyList<ProviderProfileOption> LocalRequestContexts => localRequestModel?.Context ?? [];
    public ProviderProfileOption? LocalRequestReasoning
    {
        get => localRequestReasoning;
        set { CancelLocalRequestProfile(); localRequestReasoning = value; NotifyLocalRequestProfile(); }
    }
    public ProviderProfileOption? LocalRequestContext
    {
        get => localRequestContext;
        set { CancelLocalRequestProfile(); localRequestContext = value; NotifyLocalRequestProfile(); }
    }
    public bool CanReviewLocalRequestProfile => CanSubmitConversation && !assistantReply && CanReviewProviders
        && localRequestModel is not null && localRequestReasoning is not null && localRequestContext is not null;
    public bool CanConfirmLocalRequestProfile => CanCompose && localRequestReview is not null;
    public string LocalRequestProfileText => !closed && access.CanInspect && localRequestReview is { } review
        ? "This request only - " + review.LocalRequestProfile!.Service + ". Your saved choices won't change.\nConversation: "
            + (review.Target.Metadata?.Name.Value ?? SessionName.Default)
            + DescribeRequestProfile(review.LocalRequestProfile)
            + "\nExpires: " + LocalTimeDisplay.Format(review.ExpiresAt)
            + "\nConfirm to send once. Session instructions still apply where allowed."
            + (review.LocalRequestProfile.Service == ProviderService.Local ? string.Empty
                : " This sends your message online. Each send is checked automatically.")
            + "\n\nMessage:\n" + review.Body
        : LocalRequestModels.Count == 0
            ? "No models are available for this service. Check the service in Settings > Models or choose another service."
            : "Choose the model, effort and context size, then review your message. Your saved choices won't change.";

    private static string DescribeRequestProfile(ProviderProfileTuple? profile) => profile is null
        ? "\nThis request stays on this device. No account or model profile is configured."
        : $"\nCurrent service: {profile.Service}. Account: {profile.Account.Value}. Model: {profile.Model.Value}."
            + $" Thinking level: {profile.Reasoning.Value}. Context size: {profile.Context.Value}.";

    public Task ReviewLocalRequestProfileAsync() => RunConversationAsync(async (target, live) =>
    {
        CancelLocalRequestProfile();
        var draft = providerDraft ?? throw new InvalidOperationException("Refresh providers for this exact Active session.");
        if (!RequestProfileServices.Contains(requestProfileService))
        { throw new InvalidOperationException("Choose an existing Local, Copilot or Claude request route."); }
        var current = draft.Observation.For(requestProfileService);
        if (requestProfileService == ProviderService.Local && draft.Observation.Installation != LocalProviderInstallation.Installed
            || localRequestModel is not { } model || !current.Models.Any(item => ReferenceEquals(item, model))
            || localRequestReasoning is not { } reasoning || !model.Reasoning.Any(item => ReferenceEquals(item, reasoning))
            || localRequestContext is not { } context || !model.Context.Any(item => ReferenceEquals(item, context)))
        { throw new InvalidOperationException("Explicitly select one complete currently advertised tuple. Nothing was submitted."); }
        var body = composerBody;
        var buffer = composerBufferRevision;
        var proposal = localRequestEpoch;
        var providersRevision = providerReviewRevision;
        bool SourceLive() => live() && access.CanControl && providerSurfaceOpen && localRequestEpoch == proposal
            && composerBufferRevision == buffer
            && providerReviewRevision == providersRevision;
        localRequestCommands ??= conversation!.CreateRequestCommands();
        var result = await localRequestCommands.ExecuteAsync(new(SessionCommandOperation.RequestReview,
            target.Authority.SessionId.Value, target.Authority.Generation.Value, target.Metadata?.Revision.Value ?? 0)
        {
            RequestBody = body,
            RequestLocalProfile = new(requestProfileService, current.Account!, current.Revision, model.Id, reasoning.Id, context.Id),
        }, RequestOrigin.LocalUi, SourceLive, lifetime.Token);
        if (!SourceLive()) { throw new OperationCanceledException("The original input, selection or tuple changed."); }
        localRequestReview = result.RequestReview;
        conversationStatus = "Check the model and your message, then confirm or cancel. Nothing has been sent or saved.";
    });

    internal Func<Task> CaptureLocalRequestProfileDecision(bool confirm)
    {
        var review = localRequestReview;
        return () => confirm ? ConfirmLocalRequestProfileAsync(review) : CancelExactLocalRequestProfile(review);
    }

    private Task CancelExactLocalRequestProfile(SessionRequestReview? review)
    {
        if (ReferenceEquals(review, localRequestReview)) { CancelLocalRequestProfile(); }
        return Task.CompletedTask;
    }

    public Task ConfirmLocalRequestProfileAsync() => ConfirmLocalRequestProfileAsync(localRequestReview);

    private Task ConfirmLocalRequestProfileAsync(SessionRequestReview? expected) => RunConversationAsync(async (_, _) =>
    {
        var review = localRequestReview ?? throw new InvalidOperationException("Review this exact original request first.");
        if (!ReferenceEquals(review, expected))
        { throw new InvalidOperationException("The selected request-only review changed. Confirm its current exact input separately."); }
        localRequestReview = null;
        var result = await localRequestCommands!.ExecuteAsync(new(SessionCommandOperation.RequestConfirm,
            review.Target.Authority.SessionId.Value) { RequestReviewId = review.Id },
            RequestOrigin.LocalUi, () => !closed && access.CanInspect && access.CanControl, lifetime.Token);
        var receipt = result.RequestSubmission!;
        if (receipt.Message.Outcome is not null) { PublishConversationCompletion(receipt.Message); }
        if (string.Equals(composerBody, review.Body, StringComparison.Ordinal))
        { composerBody = string.Empty; Interlocked.Increment(ref composerBufferRevision); }
        conversationStatus = receipt.Message.Outcome is not null && receipt.Message.AssistantResponse is null
            ? TerminalConversationStatus(receipt)
            : string.Empty;
    }, submission: true);

    public void CancelLocalRequestProfile()
    {
        localRequestEpoch++;
        localRequestCommands?.Retire();
        localRequestReview = null;
        NotifyLocalRequestProfile();
    }

    private void NotifyLocalRequestProfile()
    {
        foreach (var name in new[] { nameof(LocalRequestModels), nameof(LocalRequestModel), nameof(LocalRequestReasonings),
            nameof(LocalRequestContexts), nameof(LocalRequestReasoning), nameof(LocalRequestContext),
            nameof(RequestProfileService),
            nameof(CanReviewLocalRequestProfile), nameof(CanConfirmLocalRequestProfile), nameof(LocalRequestProfileText) })
        { OnPropertyChanged(name); }
    }
}
