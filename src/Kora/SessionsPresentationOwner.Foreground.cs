using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Conversation;

namespace Kora;

internal sealed partial class SessionsPresentationOwner
{
    private readonly MainViewModel? requestCommands;
    private ForegroundConversationTarget? foregroundTarget;
    private Window? foregroundSurface;
    private long foregroundSourceRevision;
    private long conversationPresentationRevision;
    private int uniqueForegroundWindow;
    private SessionRoutingPresentationLease? routingPresentation;

    internal SessionRoutingPresentationLease? RetainRoutingPresentation()
    {
        if (routingPresentation is not null) { throw new InvalidOperationException("The original routing presentation is already retained."); }
        if (foregroundTarget is not { IsCurrent: true } target || foregroundSurface is not { } surface
            || !ReferenceEquals(UniqueForegroundSurface(conversationRequired: true), surface)) { return null; }
        return routingPresentation = new(surface, target, UpdateForegroundTarget, () =>
        {
            routingPresentation = null;
            UpdateForegroundTarget();
        });
    }

    internal bool HasUniqueForegroundWindow => Volatile.Read(ref uniqueForegroundWindow) != 0;
    internal Func<bool> CaptureForegroundSourceEligibility()
    {
        var source = UniqueForegroundSurface(conversationRequired: true);
        var revision = Interlocked.Read(ref foregroundSourceRevision);
        // Deferred source validation reads event-observed currency, never Avalonia properties off-dispatcher.
        return () => source is not null && !revoked && revision == Interlocked.Read(ref foregroundSourceRevision);
    }

    private Window? UniqueForegroundSurface(bool conversationRequired)
    {
        if (revoked) { return null; }
        var candidates = surfaces.Where(surface => surface.IsVisible && surface.IsActive && surface.WindowState != WindowState.Minimized
            && (!conversationRequired || surface is not ResponseWindow response
                || response.IsSessionWorkspacePresented && response.SessionView.IsConversationPresented
                || response.IsManagementConversationPresented))
            .Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    internal ForegroundConversationTarget? CaptureForegroundConversationTarget() => Volatile.Read(ref foregroundTarget);

    private void ObserveForegroundSurface(Window surface)
    {
        surface.PropertyChanged += OnForegroundSurfaceChanged;
        surface.AddHandler(InputElement.PointerPressedEvent, OnDetailsSourceInteraction, RoutingStrategies.Tunnel, handledEventsToo: true);
        surface.AddHandler(InputElement.KeyDownEvent, OnDetailsSourceInteraction, RoutingStrategies.Tunnel, handledEventsToo: true);
        surface.AddHandler(InputElement.PointerWheelChangedEvent, OnDetailsSourceInteraction, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (surface is ResponseWindow response)
        {
            response.SessionView.PropertyChanged += OnForegroundSurfaceChanged;
            response.SessionView.PresentationChanged += OnSessionContentPresentationChanged;
        }
        RequestPanel(surface)?.Bind(requestCommands);
        UpdateForegroundTarget();
    }

    private void ForgetForegroundSurface(Window surface)
    {
        Volatile.Write(ref uniqueForegroundWindow, 0);
        Interlocked.Increment(ref foregroundSourceRevision);
        Interlocked.Increment(ref conversationPresentationRevision);
        surface.PropertyChanged -= OnForegroundSurfaceChanged;
        surface.RemoveHandler(InputElement.PointerPressedEvent, OnDetailsSourceInteraction);
        surface.RemoveHandler(InputElement.KeyDownEvent, OnDetailsSourceInteraction);
        surface.RemoveHandler(InputElement.PointerWheelChangedEvent, OnDetailsSourceInteraction);
        if (surface is ResponseWindow response)
        {
            response.SessionView.PropertyChanged -= OnForegroundSurfaceChanged;
            response.SessionView.PresentationChanged -= OnSessionContentPresentationChanged;
        }
        RequestPanel(surface)?.Bind(null);
        RetireForegroundTarget();
    }

    private static SessionRequestReviewPanel? RequestPanel(Window surface) => surface is ResponseWindow response
        ? response.IsManagementConversationPresented
            ? response.SessionManagement?.FindControl<SessionRequestReviewPanel>("OriginalRequestReview")
            : response.SessionView.FindControl<SessionRequestReviewPanel>("OriginalRequestReview")
        : surface is SessionsWindow management ? management.FindControl<SessionRequestReviewPanel>("OriginalRequestReview")
            : surface.FindNameScope()?.Find<SessionRequestReviewPanel>("OriginalRequestReview");

    private void OnForegroundSurfaceChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == Window.IsActiveProperty || args.Property == Visual.IsVisibleProperty
            || args.Property == Window.WindowStateProperty)
        {
            Interlocked.Increment(ref foregroundSourceRevision);
            if (args.Property != Window.IsActiveProperty)
            { Interlocked.Increment(ref conversationPresentationRevision); }
            UpdateForegroundTarget();
            requestCommands?.RevalidateDetailsOffer();
        }
    }

