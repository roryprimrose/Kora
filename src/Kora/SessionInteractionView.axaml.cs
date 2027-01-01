using System.ComponentModel;
using System.Text;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Core.Presentation;
using Kora.Core.Diagnostics;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Controls;
using Kora.Core.Conversation;
using Avalonia.Interactivity;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionInteractionView : UserControl
{
    internal Task Operation { get; private set; } = Task.CompletedTask;
    internal Task CancellationOperation { get; private set; } = Task.CompletedTask;
    private SessionDetailView? activeDetails;
    private SessionsViewModel? observedModel;
    private object? automaticSelectionSource;
    private readonly ReplyPresentationFence replyPresentation;
    private NativeViewLifetime? auditPresentation;
    private CancellationTokenSource? switcherRead;
    private Func<bool>? switcherSource;
    private CancellationTokenSource? attachmentRead;
    private Func<bool>? attachmentSource;
    private readonly ConversationViewport conversationReader;
    private Guid? selectedSession;
    private readonly Dictionary<DetailContentReference, DetailReadingPosition> readingPositions = [];
    private GridLength conversationWidth = new(1, GridUnitType.Star);
    private GridLength detailWidth = new(1, GridUnitType.Star);
    private NamedTextBlock? evidenceBody;
    private TextBlock? requestTechnicalDetails;
    private DetailContentReference? activeEvidenceReference;
    private Func<bool>? evidenceAdmission;
    private Func<CancellationToken, Task<bool>>? validateEvidence;
    private CancellationTokenSource? evidenceLifetime;
    private readonly DispatcherTimer evidenceValidation = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool validatingEvidence;
    private readonly EventHandler<RoutedEventArgs> detailCommandClick;
    internal Task EvidenceValidationOperation { get; private set; } = Task.CompletedTask;
    internal bool DetailsVisible => DetailsPane.IsVisible;
    internal IObservable<bool> DetailsVisibility => DetailsPane.GetObservable(IsVisibleProperty);
    internal (Guid RequestId, DetailContentReference Reference, Func<bool> IsCurrent)? CaptureDisplayedAnswer()
    {
        var view = activeDetails;
        var content = view?.Content;
        var model = observedModel;
        var revision = documentTabRevision;
        var source = model?.CaptureNavigationEligibility();
        bool Current() => IsEffectivelyVisible && DetailsPane.IsEffectivelyVisible
            && ReferenceEquals(activeDetails, view) && ReferenceEquals(view?.Content, content)
            && ReferenceEquals(observedModel, model) && revision == documentTabRevision
            && source?.Invoke() == true && content?.Origin == DetailContentOrigin.RetainedAssistant
            && content.ConversationMessage?.Request.SessionId == model?.SelectedSessionRecord?.Authority.SessionId
            && TopLevel.GetTopLevel(this) is ResponseWindow { IsVisible: true, WindowState: not WindowState.Minimized };
        return Current() && content?.ConversationMessage is { } message
            ? (message.Request.RequestId.Value, content.Reference, Current) : null;
    }
    internal void RetireOfferedDetails(DetailContentReference reference)
    {
        if (activeDetails?.Reference == reference) { activeDetails.ClearAndClose(); }
    }
    internal bool IsConversationPresented => IsEffectivelyVisible && ConversationPane.IsEffectivelyVisible
        && TopLevel.GetTopLevel(this) is Window { IsVisible: true, WindowState: not WindowState.Minimized }
        && ConversationTabs.SelectedItem == ConversationTab;
    private long conversationPresentationRevision;
    internal long ConversationPresentationRevision => Interlocked.Read(ref conversationPresentationRevision);

    public SessionInteractionView()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            var wasPresented = ConversationPane.IsEffectivelyVisible;
            UpdateResponsiveLayout();
            if (wasPresented != ConversationPane.IsEffectivelyVisible) { RetireResponsivePresentation(resize: true); }
        };
        ObserveAutomaticDetailsInput();
        conversationReader = new(this, ConversationScroll, ConversationMessageItems, ConversationUpdateItems, ConversationReaderStatus);
        conversationReader.FollowingChanged += OnFollowingChanged;
        replyPresentation = new(this);
        AttachedToVisualTree += (_, _) =>
        {
            auditPresentation?.Dispose();
            auditPresentation = TopLevel.GetTopLevel(this) is Window owner
                ? new(this, owner, () => observedModel?.CanPresentDetails == true) : null;
            if (auditPresentation is { } presentation)
            {
                presentation.PresentationChanged += (_, _) =>
                {
                    if (!presentation.IsPresented) { ClearNewChatInput(); RetireSessionSwitcher(); AttachmentMenu.IsOpen = false; }
                    CheckToolsPresentation();
                    UpdateChatReviewPresentation();
                };
                UpdateChatReviewPresentation();
            }
        };
        BindChatModelPreparation();
        BindSessionGroups();
        BindSessionLifecycle();
        BindContextActions();
        BindSessionReviews();
        BindTools();
        ConversationTabs.SelectionChanged += (_, args) =>
        {
            if (!ReferenceEquals(args.Source, ConversationTabs)) { return; }
            Interlocked.Increment(ref conversationPresentationRevision);
            replyPresentation.Retire();
            CloseTools();
            UpdateChatReviewPresentation();
            conversationReader.Suspend();
            ScheduleChatModelPreparation();
        };
        NextSessions.Click += async (_, _) => await NextSessionsPageAsync();
        OpenSessionItem.Click += async (_, _) => await Run(model => model.InspectAttentionAsync());
        ListenSessionItem.Click += async (_, _) => await Run(model => model.InspectAttentionAsync(SessionAttentionAction.Listen));
        ReviewSessionItem.Click += async (_, _) => await Run(model => model.InspectAttentionAsync(SessionAttentionAction.Review));
        DismissSessionItem.Click += async (_, _) => await Run(model => model.InspectAttentionAsync(SessionAttentionAction.Dismiss));
        SnoozeSessionItem.Click += async (_, _) => await Run(model => model.InspectAttentionAsync(SessionAttentionAction.Snooze));
        BindContentSearch();
        NativeSessionGesture.Bind(ConfirmNativeRetry, () => CaptureDecision(model => model.CaptureNativeRetryDecision()));
        ReviewMessageEdit.Click += async (_, _) =>
        {
            if (!ReviewMessageEdit.IsEffectivelyVisible || !ReviewMessageEdit.IsEffectivelyEnabled) { return; }
            var native = replyPresentation.Capture();
            await Run(current => current.ReviewMessageEditAsync(native));
            if (native() && NativeRetrySummary.IsEffectivelyVisible) { NativeRetrySummary.Focus(); }
        };
        CancelMessageEdit.Click += (_, _) => observedModel?.CancelNativeRetry();
        CancelNativeRetry.Click += (_, _) => (DataContext as SessionsViewModel)?.CancelNativeRetry();
        NextConversation.Click += async (_, _) => await Run(model => model.ReadConversationAsync(next: true));
        NewConversationUpdates.Click += async (_, _) =>
        {
            var admitted = conversationReader.CaptureAdmission();
            if (admitted()) { await Run(model => model.ReadLatestConversationAsync(admitted)); }
        };
        ReadSessionLogs.Click += async (_, _) => await Run(model => model.ReadEvidenceDetailsAsync(EvidenceSource.Log));
        ReadSessionAudit.Click += async (_, _) => await Run(model => model.ReadEvidenceDetailsAsync(EvidenceSource.AuthorityAudit));
        NativeSessionGesture.Bind(CheckWork, CaptureWorkCheck);
        AttachmentMenu.Opened += async (_, _) => await (Operation = OpenAttachmentMenuAsync());
        AttachmentMenu.Closed += (_, _) => RetireAttachmentMenu();
        NativeSessionGesture.Bind(AttachFile, () => CaptureAttachmentAction(AttachFile, model => model.OpenAttachment(attach: true)));
        NativeSessionGesture.Bind(InspectAttachment, () => CaptureAttachmentAction(InspectAttachment, model => model.OpenAttachment(attach: false)));
        NativeSessionGesture.Bind(AnswerAttachment, () => CaptureAttachmentAction(AnswerAttachment, model => model.OpenAttachmentAnswerAsync()));
        ReadActivity.Click += async (_, _) => { ShowRecordedActivity(); await Run(model => model.ReadHistoryAsync()); };
        NextActivity.Click += async (_, _) => await Run(model => model.ReadHistoryAsync(next: true));
        ActivityDetails.Click += async (_, _) => await Run(model => model.OpenHistoryDetailAsync());
        Func<bool> CaptureSubmit()
        {
            var source = CaptureChatSource();
            var owner = auditPresentation;
            var active = IsConversationPresented && owner?.IsActive == true;
            return () => active && owner?.IsActive == true && source();
        }
        SubmitMessage.Click += async (_, _) => await Run(model => model.SubmitConversationAsync(null, presented: CaptureSubmit()));
        NativeComposerSubmitBinding.Bind(SessionComposer, SubmitMessage,
            () => DataContext is SessionsViewModel { EnterSubmitsPrompt: true });
        PromptSubmissionMenu.Attach(SubmitOptions, mode => Run(model => model.SubmitConversationAsync(mode, presented: CaptureSubmit())));
        StopLocalAnswer.Click += async (_, _) =>
        {
            if (DataContext is SessionsViewModel model)
            { await (CancellationOperation = model.CancelRunningConversationAsync()); }
        };
        foreach (var list in SessionLists)
        {
            list.SelectionChanged += async (_, args) =>
            {
                if (!updatingSessionGroups && list.IsEffectivelyVisible
                    && args.AddedItems.Count == 1 && args.AddedItems[0] is SessionWorkspaceEntry entry
                    && DataContext is SessionsViewModel selectedModel
                    && (selectedModel.SelectedSessionRecord != entry
                        || selectedModel.HasContentSearch && selectedModel.SelectedContentOccurrence is null))
                {
                    if (!selectedModel.CanRead) { UpdateSessionGroups(); return; }
                    if (selectedModel.HasContentSearch)
                    {
                        await Run(model => model.OpenContentSessionAsync(entry));
                        RevealContentOccurrence();
                    }
                    else { await Run(model => SelectAndLoadAsync(model, entry)); }
                }
            };
        }
        ActivityList.SelectionChanged += (_, args) =>
        {
            if (DataContext is SessionsViewModel model && args.AddedItems.Count == 1
                && args.AddedItems[0] is SessionHistoryEvent entry)
            { model.SelectHistoryRecord(entry); }
        };
        NewConversation.Click += async (_, _) => await StartNewChatAsync(fromSidebar: true);
        SwitcherNewChat.Click += async (_, _) => await StartNewChatAsync();
        DiscardNewChatInput.Click += (_, _) =>
        {
            if (newChatInput is not { IsReadOnly: true }) { return; }
            ClearNewChatInput();
            FocusConversationInput();
        };
        SessionSwitcherMenu.Opened += async (_, _) => await (Operation = ReadSessionSwitcherAsync());
        SessionSwitcherMenu.Closed += (_, _) => RetireSessionSwitcher();
        BackToConversation.Click += (_, _) =>
        {
            if (!BackToConversation.IsEffectivelyVisible || !BackToConversation.IsEnabled) { return; }
            if (!FocusConversationOrigin(activeDetails?.Content))
            {
                RefreshReturnNavigation();
                DetailNavigationStatus.Text = "Return unavailable: the exact originating message is not currently accessible. "
                    + "Select its session and explicitly read the conversation; no replacement was chosen.";
            }
        };
        evidenceValidation.Tick += async (_, _) => await (EvidenceValidationOperation = RevalidateEvidenceAsync());
        ChatMenu.Opened += (_, _) => FocusManager.FindFirstFocusableElement(ChatMenuItems)?.Focus(NavigationMethod.Tab);
        CloseMenuOnSelection(ChatMenu);
        CloseMenuOnSelection(SessionSwitcherMenu);
        CloseMenuOnEscape(SessionSwitcherMenu, SessionSwitcherButton);
        CloseMenuOnEscape(ChatMenu, ChatMenuButton);
        NameMenuGroupHeader(ChatAnswerContextGroup);
        NameMenuGroupHeader(ChatRecordsGroup);
        CloseMenuOnEscape(AttachmentMenu, AttachmentButton);
        CloseMenuOnEscape(PermissionMenu, PermissionChip);
        CloseMenuOnEscape(ModelMenu, ModelChip);
        DetachedFromVisualTree += (_, _) =>
        {
            ClearNewChatInput();
            CloseTools();
            RetireSessionSwitcher();
            HideDetails();
            auditPresentation?.Dispose();
            auditPresentation = null;
            UpdateChatReviewPresentation();
        };
        DataContextChanged += (_, _) => ObserveModel();
