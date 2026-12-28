using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora;

internal sealed class ConversationViewport
{
    private const double TailThreshold = 24;
    private readonly SessionInteractionView view;
    private readonly ScrollViewer scroll;
    private readonly ItemsControl messages;
    private readonly ItemsControl updates;
    private readonly TextBlock status;
    private readonly Dictionary<HostId<SessionIdentity>, ReadingPosition> positions = [];
    private SessionsViewModel? model;
    private TopLevel? host;
    private HostId<SessionIdentity>? session;
    private MessageAnchor[] source = [];
    private long tailRevision;
    private long presentation;
    private long controlRevision;
    private bool pending;
    private bool applying;
    private bool anchorUnavailable;
    private Vector? restoredOffset;
    private bool reportedFollowing = true;
    private Control? contentAnchor;
    private Func<Rect?>? contentRectangle;
    private Func<bool>? contentAnchorCurrent;
    private long visibleEpoch;
    private bool visibilityPosted;
    private HostId<RequestIdentity>? visibleRequest;

    internal void RevealContentMatch(Control text, Func<Rect?> rectangle, Func<bool> current)
    {
        contentAnchor = text;
        contentRectangle = rectangle;
        contentAnchorCurrent = current;
        pending = true;
        Restore();
    }

    internal event EventHandler? FollowingChanged;

    /// <summary>Whether the reader is at the end of the selected conversation rather than an earlier position.</summary>
    internal bool IsFollowing => session is not { } id || !positions.TryGetValue(id, out var position) || position.Following;

    private sealed record MessageAnchor(HostRequest Request, HostRevision Generation, long Sequence, long Revision)
    {
        internal static MessageAnchor From(ConversationMessage message) =>
            new(message.Request, message.Generation, message.Sequence, message.Revision);
    }

    private sealed record ReadingPosition(MessageAnchor? Anchor, double Offset, bool Following);

    internal ConversationViewport(SessionInteractionView view, ScrollViewer scroll, ItemsControl messages,
        ItemsControl updates, TextBlock status)
    {
        this.view = view;
        this.scroll = scroll;
        this.messages = messages;
        this.updates = updates;
        this.status = status;
        scroll.ScrollChanged += (_, args) =>
        {
            InvalidateVisibility();
            Refresh();
            if (applying || !view.IsConversationPresented) { return; }
            if (args.ExtentDelta != default || args.ViewportDelta != default) { pending = true; return; }
            if (restoredOffset == scroll.Offset) { return; }
            restoredOffset = null;
            if (!pending) { anchorUnavailable = false; Capture(); }
        };
        scroll.LayoutUpdated += (_, _) =>
        {
            Restore();
            ScheduleVisibility();
        };
        view.AttachedToVisualTree += (_, _) =>
        {
            host = TopLevel.GetTopLevel(view);
            if (host is not null) { host.PropertyChanged += HostChanged; }
            Suspend();
        };
        view.DetachedFromVisualTree += (_, _) =>
        {
            Suspend();
            if (host is not null) { host.PropertyChanged -= HostChanged; }
            host = null;
        };
    }

    internal void Bind(SessionsViewModel? value)
    {
        if (ReferenceEquals(model, value)) { return; }
        positions.Clear();
        contentAnchor = null;
        contentRectangle = null;
        contentAnchorCurrent = null;
        session = null;
        source = [];
        model = value;
        Suspend();
        Refresh();
    }

    internal void Suspend()
    {
        InvalidateVisibility();
        presentation++;
        pending = true;
    }

    internal Func<bool> CaptureAdmission()
    {
        var epoch = presentation;
        var original = model;
        var target = original?.SelectedSessionRecord;
        var revision = view.ConversationPresentationRevision;
        return () => view.IsConversationPresented && epoch == presentation && revision == view.ConversationPresentationRevision
            && ReferenceEquals(model, original) && original?.CanPresentDetails == true
            && target is not null && original.SelectedSessionRecord == target;
    }