    private void OnForegroundModelChanged(object? sender, PropertyChangedEventArgs args)
    { UpdateForegroundTarget(); requestCommands?.RevalidateDetailsOffer(); }

    private void OnSessionContentPresentationChanged(object? sender, EventArgs args)
    {
        foreach (var surface in surfaces) { RequestPanel(surface)?.Bind(requestCommands); }
        if (surfaces.OfType<ResponseWindow>().Any(surface => !surface.IsSessionWorkspacePresented
            || !surface.SessionView.IsConversationPresented))
        { Interlocked.Increment(ref conversationPresentationRevision); }
        Interlocked.Increment(ref foregroundSourceRevision);
        UpdateForegroundTarget();
        requestCommands?.RevalidateDetailsOffer();
    }

    private void RetireForegroundTarget()
    {
        Interlocked.Exchange(ref foregroundTarget, null)?.ReleaseForeground();
        foregroundSurface = null;
        requestCommands?.PublishForegroundConversationTarget(null);
    }

    private void UpdateForegroundTarget()
    {
        UpdateLastSelectedTarget();
        Volatile.Write(ref uniqueForegroundWindow, UniqueForegroundSurface(conversationRequired: false) is not null ? 1 : 0);
        var surface = UniqueForegroundSurface(conversationRequired: true);
        if (surface is null || !model.CanCompose || model.SelectedSessionRecord is not { } entry)
        {
            if (model.CanCompose && routingPresentation?.Retains(foregroundTarget, surface) == true) { return; }
            RetireForegroundTarget();
            return;
        }
        if (ReferenceEquals(surface, foregroundSurface) && foregroundTarget is { IsCurrent: true }) { return; }
        RetireForegroundTarget();
        var source = model.CaptureDraftPresentationEligibility();
        var presentationRevision = Interlocked.Read(ref conversationPresentationRevision);
        var target = new ForegroundConversationTarget(entry, () => !revoked && source() && model.CanCompose
            && presentationRevision == Interlocked.Read(ref conversationPresentationRevision));
        foregroundSurface = surface;
        Volatile.Write(ref foregroundTarget, target);
        requestCommands?.PublishForegroundConversationTarget(target);
    }

    private void OnForegroundRequestSubmitted(ConversationSubmissionReceipt receipt) =>
        model.PresentOriginalRequestSubmission(receipt);

    private Task ExecuteRequestOnlyModelAsync(Kora.Application.Configuration.ModelChangeCommand command,
        Kora.Core.Hosting.RequestOrigin origin, Func<bool> admitted,
        Func<string, Func<bool>, CancellationToken, Task>? readback, CancellationToken token)
    {
        var foreground = CaptureForegroundSourceEligibility();
        return model.ExecuteRequestOnlyModelAsync(command, origin, () => admitted() && foreground(), readback, token);
    }
}