#pragma warning disable MA0147 // Avalonia routed-event boundary; failures use logged model recovery.
        detailCommandClick = OnDetailCommandClicked;
#pragma warning restore MA0147
        AddHandler(Button.ClickEvent, detailCommandClick);
        PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty && !IsVisible) { HideDetails(); }
            if (args.Property == IsVisibleProperty)
            { Interlocked.Increment(ref conversationPresentationRevision); conversationReader.Suspend(); }
        };
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; failures are caught and reported through logged model recovery.")]
    private async void OnDetailCommandClicked(object? sender, RoutedEventArgs args)
    {
        try
        {
            if (args.Source is Button { DataContext: SessionsViewModel.ChatNotice notice } noticeChoice)
            {
                args.Handled = true;
                await Run(model => OpenNoticeAsync(model, notice, noticeChoice));
            }
            else if (args.Source is Button { Name: "OpenAssistantConversationDetail", DataContext: ConversationMessage answerSource }
                && observedModel is { } answerModel && IsConversationPresented)
            { answerModel.SelectedAnswerRecord = answerSource; }
            else if (args.Source is Button { Name: "ReviewRegisteredSettingSuggestion", DataContext: ConversationMessage })
            { chatReviewOwner = observedModel; }
            else if (args.Source is Button { Name: "ReviewExpiredOrdinary" or "ReadSelectedAnswer"
                    or "ReviewModelHistoryContext", DataContext: ConversationMessage messageSource } choice)
            {
                args.Handled = true;
                await Run(model => ReviewMessageAsync(model, messageSource, choice));
            }
            else if (args.Source is Button { Name: "RetryConversationMessage" or "EditConversationMessage" or "RetryFailedMessage",
                DataContext: ConversationMessage retry, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } action)
            {
                args.Handled = true;
                if (action.Name is "EditConversationMessage")
                {
                    observedModel?.BeginMessageEdit(retry);
                    if (EditedMessage.IsEffectivelyVisible) { EditedMessage.Focus(); }
                    return;
                }
                var native = replyPresentation.Capture();
                if (action.Name is "RetryFailedMessage")
                {
                    await Run(current => current.RetryFailedMessageAsync(retry, native));
                    return;
                }
                await Run(current => current.ReviewNativeRetryAsync(retry, native));
                if (native() && NativeRetrySummary.IsEffectivelyVisible) { NativeRetrySummary.Focus(); }
            }
            else if (args.Source is Button { Name: "ReadRequestAudit", DataContext: ConversationMessage request })
            {
                args.Handled = true;
                await ReadRequestAuditAsync(request);
            }
            else if (args.Source is Button { Name: "OpenSubmittedAnswerContext", DataContext: ConversationMessage answer })
            { args.Handled = true; await Run(current => current.OpenConversationDetailAsync(answer, submittedContext: true)); }
            else if (args.Source is Button { Name: "ReplyToAssistantAnswer", DataContext: ConversationMessage replySource }
                && DataContext is SessionsViewModel)
            {
                args.Handled = true;
                var presenter = replyPresentation.Capture();
                await Run(current => current.ReplyToAnswerAsync(replySource, presenter));
            }
            else if (args.Source is Button { Name: "ExportExactAssistantAnswer", DataContext: ConversationMessage exportSource })
            {
                args.Handled = true;
                var presenter = replyPresentation.Capture();
                await Run(current => current.ExportExactAnswerAsync(exportSource, presenter));
            }
            else if (args.Source is Button { Name: "OpenObservedResult", DataContext: ObservationDetailChoice observation })
            { args.Handled = true; await Run(current => current.OpenObservationAsync(observation)); }
            else if (args.Source is Button { Name: "OpenScreenshot", DataContext: ScreenshotThumbnail screenshot })
            { args.Handled = true; await Run(current => current.OpenScreenshotAsync(screenshot)); }
            else if (args.Source is Button { Name: "DeclineSessionDetailsOffer", DataContext: ConversationMessage message }
                && DataContext is SessionsViewModel model)
            { args.Handled = true; model.DismissDetailsOffer(message); }
            else if (args.Source is Button { Name: "OpenSessionEvidence", DataContext: SessionEvidenceDetail detail })
            { args.Handled = true; await Run(current => current.OpenEvidenceDetailsAsync(detail)); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { HideDetails(); observedModel?.ReportDetailPresentationFailure(exception); }
    }

    private async Task ReadRequestAuditAsync(ConversationMessage request, SessionEvidenceDetail? previous = null)
    {
        var model = observedModel
            ?? throw new InvalidOperationException("The original audit conversation is unavailable.");
        var native = replyPresentation.Capture();
        var owner = auditPresentation
            ?? throw new InvalidOperationException("The original native audit presenter is unavailable.");
        var source = owner.Capture();
        var presenting = false;
        bool Current() => ReferenceEquals(observedModel, model) && source() && (presenting || native());
        void Present(Action publish)
        {
            if (!Current()) { throw new OperationCanceledException("The original audit presenter was retired."); }
            owner.BeginNavigation();
            // Only this synchronous same-window layout handoff may retire the originating layout fence.
            presenting = true;
            try
            {
                publish();
                UpdateLayout();
            }
            finally
            {
                owner.EndNavigation();
                presenting = false;
                // An expanded window can finish resizing after publication. The audit belongs to Details,
                // not to the adjacent chat pane, which may disappear or reappear during that resize.
                native = replyPresentation.Capture(includeResize: false);
            }
        }
        await Run(current => current.ReadRequestEvidenceAsync(request, Current, previous, Present));
    }

    private void ObserveModel()
    {
        ClearNewChatInput();
        CloseTools();
        RetireSessionSwitcher();
        RetireChatReviews();
        UpdateReviewSurface(false);
        if (observedModel is not null)
        {
            observedModel.PropertyChanged -= OnModelChanged;
            observedModel.ReleaseAutomaticChatSelection(ReselectWhenClearedAsync);
            observedModel.SetSidebarSessionList(false);
        }
        HideDetails();
        observedModel = DataContext as SessionsViewModel;
        ClearDocumentTabs();
        conversationReader.Bind(observedModel);
        selectedSession = observedModel?.SelectedSessionRecord?.Authority.SessionId.Value;
        if (observedModel is not null) { observedModel.PropertyChanged += OnModelChanged; }
        UpdateChatReviewPresentation();
        UpdateSidebarListMode();
        UpdateSessionGroups();
        ScheduleChatModelPreparation();
    }

    /// <summary>Makes this view the chat workbench that keeps a chat open while its model presents a list.</summary>
    internal void KeepChatSelected() => observedModel?.BindAutomaticChatSelection(ReselectWhenClearedAsync);

    private void OnModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(SessionsViewModel.Sessions) or nameof(SessionsViewModel.SelectedListSession))
        { UpdateSessionGroups(); }
        auditPresentation?.Refresh();
        if (newChatInput is not null && observedModel?.ConversationReaderControl != newChatControl) { ClearNewChatInput(); }
        CheckToolsPresentation();
        if (switcherSource?.Invoke() == false) { RetireSessionSwitcher(); }
        if (attachmentSource?.Invoke() == false) { AttachmentMenu.IsOpen = false; }
        conversationReader.Refresh();
        UpdateNewMessagesLink();
        var current = observedModel?.SelectedSessionRecord?.Authority.SessionId.Value;
        if (current != selectedSession || observedModel?.CanPresentDetails == false) { RetireChatReviews(); }
        if (RetentionPanel.IsVisible && (current != selectedSession || observedModel is not { CanPresentDetails: true, HasRetentionTarget: true }))
        { CloseRetentionPanel(); }
        if (current != selectedSession || observedModel?.CanPresentDetails == false || evidenceAdmission?.Invoke() == false
            || permissions?.Admitted() == false
            || screenshotAdmission?.Invoke() == false
            || observedModel?.IsNoticeResult(activeDetails?.Content) == true
                && !observedModel.CanReturnToNoticeResult(activeDetails?.Content))
        {
            selectedSession = current;
            HideDetails();
            if (observedModel?.CanPresentDetails == false) { ClearDocumentTabs(); }
            else { PresentDocumentTabs(); }
        }
        RefreshReturnNavigation();
        ScheduleChatModelPreparation();
    }

    private ConversationMessage? ConversationOrigin(AdmittedDetailContent? content)
    {
        if (!IsVisible || observedModel?.CanPresentDetails != true
            || content?.Origin is not (DetailContentOrigin.RetainedConversation or DetailContentOrigin.RetainedAssistant
                or DetailContentOrigin.RetainedLocalObservation or DetailContentOrigin.RetainedAnswerContext)
            || content.ConversationMessage is not { } message
            || observedModel.SelectedSessionRecord?.Authority.SessionId != message.Request.SessionId)
        { return null; }
        return observedModel.ObservedConversationMessages.FirstOrDefault(current => current == message);
    }

    private void RefreshReturnNavigation()
    {
        DetailsHeading.IsVisible = permissions is null;
        var content = activeDetails?.Content;
        var notice = observedModel?.IsNoticeResult(content) == true;
        var showReturn = DetailsVisible && !IsNarrow && !HasConversationPermissions
            && (notice || content?.Origin == DetailContentOrigin.RetainedAnswerContext);
        BackToConversation.IsVisible = DetailNavigationStatus.IsVisible = showReturn;
        BackToConversation.IsEnabled = showReturn && (notice
            ? observedModel!.CanReturnToNoticeResult(content)
            : ConversationOrigin(content) is not null);
        if (!showReturn) { return; }
        BackToConversation.Content = notice ? "Back to notice" : "Back to conversation";
        DetailNavigationStatus.Text = BackToConversation.IsEnabled
            ? notice ? "Back to notice focuses the exact originating notice and leaves Details open."
                : "Back to conversation focuses the exact originating message and leaves Details open."
            : "Return unavailable: this view has no message on the currently observed conversation page. "
                + "Choose Hide details in the title bar to return to the conversation.";
    }

    private bool FocusConversationOrigin(AdmittedDetailContent? content)
    {
        if (observedModel?.IsNoticeResult(content) == true)
        { return observedModel.ReturnToNoticeResult(content); }
        if (content is null || ConversationOrigin(content) is not { } message) { return false; }
        ConversationTabs.SelectedItem = ConversationTab;
        UpdateLayout();
        var name = content.Origin == DetailContentOrigin.RetainedAnswerContext ? "OpenSubmittedAnswerContext"
            : content.Origin == DetailContentOrigin.RetainedLocalObservation ? "OpenObservedResult"
            : content.Origin == DetailContentOrigin.RetainedAssistant
            ? "OpenAssistantConversationDetail" : "OpenConversationDetail";
        var origin = ConversationTabs.GetVisualDescendants().OfType<Button>().FirstOrDefault(button =>
            string.Equals(button.Name, name, StringComparison.Ordinal)
            && (content.Origin == DetailContentOrigin.RetainedLocalObservation
                ? button.DataContext is ObservationDetailChoice choice && choice.Message == message && choice.Observation.Id == content.Reference.ItemId.Value
                : Equals(button.DataContext, message))
            && button.IsEffectivelyVisible && button.IsEnabled);
        if (origin is null || ConversationOrigin(content) != message) { return false; }
        origin.BringIntoView();
        return ConversationOrigin(content) == message && origin.Focus();
    }

    internal bool ShowDetails(SessionDetailView view, AdmittedDetailContent content)
    {
        if (!publishingAutomaticDetails) { automaticReaderEpoch++; }
        var subject = content.ConversationMessage?.Request.SessionId ?? content.HistorySession ?? content.SessionSource?.SessionId;
        var selected = observedModel?.SelectedSessionRecord?.Authority.SessionId;
        var hostDocument = content.Origin is DetailContentOrigin.FinalizedResponse
            or DetailContentOrigin.EmbeddedDocument or DetailContentOrigin.RetrievedWebResult;
        if (observedModel?.CanPresentDetails != true || !hostDocument && (subject is null || selected != subject))
        { return false; }
        if (TopLevel.GetTopLevel(this) is not ResponseWindow window || !window.PrepareDetailsLayout()) { return false; }
        if (!AdmitDocumentTab(new SessionContentTab(content.Reference, content.Title, hostDocument ? selected : subject,
            content.ConversationMessage?.Request.RequestId.Value, content.Origin))) { return false; }
        if (!ReferenceEquals(activeDetails, view)) { PrepareDocumentReader(content.Reference); }
        activeDetails = view;
        DetailsHeading.Text = content.Origin == DetailContentOrigin.FinalizedResponse
            ? "Current response details - not the selected conversation"
            : content.Origin == DetailContentOrigin.EmbeddedDocument ? "Embedded Kora guidance"
            : content.Origin == DetailContentOrigin.RetrievedWebResult ? "Exact external observation - not session authority" : "Session details";
        DetailsContent.Content = view.Reader;
        PresentDocumentTabs(content.Reference);
        RevealDetails();
        if (readingPositions.TryGetValue(content.Reference, out var position))
        { view.Reader.RestoreReadingPosition(position); }
        return true;
    }

    internal void RememberReadingPosition(DetailContentReference reference, DetailReadingPosition position)
    {
        if (observedModel?.CanPresentDetails != true) { return; }
        if (!readingPositions.ContainsKey(reference) && readingPositions.Count == 8) { readingPositions.Remove(readingPositions.Keys.First()); }
        readingPositions[reference] = position;
    }

    private void RevealDetails()
    {
        ReadingPanes.ColumnDefinitions[0].Width = conversationWidth;
        ReadingPanes.ColumnDefinitions[1].Width = new(6);
        ReadingPanes.ColumnDefinitions[2].Width = detailWidth;
        DetailsDivider.IsVisible = true;
        DetailsPane.IsVisible = true;
        narrowSidebarRequested = false;
        UpdateResponsiveLayout();
    }

    private void RememberSplit()
    {
        if (!DetailsVisible || previouslyNarrow || ActiveScreenshot is not null) { return; }
        conversationWidth = ReadingPanes.ColumnDefinitions[0].Width;
        detailWidth = ReadingPanes.ColumnDefinitions[2].Width;
    }

    internal void RemoveDetails(SessionDetailView view)
    {
        if (!ReferenceEquals(activeDetails, view)) { return; }
        RememberSplit();
        activeDetails = null;
        DetailsContent.Content = null;
        DetailsPane.IsVisible = false;
        DetailsDivider.IsVisible = false;
        ReadingPanes.ColumnDefinitions[1].Width = new(0);
        ReadingPanes.ColumnDefinitions[2].Width = new(0);
        UpdateResponsiveLayout();
        if (!publishingAutomaticDetails && IsVisible && observedModel?.CanPresentDetails == true) { FocusConversationInput(); }
    }

    internal void HideDetails(bool retireDocumentSelection = true)
    {
        if (retireDocumentSelection)
        {
            Interlocked.Increment(ref documentTabRevision);
            openingDocumentReference = null;
        }
        if (!publishingAutomaticDetails) { automaticReaderEpoch++; }
        RememberSplit();
        RetireConversationPermissions();
        evidenceValidation.Stop();
        var retired = evidenceLifetime;
        evidenceLifetime = null;
        validateEvidence = null;
        retired?.Cancel();
        if (!validatingEvidence) { retired?.Dispose(); }
        activeDetails?.ClearAndClose();
        if (evidenceBody is not null) { evidenceBody.Text = null; evidenceBody = null; }
        if (requestTechnicalDetails is not null) { requestTechnicalDetails.Text = null; requestTechnicalDetails = null; }
        evidenceAdmission = null;
        activeEvidenceReference = null;
        if (DetailsContent.Content is Control chooser) { DetailsContent.Content = null; chooser.DataContext = null; }
        ClearScreenshotDetails();
        DetailsPane.IsVisible = false;
        DetailsDivider.IsVisible = false;
        ReadingPanes.ColumnDefinitions[0].Width = conversationWidth;
        ReadingPanes.ColumnDefinitions[1].Width = new(0);
        ReadingPanes.ColumnDefinitions[2].Width = new(0);
        UpdateResponsiveLayout();
    }

    internal void HideDetailsAndRestoreFocus()
    {
        var origin = activeDetails?.Content;
        var returnToPermissions = HasConversationPermissions;
        HideDetails();
        if (returnToPermissions && ConversationPermissions.IsEffectivelyVisible && ConversationPermissions.Focus()) { return; }
        if (!FocusConversationOrigin(origin) && IsVisible && observedModel?.CanPresentDetails == true)
        { FocusConversationInput(); }
    }

    // Done sessions hide the message box; keep focus on the visible way back to composing.
    private void FocusConversationInput()
    {
        if (newChatInput?.Focus() == true) { return; }
        if (SessionComposer.IsEffectivelyVisible && SessionComposer.Focus()) { return; }
        if (ResumeDoneConversation.IsEffectivelyVisible && ResumeDoneConversation.IsEffectivelyEnabled
            && ResumeDoneConversation.Focus()) { return; }
        ConversationScroll.Focus();
    }

    internal bool ShowEvidence(SessionEvidenceDetail detail, Func<bool> admitted, Func<CancellationToken, Task<bool>> validate)
    {
        if (!admitted() || observedModel?.CanPresentDetails != true
            || TopLevel.GetTopLevel(this) is not ResponseWindow window || !window.PrepareDetailsLayout())
        { return false; }
        if (observedModel.SelectedSessionRecord is not { } target) { return false; }
        var reference = new DetailContentReference(new(detail.Id), 1);
        if (!AdmitDocumentTab(new SessionEvidenceTab(reference, detail.Heading, target.Authority.SessionId)))
        { return false; }
        PrepareDocumentReader(reference);
        activeEvidenceReference = reference;
        PresentDocumentTabs(reference);
        var body = new NamedTextBlock
        {
            Text = "Read-only · " + ActivityDisplay.PageSummary(detail.Page, detail.Query(target.Authority.SessionId))
                + "\n\n" + string.Join("\n\n", detail.Page.Records.Select(ActivityDisplay.Details))
                + (detail.RequestMessage is null ? "\n\n" + detail.Page.Disclosure : string.Empty),
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        evidenceBody = body;
        DetailsHeading.Text = detail.Heading;
        evidenceAdmission = admitted;
        validateEvidence = validate;
        evidenceLifetime = new();
        var reader = new ScrollViewer { VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        if (detail.RequestMessage is { } request)
        {
            var serialized = Encoding.UTF8.GetString(DurableEvidenceQuery.Serialize(detail.Page));
            requestTechnicalDetails = new TextBlock { Text = serialized, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            reader.Content = new StackPanel
            {
                Spacing = 12,
                Children = { body, new Expander { Header = "Technical details", Content = requestTechnicalDetails } },
            };
            var next = new Button
            {
                Name = "NextRequestAudit",
                Content = "Next request-audit snapshot page",
                IsEnabled = detail.Page.Cursor is not null,
            };
            Avalonia.Automation.AutomationProperties.SetName(next, "Read the next bounded page for this same exact request audit snapshot");
            next.Click += async (_, _) =>
            {
                try
                {
                    if (!ReferenceEquals(evidenceBody, body) || !admitted())
                    {
                        observedModel?.ReportDetailPresentationFailure(
                            new InvalidOperationException("The original request-audit page was retired; no newer page was selected."));
                        return;
                    }
                    await ReadRequestAuditAsync(request, detail);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    observedModel?.ReportDetailPresentationFailure(exception);
                    if (ReferenceEquals(evidenceBody, body)) { HideDetails(); }
                }
            };
            var disclosure = new TextBlock
            {
                Text = "Only this message's recorded actions are shown. A decision doesn't prove the action ran. Missing records don't mean it's running or succeeded.",
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            };
            var navigation = new StackPanel { Spacing = 6, Children = { disclosure, next } };
            var content = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 8 };
            content.Children.Add(navigation);
            Grid.SetRow(reader, 1);
            content.Children.Add(reader);
            DetailsContent.Content = content;
        }
        else { reader.Content = body; DetailsContent.Content = reader; }
        RevealDetails();
        if (!admitted()) { body.Text = null; HideDetails(); return false; }
        evidenceValidation.Start();
        return true;
    }

    internal async Task RevalidateEvidenceAsync()
    {
        if (validatingEvidence || evidenceLifetime is not { } lifetime || validateEvidence is not { } validate) { return; }
        validatingEvidence = true;
        try
        {
            if (!await validate(lifetime.Token) && ReferenceEquals(lifetime, evidenceLifetime)) { HideDetails(); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            observedModel?.ReportDetailPresentationFailure(exception);
            if (ReferenceEquals(lifetime, evidenceLifetime)) { HideDetails(); }
        }
        finally
        {
            validatingEvidence = false;
            if (!ReferenceEquals(lifetime, evidenceLifetime)) { lifetime.Dispose(); }
        }
    }

    internal async Task ShowAvailableDetailsAsync(SessionsViewModel model, bool acceptOffer = false, bool choose = false)
    {
        if (!ReferenceEquals(model, observedModel) || !model.CanShowDetails) { return; }
        if (!choose && acceptOffer && model.DetailsOfferMessage is { } offered)
        { await model.OpenConversationDetailAsync(offered, assistant: true); return; }
        if (!choose && model.LastDetailMessage is { } previous)
        {
            await model.OpenConversationDetailAsync(previous, model.LastDetailAssistant, model.LastDetailObservation,
            submittedContext: model.LastDetailContext); return;
        }
        if (!choose && model.LastEvidenceDetail is { } evidence)
        { await model.OpenEvidenceDetailsAsync(evidence); return; }
        if (!choose && model.CanRestoreHistoryDetail)
        { await model.OpenHistoryDetailAsync(); return; }
        if (TopLevel.GetTopLevel(this) is not ResponseWindow window || !window.PrepareDetailsLayout()) { return; }
        var choices = new StackPanel { Spacing = 8 };
        foreach (var message in model.ObservedConversationMessages)
        {
            choices.Children.Add(new Button
            {
                Name = message.HasAssistantResponse ? "OpenAssistantConversationDetail" : "OpenConversationDetail",
                DataContext = message,
                Content = $"Message {message.Sequence}: {(message.HasAssistantResponse ? "answer and original message" : "original message")}",
            });
        }
        foreach (var choice in model.ObservationChoices)
        {
            choices.Children.Add(new Button { Name = "OpenObservedResult", DataContext = choice, Content = choice.Label });
        }
        if (model.CanOpenHistoryDetail)
        {
            var history = new Button { Content = "Selected activity details" };
            history.Click += async (_, _) => await Run(current => current.OpenHistoryDetailAsync());
            choices.Children.Add(history);
        }
        if (model.HasEvidenceDetails)
        {
            foreach (var detail in model.EvidenceDetails)
            {
                choices.Children.Add(new Button
                { Name = "OpenSessionEvidence", DataContext = detail, Content = detail.Label });
            }
        }
        HideDetails();
        DetailsContent.Content = choices;
        RevealDetails();
    }

    internal void BindAttachmentCatalogue(Action browseAttachments)
    {
        BrowseAttachments.IsVisible = true;
        NativeSessionGesture.Bind(BrowseAttachments, () => CaptureAttachmentAction(BrowseAttachments, _ =>
        {
            HostRequestRunner.Run(Kora.Core.Hosting.RequestOrigin.LocalUi, browseAttachments);
            return Task.CompletedTask;
        }));

    }

    private void RetireAttachmentMenu()
    {
        attachmentSource = null;
        attachmentRead?.Cancel();
        attachmentRead = null;
        AttachFile.IsVisible = AnswerAttachment.IsVisible = InspectAttachment.IsVisible = false;
        AttachmentSeparator.IsVisible = AttachmentMenuStatus.IsVisible = false;
        AttachmentMenuStatus.Text = null;
    }

    private async Task OpenAttachmentMenuAsync()
    {
        RetireAttachmentMenu();
        auditPresentation?.Refresh();
        var presentation = auditPresentation?.Capture();
        var model = observedModel;
        var selection = model?.CaptureCompactSessionSource();
        var revision = ConversationPresentationRevision;
        bool Current() => ReferenceEquals(model, observedModel) && presentation?.Invoke() == true
            && selection?.Invoke() == true && revision == ConversationPresentationRevision;
        if (model is null || !Current()) { AttachmentMenu.IsOpen = false; return; }
        attachmentSource = Current;
        AttachFile.IsVisible = model.CanAttachFile && model.CanControlSessionRows;
        AttachmentSeparator.IsVisible = AttachFile.IsVisible && BrowseAttachments.IsVisible;
        if (AttachFile.IsVisible && AttachFile.IsEnabled) { AttachFile.Focus(); }
        if (model.CanInspectAttachment)
        {
            using var cancellation = new CancellationTokenSource();
            attachmentRead = cancellation;
            AttachmentMenuStatus.Text = "Checking this conversation for an attachment...";
            AttachmentMenuStatus.IsVisible = true;
            AttachmentCopyStatus? status;
            try { status = await model.ReadAttachmentMenuAsync(Current, cancellation.Token); }
            finally { if (ReferenceEquals(attachmentRead, cancellation)) { attachmentRead = null; } }
            if (cancellation.IsCancellationRequested) { return; }
            if (!Current()) { AttachmentMenu.IsOpen = false; return; }
            AnswerAttachment.IsVisible = status == AttachmentCopyStatus.Confirmed && model.CanCompose;
            InspectAttachment.IsVisible = status is AttachmentCopyStatus.Confirmed or AttachmentCopyStatus.Held;
            AttachmentSeparator.IsVisible = (AttachFile.IsVisible || InspectAttachment.IsVisible) && BrowseAttachments.IsVisible;
            AttachmentMenuStatus.Text = status is null
                ? "Kora couldn't check this conversation for an attachment. Reopen Attachments to check again."
                : !AttachFile.IsVisible && !InspectAttachment.IsVisible && !BrowseAttachments.IsVisible
                    ? "No file is attached to this conversation." : null;
            AttachmentMenuStatus.IsVisible = AttachmentMenuStatus.Text is not null;
        }
        else if (!BrowseAttachments.IsVisible)
        {
            AttachmentMenuStatus.Text = "Select an active conversation in Sessions to attach a file.";
            AttachmentMenuStatus.IsVisible = true;
        }
        if (AttachFile.IsVisible || BrowseAttachments.IsFocused) { return; }
        if (InspectAttachment.IsVisible && InspectAttachment.IsEnabled) { InspectAttachment.Focus(); }
        else if (BrowseAttachments.IsVisible && BrowseAttachments.IsEnabled) { BrowseAttachments.Focus(); }
    }

    private Func<Task> CaptureAttachmentAction(Button button, Func<SessionsViewModel, Task> action)
    {
        var source = attachmentSource;
        return () =>
        {
            if (source is null || source != attachmentSource || !AttachmentMenu.IsOpen || !button.IsVisible || !button.IsEffectivelyEnabled)
            { return Task.CompletedTask; }
            AttachmentMenu.IsOpen = false;
            if (source()) { return Run(action); }
            if (button == BrowseAttachments && observedModel?.CanPresentDetails == false)
            { observedModel.SettingsFeedbackModel?.ReportPrivateWindowUnavailable("Session attachments", true); }
            return Task.CompletedTask;
        };
    }

    private Func<Task> CaptureWorkCheck()
    {
        var model = observedModel;
        var presentation = auditPresentation?.Capture();
        var selection = model?.CaptureNavigationEligibility();
        var revision = ConversationPresentationRevision;
        bool Current() => ReferenceEquals(observedModel, model) && presentation?.Invoke() == true
            && selection?.Invoke() == true && revision == ConversationPresentationRevision;
        return () =>
        {
            if (model is null || !Current()) { return Task.CompletedTask; }
            if (ActivityTab.IsSelected) { ShowRequests(); }
            return Operation = model.CheckConversationWorkAsync(Current);
        };
    }

    private Task Run(Func<SessionsViewModel, Task> operation) =>
        Operation = DataContext is SessionsViewModel model ? operation(model) : Task.CompletedTask;

    // Keyboard users stay on Next page while more pages remain; on the last page they move to the new rows.
    // Focus the user moved elsewhere while the page was read stays where they put it.
    private async Task NextSessionsPageAsync()
    {
        var model = observedModel;
        var keyboard = NextSessions.IsKeyboardFocusWithin;
        await Run(current => current.NextAsync());
        if (!keyboard || !ReferenceEquals(observedModel, model) || !IsEffectivelyVisible || !PagerKeepsFocus()) { return; }
        UpdateLayout();
        if (NextSessions.IsEffectivelyVisible && NextSessions.IsEffectivelyEnabled)
        {
            NextSessions.Focus(NavigationMethod.Tab);
            return;
        }
        var list = SessionLists.FirstOrDefault(rows => rows.IsEffectivelyVisible && rows.ItemCount != 0);
        list?.ContainerFromIndex(Math.Max(list.SelectedIndex, 0))?.Focus(NavigationMethod.Tab);
    }

    // Focus still on Next page, or lost when it hid or was disabled, belongs to the pager; anything else was a deliberate move.
    private bool PagerKeepsFocus() => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() switch
    {
        null or TopLevel => true,
        InputElement { IsEffectivelyVisible: false } or InputElement { IsEffectivelyEnabled: false } => true,
        Avalonia.Visual focused => ReferenceEquals(focused, NextSessions) || focused.IsVisualAncestorOf(NextSessions),
        _ => false,
    };

    // The chat always shows a session when the presented list has one: the most recently active chat.
    // Compact keeps the Active-only current chat; expanded falls back to the most recent presented row.
    internal Task AutomaticSelection { get; private set; } = Task.CompletedTask;
    private bool selectingAutomaticChat;

    internal Task OpenMostRecentChat() => OpenMostRecentChat(SessionsViewModel.ListReloadTrigger.Native);

    private Task OpenMostRecentChat(SessionsViewModel.ListReloadTrigger trigger)
    {
        if (selectingAutomaticChat) { return AutomaticSelection; }
        if (DataContext is not SessionsViewModel { SelectedSessionRecord: null } model) { return Task.CompletedTask; }
        automaticSelectionSource = model.AutomaticSelectionSource;
        var anyLifecycle = !compactPresentation;
        selectingAutomaticChat = true;
        return AutomaticSelection = SelectAsync();

        async Task SelectAsync()
        {
            try { await Run(current => current.OpenMostRecentChatAsync(trigger, anyLifecycle)); }
            finally { selectingAutomaticChat = false; }
        }
    }

    private Task ReselectWhenClearedAsync(SessionsViewModel.ListReloadTrigger trigger)
    {
        // Once per presented list: a refused or empty attempt is not retried until the list itself changes.
        if (selectingAutomaticChat || !IsEffectivelyVisible
            || observedModel is not { SelectedSessionRecord: null, CanRead: true } model
            || model.AutomaticSelectionSource is not { } source
            || Equals(source, automaticSelectionSource)) { return Task.CompletedTask; }
        return OpenMostRecentChat(trigger);
    }

    private void OnComposerCommandClicked(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button { Tag: Kora.Application.ViewModels.ArtifactCommandOption option }
            || DataContext is not SessionsViewModel model) { return; }
        model.ApplyComposerCommandOption(option);
        SessionComposer.Focus();
        SessionComposer.CaretIndex = SessionComposer.Text?.Length ?? 0;
    }

    // Selecting a session in the chat list opens it.
    private static Task SelectAndLoadAsync(SessionsViewModel model, SessionWorkspaceEntry entry) => model.OpenAsync(entry);

    internal Task StartNewChatAsync(bool fromSidebar = false)
    {
        if (newChatInput is { } input) { input.Focus(); return Task.CompletedTask; }
        if (observedModel is not { CanControlSessionRows: true } model || !IsEffectivelyVisible) { return Task.CompletedTask; }
        return Operation = OpenNewChatAsync(model, fromSidebar);
    }

    private async Task OpenNewChatAsync(SessionsViewModel model, bool fromSidebar)
    {
        auditPresentation?.Refresh();
        var presentation = auditPresentation?.Capture();
        if (presentation?.Invoke() != true) { return; }
        var input = fromSidebar ? BeginNewChatInput(model) : null;
        var originalTab = ConversationTabs.SelectedItem;
        bool Presented() => ReferenceEquals(observedModel, model) && IsEffectivelyVisible && presentation?.Invoke() == true
            && ReferenceEquals(ConversationTabs.SelectedItem, originalTab) && ReferenceEquals(newChatInput, input);
        var created = await model.NewChatAsync(Presented);
        if (input is not null && !ReferenceEquals(newChatInput, input)) { return; }
        if (created is not null && Presented() && model.SelectedSessionRecord == created && model.CanCompose)
        {
            if (input is not null && !CompleteNewChatInput(model, input)) { return; }
            if (IsNarrow && narrowSidebarRequested) { OnToggleSessionSidebar(this, new RoutedEventArgs()); }
            ConversationTabs.SelectedItem = ConversationTab;
            if (ActiveSessionList.IsEffectivelyVisible) { SessionGroupViewport.ScrollToHome(); }
            if (input is null) { SessionComposer.Focus(); }
        }
        else if (input is not null) { RecoverNewChatInput(input); }
    }

    private void RetireSessionSwitcher()
    {
        switcherRead?.Cancel();
        switcherRead = null;
        switcherSource = null;
        SessionSwitcherChoices.ItemsSource = null;
        SessionSwitcherSeparator.IsVisible = false;
        SessionSwitcherStatus.IsVisible = false;
        SessionSwitcherStatus.Text = null;
    }

    private async Task ReadSessionSwitcherAsync()
    {
        RetireSessionSwitcher();
        if (!compactPresentation || observedModel is not { CanRead: true } model) { return; }
        auditPresentation?.Refresh();
        var native = auditPresentation?.Capture();
        var source = model.CaptureCompactSessionSource();
        using var cancellation = new CancellationTokenSource();
        switcherRead = cancellation;
        bool Current() => !cancellation.IsCancellationRequested && ReferenceEquals(observedModel, model)
            && native?.Invoke() == true && source();
        switcherSource = Current;
        SessionSwitcherStatus.Text = "Loading active sessions…";
        SessionSwitcherStatus.IsVisible = true;
        try
        {
            var (rows, more) = await model.ReadCompactSessionsAsync(Current, cancellation.Token);
            if (!Current()) { return; }
            SessionSwitcherChoices.ItemsSource = rows;
            SessionSwitcherSeparator.IsVisible = rows.Count != 0;
            SessionSwitcherStatus.Text = more
                ? "More sessions may be available. Expand the window to browse them."
                : rows.Count == 0 ? "No active sessions. Choose New session to start one." : null;
            SessionSwitcherStatus.IsVisible = SessionSwitcherStatus.Text is not null;
        }
        catch (OperationCanceledException) when (!Current()) { }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            model.ReportCompactSessionFailure(exception);
            if (!Current()) { return; }
            SessionSwitcherStatus.Text = "Active sessions couldn't be read. Close this menu and open it again.";
            SessionSwitcherStatus.IsVisible = true;
        }
        finally
        {
            if (ReferenceEquals(switcherRead, cancellation)) { switcherRead = null; }
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnSwitchSession(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button { Tag: SessionWorkspaceEntry entry }
            || DataContext is not SessionsViewModel model) { return; }
        if (switcherSource?.Invoke() != true || !SessionSwitcherChoices.Items.Contains(entry))
        { model.ReportCompactSessionUnavailable(); return; }
        auditPresentation?.Refresh();
        var native = auditPresentation?.Capture();
        var source = model.CaptureCompactSessionSource();
        // Closing the popup is intentional navigation; the captured owner/source fence remains authoritative.
        bool Current() => ReferenceEquals(observedModel, model) && native?.Invoke() == true && source();
        await Run(current => current.OpenCompactSessionAsync(entry, Current));
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnOpenAttention(object? sender, RoutedEventArgs args) =>
        await Run(model => model.OpenNextAttentionAsync());

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnPermissionLevel(object? sender, RoutedEventArgs args)
    {
        PermissionChip.IsChecked = false;
        if (sender is Button { Tag: string tag } && int.TryParse(tag, System.Globalization.CultureInfo.InvariantCulture, out var level))
        { await Run(model => model.ApplyPermissionAsync((Kora.Core.Authorization.SessionPermission.SessionPermissionLevel)level)); }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia event requires void; the model operation reports its own failures.")]
    private async void OnModelMenuOpened(object? sender, EventArgs args)
    {
        ChatModelSearchBox.Focus();
        await Run(model => model.OpenChatModelsAsync());
    }

    private void OnModelMenuClosed(object? sender, EventArgs args)
    {
        (DataContext as SessionsViewModel)?.CloseChatModels();
        ChatModelScroll.ClearValue(MinHeightProperty);
    }

    // The popup grows upward from the chip; keeping the list's height while filtering keeps the search box under the caret.
    private void OnChatModelSearchChanged(object? sender, TextChangedEventArgs args)
    {
        if (ModelChip.IsChecked == true && !ChatModelScroll.IsSet(MinHeightProperty) && ChatModelScroll.Bounds.Height > 0)
        { ChatModelScroll.MinHeight = ChatModelScroll.Bounds.Height; }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed event requires void; the model operation reports its own failures.")]
    private async void OnChatModelRow(object? sender, Kora.Controls.ModelPickerRowEventArgs args)
    {
        await Run(model => model.ApplyChatModelAsync(args.Row));
        CloseModelMenuAfterApply();
    }

    private void OnChatModelDetails(object? sender, Kora.Controls.ModelPickerRowEventArgs args) =>
        (DataContext as SessionsViewModel)?.OpenChatModelDetail(args.Row);

    private void OnChatModelPin(object? sender, Kora.Controls.ModelPickerRowEventArgs args) =>
        (DataContext as SessionsViewModel)?.ToggleChatModelPin(args.Row);

    private void OnChatModelRecovery(object? sender, Kora.Application.Presentation.ChatModelGroup group)
    {
        if (!ModelMenu.IsOpen || !IsConversationPresented || DataContext is not SessionsViewModel model) { return; }
        Operation = RecoverAsync();

        async Task RecoverAsync()
        {
            try
            {
                if (await model.RecoverChatModelsAsync(group) && ReferenceEquals(model, DataContext))
                { ModelMenu.IsOpen = false; }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                model.SettingsFeedbackModel?.ReportHostInteractionFailure(exception, "The account action couldn't finish.",
                    $"Check the account in Settings > Models > {Kora.Application.Presentation.SettingsText.Service(group.Service)}.");
            }
        }
    }

    private void OnChatModelResetPins(object? sender, RoutedEventArgs args) => (DataContext as SessionsViewModel)?.ResetChatPins();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnChatDetailApply(object? sender, RoutedEventArgs args)
    {
        await Run(model => model.ApplyChatDetailAsync());
        CloseModelMenuAfterApply();
    }

    private void OnChatDetailBack(object? sender, RoutedEventArgs args) => (DataContext as SessionsViewModel)?.CloseChatModelDetail();

    // A refused or incomplete pick keeps the popup open with its reason or detail view.
    private void CloseModelMenuAfterApply()
    {
        if (DataContext is SessionsViewModel { ChatModelStatus: null, IsChatModelDetailOpen: false })
        { ModelChip.IsChecked = false; }
    }

    // The group's toggle is the focusable control, so it carries the group's spoken name.
    private static void NameMenuGroupHeader(Expander group) =>
        group.TemplateApplied += (_, args) =>
        {
            if (args.NameScope.Find<ToggleButton>("ExpanderHeader") is { } header)
            { AutomationProperties.SetName(header, AutomationProperties.GetName(group)); }
        };

    // Expanding or collapsing a group inside a menu keeps the menu open; choosing an action closes it.
    private static void CloseMenuOnSelection(Popup menu) =>
        menu.Child?.AddHandler(Button.ClickEvent, (_, args) =>
        {
            if (args.Source is ToggleButton { TemplatedParent: Expander }) { return; }
            menu.IsOpen = false;
        }, RoutingStrategies.Bubble, handledEventsToo: true);

    // A Popup doesn't close on Escape by itself; close it and return keyboard focus to the control that opened it.
    private static void CloseMenuOnEscape(Popup menu, ToggleButton owner) =>
        menu.Child?.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Handled || args.Key != Key.Escape || args.KeyModifiers != KeyModifiers.None || !menu.IsOpen) { return; }
            args.Handled = true;
            menu.IsOpen = false;
            owner.Focus();
        }, RoutingStrategies.Bubble);

    private void OnShowActivity(object? sender, RoutedEventArgs args) => ConversationTabs.SelectedItem = ActivityTab;

    private void OnBackToChat(object? sender, RoutedEventArgs args) => ConversationTabs.SelectedItem = ConversationTab;

    private void OnFollowingChanged(object? sender, EventArgs args) => UpdateNewMessagesLink();

    /// <summary>
    /// Completed turns are shown as they arrive; a reader at an earlier position gets a link to the latest page.
    /// </summary>
    private void UpdateNewMessagesLink()
    {
        var visible = observedModel?.HasConversationUpdates == true && !conversationReader.IsFollowing;
        if (visible == NewConversationUpdates.IsVisible) { return; }
        var focused = NewConversationUpdates.IsKeyboardFocusWithin;
        NewConversationUpdates.IsVisible = visible;
        // Reading the latest page hides the link; keep keyboard focus in the conversation it revealed.
        if (focused && !visible) { ConversationScroll.Focus(); }
    }
}