    internal void Refresh()
    {
        ScheduleVisibility();
        if (model is not null && controlRevision != model.ConversationReaderControl)
        {
            positions.Clear();
            session = null;
            source = [];
            controlRevision = model.ConversationReaderControl;
            Suspend();
        }
        if (model?.CanPresentDetails != true)
        {
            positions.Clear();
            session = null;
            source = [];
            SetStatus(string.Empty, actionable: false);
            Suspend();
            ReportFollowing();
            return;
        }
        var nextSession = model.SelectedSessionRecord?.Authority.SessionId;
        var next = model.ObservedConversationMessages.Select(MessageAnchor.From).ToArray();
        if (session != nextSession || !source.SequenceEqual(next) || tailRevision != model.ConversationTailRevision)
        {
            InvalidateVisibility();
            var deliberateTail = session == nextSession && tailRevision != model.ConversationTailRevision;
            session = nextSession;
            source = next;
            tailRevision = model.ConversationTailRevision;
            pending = true;
            anchorUnavailable = false;
            if (session is { } id && (deliberateTail || !positions.ContainsKey(id)))
            { positions[id] = new(null, 0, true); }
            var restorable = source.Length == 0 && session is { } current && positions[current].Anchor is not null;
            SetStatus(restorable
                ? "Read this exact conversation to restore its earlier reading position. No content was fetched on selection."
                : string.Empty, restorable);
        }
        ReportFollowing();
    }

    private void SetStatus(string text, bool actionable)
    {
        status.Text = text;
        status.IsVisible = actionable && text.Length != 0;
    }

    private void ReportFollowing()
    {
        var following = IsFollowing;
        if (following == reportedFollowing) { return; }
        reportedFollowing = following;
        FollowingChanged?.Invoke(this, EventArgs.Empty);
    }

