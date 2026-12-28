using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.LogicalTree;

using Kora.Application.ViewModels;
using Kora.Core.Conversation;

namespace Kora;

// Owns the native selected-session presentation, not session/work authority.
internal sealed partial class SessionsPresentationOwner
{
    // Below the 100-second command-line exit wait, so a stuck step still reports a refusal instead of a timeout.
    private static readonly TimeSpan ForegroundShutdownJoinLimit = TimeSpan.FromSeconds(30);
    private readonly SessionsViewModel model;
    private readonly EventHandler<RoutedEventArgs> conversationDetailClick;
    private readonly List<Window> surfaces = [];
    private readonly Dictionary<Window, ReplyPresentationFence> replyPresenters = [];
    private readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromSeconds(5) };
    private Window? active;
    private Window? draftDialog;
    private bool closing;
    private bool revoked;
    internal Task CloseOperation { get; private set; } = Task.CompletedTask;
    internal Task DetailOperation { get; private set; } = Task.CompletedTask;
    internal Task ReplyOperation { get; private set; } = Task.CompletedTask;
    internal async Task<bool> PrepareShutdown()
    {
        try
        {
            if (requestCommands is not null)
            {
                requestCommands.RetireDetailsOffer();
#pragma warning disable VSTHRD003 // Joins only the exact presentation operation owned by this native surface.
                await requestCommands.DetailsOfferOperation;
#pragma warning restore VSTHRD003
            }
            foreach (var panel in surfaces.Select(RequestPanel).OfType<SessionRequestReviewPanel>().ToArray())
            {
#pragma warning disable VSTHRD003 // Join this owner's exact native request operation before voluntary shutdown.
                await panel.Operation;
#pragma warning restore VSTHRD003
            }
            foreach (var panel in surfaces.SelectMany(surface => surface.GetLogicalDescendants()).OfType<TaskResponseOutputPanel>().ToArray())
            {
#pragma warning disable VSTHRD003 // Join the exact one-task native operation before voluntary shutdown.
                await panel.Operation;
#pragma warning restore VSTHRD003
            }
            foreach (var panel in surfaces.SelectMany(surface => surface.GetLogicalDescendants()).OfType<ComposerRequestReviewPanel>().ToArray())
            {
#pragma warning disable VSTHRD003 // Join this owner's exact reviewed composer operation before voluntary shutdown.
                await panel.Operation;
#pragma warning restore VSTHRD003
            }
            await model.JoinForegroundOperationAsync(ForegroundShutdownJoinLimit);
            if (!model.CanRead) { throw new InvalidOperationException("Finish the current native operation before voluntary shutdown."); }
            return await model.SaveUnsentForCloseAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            model.ReportComposerCloseFailure(exception);
            return false;
        }
    }

    internal SessionsPresentationOwner(SessionsViewModel model, MainViewModel? requestCommands = null)
    {
        this.model = model;
        model.CaptureQuietHoursNativeLifetime = CaptureForegroundSourceEligibility;
        model.CaptureOrdinaryDeadlineNativeLifetime = CaptureForegroundSourceEligibility;
        model.CaptureDetailPresentationNativeLifetime = CaptureForegroundSourceEligibility;
        this.requestCommands = requestCommands;
        requestCommands?.BindRequestOnlyModelCommands(ExecuteRequestOnlyModelAsync);
        if (requestCommands is not null) { requestCommands.ModelMemoryProposalVoiceRequested += OnModelMemoryProposalVoiceAsync; }
        if (requestCommands is not null)
        {
            model.CaptureFreshOrdinaryInput = () =>
            {
                var input = requestCommands.CaptureFreshOrdinaryRequestEligibility();
                var native = CaptureForegroundSourceEligibility();
                return () => input() && native();
            };
        }
        model.PropertyChanged += OnForegroundModelChanged;
        if (requestCommands is not null) { requestCommands.ForegroundRequestSubmitted += OnForegroundRequestSubmitted; }
#pragma warning disable MA0147 // Avalonia routed-event boundary; the model operation handles and reports failures.
        conversationDetailClick = OpenConversationDetail;
#pragma warning restore MA0147
        model.DecideComposerDraft = ChooseDraft;
        model.SetProviderSurfaceOpen(false);
        refresh.Tick += Refresh;
    }

    internal void Attach(Window surface)
    {
        if (revoked) { throw new InvalidOperationException("The selected-session presentation was closed."); }
        surfaces.Add(surface);
        ObserveForegroundSurface(surface);
        replyPresenters.Add(surface, new(surface));
        surface.Activated += Activated;
        surface.Closing += Closing;
        surface.Closed += Closed;
        surface.AddHandler(Button.ClickEvent, conversationDetailClick);
        surface.AddHandler(Button.ClickEvent, OnAppearanceSuggestion);
        surface.AddHandler(Button.ClickEvent, OnSpeechSummarySuggestion);
        surface.AddHandler(Button.ClickEvent, OnPlaybackVolumeSuggestion);
        surface.AddHandler(Button.ClickEvent, OnRegisteredSettingSuggestion);
        surface.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, OnRegisteredSettingReviewKeyDown,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        surface.AddHandler(Button.ClickEvent, OnModelMemoryProposal);
        surface.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, OnDeliberateReturn, RoutingStrategies.Tunnel);
        surface.AddHandler(Avalonia.Input.InputElement.KeyDownEvent, OnDeliberateReturn, RoutingStrategies.Tunnel);
        refresh.Start();
    }

    internal void Revoke()
    {
        if (revoked) { return; }
        revoked = true;
        UpdateLastSelectedTarget();
        requestCommands?.RetireDetailsOffer();
        Volatile.Write(ref uniqueForegroundWindow, 0);
        draftDialog?.Close();
        model.Close();
        foreach (var surface in surfaces.ToArray()) { surface.Close(); }
        Release();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "DispatcherTimer.Tick requires void; failures route to the session model's logged recovery status.")]
    private async void Refresh(object? sender, EventArgs args)
    {
        try { if (model.CanRefreshWork) { await model.RefreshWorkAsync(); } }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { model.ReportComposerCloseFailure(exception); }
    }

    private void Activated(object? sender, EventArgs args) => active = sender as Window;

    private void OnDeliberateReturn(object? sender, RoutedEventArgs args)
    {
        if (revoked || closing || !ReferenceEquals(sender, active)) { return; }
        _ = ObserveDeliberateReturnAsync();
    }

    private async Task ObserveDeliberateReturnAsync()
    {
        try
        {
            var current = CaptureForegroundSourceEligibility();
            if (!current()) { return; }
            requestCommands?.ObservePrivateSessionInput(current);
            if (!model.HasNewAttention) { return; }
            // Let the input that revealed the conversation reach its own action before starting an attention refresh.
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (current() && model.CanRead && model.HasNewAttention) { await model.HighlightAttentionAsync(current); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { model.ReportDetailPresentationFailure(exception); }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; failures route to the session model's logged recovery status.")]
    private async void OpenConversationDetail(object? sender, RoutedEventArgs args)
    {
        if (!revoked && !args.Handled && sender is Window auditPresenter
            && args.Source is Button { Name: "ReadRequestAudit", DataContext: ConversationMessage auditMessage })
        {
            args.Handled = true;
            try { await (DetailOperation = model.ReadRequestEvidenceAsync(auditMessage, replyPresenters[auditPresenter].Capture())); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { model.ReportDetailPresentationFailure(exception); }
            return;
        }
        if (!revoked && !args.Handled && sender is Window exportPresenter
            && args.Source is Button { Name: "ExportExactAssistantAnswer", DataContext: ConversationMessage exportSource })
        {
            args.Handled = true;
            try { await (DetailOperation = model.ExportExactAnswerAsync(exportSource, replyPresenters[exportPresenter].Capture())); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { model.ReportDetailPresentationFailure(exception); }
            return;
        }
        if (!revoked && !args.Handled
            && args.Source is Button { Name: "OpenSubmittedAnswerContext", DataContext: ConversationMessage answer }
            && model.CanOpenConversationDetails)
        {
            args.Handled = true;
            try { await (DetailOperation = model.OpenConversationDetailAsync(answer, submittedContext: true)); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { model.ReportDetailPresentationFailure(exception); }
            return;
        }
        if (!revoked && !args.Handled
            && args.Source is Button { Name: "OpenObservedResult", DataContext: ObservationDetailChoice choice }
            && model.CanOpenConversationDetails)
        {
            args.Handled = true;
            try { await (DetailOperation = model.OpenObservationAsync(choice)); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { model.ReportDetailPresentationFailure(exception); }
            return;
        }
        if (!revoked && sender is Window replyPresenter
            && args.Source is Button { Name: "ReplyToAssistantAnswer", DataContext: ConversationMessage source })
        {
            args.Handled = true;
            try { await (ReplyOperation = model.ReplyToAnswerAsync(source, replyPresenters[replyPresenter].Capture())); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            { model.ReportComposerCloseFailure(exception); }
            return;
        }
        if (revoked || args.Source is not Button { Name: "OpenConversationDetail" or "OpenAssistantConversationDetail", DataContext: ConversationMessage message } button
            || !model.CanOpenConversationDetails) { return; }
        args.Handled = true;
        try
        {
            await (DetailOperation = model.OpenConversationDetailAsync(message,
            assistant: string.Equals(button.Name, "OpenAssistantConversationDetail", StringComparison.Ordinal)));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { model.ReportComposerCloseFailure(exception); }
    }

    private void Closing(object? sender, WindowClosingEventArgs args)
    {
        if (NativeShutdownPolicy.RequiresImmediateRetirement(args.CloseReason))
        {
            revoked = true;
            model.Close();
            draftDialog?.Close();
            Release();
            return;
        }
        if (args.Cancel) { return; }
        if (revoked) { return; }
        if (draftDialog is not null || closing) { args.Cancel = true; return; }
        if (surfaces.Count > 1 || !model.NeedsUnsentSave) { return; }
        args.Cancel = true;
        if (!model.CanRead || sender is not Window surface) { return; }
        active = surface;
        CloseOperation = ProtectLastClose(surface);
    }

    private async Task ProtectLastClose(Window surface)
    {
        closing = true;
        var protectedDraft = false;
        try { protectedDraft = await model.SaveUnsentForCloseAsync(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { model.ReportComposerCloseFailure(exception); }
        finally { closing = false; }
        if (!revoked && protectedDraft && surfaces.Contains(surface)) { surface.Close(); }
    }

    private void Closed(object? sender, EventArgs args)
    {
        if (sender is not Window surface) { return; }
        surface.Activated -= Activated;
        surface.Closing -= Closing;
        surface.Closed -= Closed;
        surface.RemoveHandler(Button.ClickEvent, conversationDetailClick);
        surface.RemoveHandler(Button.ClickEvent, OnAppearanceSuggestion);
        surface.RemoveHandler(Button.ClickEvent, OnSpeechSummarySuggestion);
        surface.RemoveHandler(Button.ClickEvent, OnPlaybackVolumeSuggestion);
        surface.RemoveHandler(Button.ClickEvent, OnRegisteredSettingSuggestion);
        surface.RemoveHandler(Avalonia.Input.InputElement.KeyDownEvent, OnRegisteredSettingReviewKeyDown);
        surface.RemoveHandler(Button.ClickEvent, OnModelMemoryProposal);
        surface.RemoveHandler(Avalonia.Input.InputElement.PointerPressedEvent, OnDeliberateReturn);
        surface.RemoveHandler(Avalonia.Input.InputElement.KeyDownEvent, OnDeliberateReturn);
        ForgetForegroundSurface(surface);
        surfaces.Remove(surface);
        if (replyPresenters.Remove(surface, out var replyPresentation)) { replyPresentation.Dispose(); }
        if (ReferenceEquals(active, surface)) { active = null; }
        if (surfaces.Count != 0) { return; }
        revoked = true;
        model.Close();
        Release();
    }

    private void Release()
    {
        registeredSettingReviewSource = null;
        refresh.Stop();
        refresh.Tick -= Refresh;
        model.DecideComposerDraft = null;
        requestCommands?.BindRequestOnlyModelCommands(null);
        model.PropertyChanged -= OnForegroundModelChanged;
        if (requestCommands is not null) { requestCommands.ForegroundRequestSubmitted -= OnForegroundRequestSubmitted; }
        if (requestCommands is not null) { requestCommands.ModelMemoryProposalVoiceRequested -= OnModelMemoryProposalVoiceAsync; }
        RetireForegroundTarget();
        active = null;
    }

    private async Task<ComposerDraftDecision> ChooseDraft()
    {
        var owner = active is { IsVisible: true } ? active : surfaces.FirstOrDefault(surface => surface.IsVisible);
        if (revoked || owner is null || draftDialog is not null) { return ComposerDraftDecision.Cancel; }
        var dialog = new Window { Title = "Discard unsent message?", Width = 680, Height = 230 };
        var content = new StackPanel { Margin = new(18), Spacing = 14 };
        content.Children.Add(new TextBlock
        {
            Text = model.DiscardPrompt,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        var buttons = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12 };
        foreach (var decision in Enum.GetValues<ComposerDraftDecision>())
        {
            var button = new Button { Content = decision.ToString(), Name = "Draft" + decision };
            button.Click += (_, _) => dialog.Close(decision);
            buttons.Children.Add(button);
        }
        content.Children.Add(buttons);
        dialog.Content = content;
        draftDialog = dialog;
        try { return await dialog.ShowDialog<ComposerDraftDecision?>(owner) ?? ComposerDraftDecision.Cancel; }
        finally
        {
            content.Children.Clear();
            if (ReferenceEquals(draftDialog, dialog)) { draftDialog = null; }
        }
    }
}