    private void HostChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == Visual.IsVisibleProperty || args.Property == Window.WindowStateProperty) { Suspend(); }
        if (args.Property == Window.IsActiveProperty || args.Property == Visual.IsVisibleProperty
            || args.Property == Window.WindowStateProperty)
        {
            InvalidateVisibility();
            ScheduleVisibility();
        }
    }

    private void InvalidateVisibility()
    {
        visibleRequest = null;
        Interlocked.Increment(ref visibleEpoch);
    }

    private void ScheduleVisibility()
    {
        if (visibilityPosted || host is not Window { IsActive: true } || model?.UnseenOutput is null) { return; }
        visibilityPosted = true;
        Dispatcher.UIThread.Post(ObserveViewport, DispatcherPriority.Background);
    }

    private void ObserveViewport()
    {
        visibilityPosted = false;
        if (host is not Window { IsActive: true } window || model is not { UnseenOutput: { } request } current
            || !view.IsConversationPresented || pending || applying || !IsFollowing || !scroll.IsArrangeValid
            || scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y > TailThreshold
            || scroll.TranslatePoint(default, window) is not { } origin)
        { InvalidateVisibility(); return; }
        var viewport = new Rect(origin, scroll.Viewport).Intersect(new Rect(window.ClientSize));
        foreach (var container in Containers())
        {
            if (container.DataContext is not ConversationMessage { AssistantResponse: { } response } message
                || message.Request.RequestId != request) { continue; }
            foreach (var block in container.GetVisualDescendants().OfType<ChatMarkdownBlock>())
            {
                if (block.Kind != ChatMarkdownKind.Answer || !block.IsEffectivelyVisible || !block.IsArrangeValid
                    || block.Children.Count == 0 || !string.Equals(block.Markdown, response.Body, StringComparison.Ordinal)
                    || block.TranslatePoint(default, window) is not { } location
                    || new Rect(location, block.Bounds.Size).Intersect(viewport) is not { Width: > 0, Height: > 0 }) { continue; }
                if (visibleRequest == request) { return; }
                if (!current.OutputVisibilityOperation.IsCompleted)
                {
                    _ = RecheckAfterSaveAsync(current);
                    return;
                }
                visibleRequest = request;
                var epoch = Interlocked.Read(ref visibleEpoch);
                var revision = view.ConversationPresentationRevision;
                // Only event-observed state crosses to the storage thread, never Avalonia properties.
                current.ObserveVisibleOutput(message, () => epoch == Interlocked.Read(ref visibleEpoch)
                    && revision == view.ConversationPresentationRevision);
                return;
            }
        }
        InvalidateVisibility();
    }

    private async Task RecheckAfterSaveAsync(SessionsViewModel current)
    {
        visibilityPosted = true;
#pragma warning disable VSTHRD003 // Join the current session's owned visibility write before observing a newer viewport.
        try { await current.OutputVisibilityOperation; }
#pragma warning restore VSTHRD003
        finally { visibilityPosted = false; }
        ScheduleVisibility();
    }

    private IEnumerable<Control> Containers()
    {
        foreach (var list in new[] { messages, updates })
        {
            for (var index = 0; index < list.ItemCount; index++)
            {
                if (list.ContainerFromIndex(index) is { } container) { yield return container; }
            }
        }
    }

    private void Capture()
    {
        if (session is not { } id || source.Length == 0 || !view.IsConversationPresented || anchorUnavailable) { return; }
        var following = scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y <= TailThreshold;
        foreach (var container in Containers())
        {
            if (container.DataContext is not ConversationMessage message
                || container.TranslatePoint(default, scroll) is not { } point
                || point.Y + container.Bounds.Height <= 0 || point.Y >= scroll.Viewport.Height) { continue; }
            positions[id] = new(MessageAnchor.From(message), point.Y, following);
            SetStatus(following ? "Following the latest messages in the current conversation."
                : "Earlier reading position kept. New updates can be read deliberately without moving focus.", actionable: false);
            ReportFollowing();
            return;
        }
        if (positions.TryGetValue(id, out var previous)) { positions[id] = previous with { Following = following }; }
        ReportFollowing();
    }

    private void Restore()
    {
        Refresh();
        if (contentAnchorCurrent?.Invoke() != true)
        {
            contentAnchor = null;
            contentRectangle = null;
            contentAnchorCurrent = null;
        }
        if (contentAnchor is { } matchAnchor && contentRectangle?.Invoke() is { } rectangle
            && pending && view.IsConversationPresented && !applying)
        {
            applying = true;
            try
            {
                matchAnchor.BringIntoView(rectangle);
                pending = false;
                restoredOffset = scroll.Offset;
            }
            finally { applying = false; }
            return;
        }
        if (!pending || applying || !view.IsConversationPresented || session is not { } id || source.Length == 0
            || scroll.Viewport.Height <= 0 || !positions.TryGetValue(id, out var position)) { return; }
        applying = true;
        try
        {
            if (position.Following)
            {
                scroll.ScrollToEnd();
            }
            else if (position.Anchor is { } anchor)
            {
                var container = Containers().FirstOrDefault(candidate =>
                    candidate.DataContext is ConversationMessage message && MessageAnchor.From(message) == anchor);
                if (container?.TranslatePoint(default, scroll) is { } point)
                { scroll.Offset = new Vector(scroll.Offset.X, scroll.Offset.Y + point.Y - position.Offset); }
                else
                {
                    anchorUnavailable = true;
                    SetStatus("The earlier message and its exact version are not on this page. "
                        + "Read its page again or choose New updates. No replacement reading position was selected.", actionable: true);
                }
            }
            pending = false;
            restoredOffset = scroll.Offset;
            if (!anchorUnavailable)
            {
                SetStatus(position.Following ? "Following the latest messages in the current conversation."
                    : "Earlier reading position kept. New updates can be read deliberately without moving focus.", actionable: false);
            }
        }
        finally { applying = false; }
    }
}
