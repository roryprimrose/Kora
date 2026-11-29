using Avalonia.Media.Imaging;

using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private static readonly IReadOnlyDictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>> NoScreenshots =
        new Dictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>>();
    private ConversationScreenshotGallery? screenshotGallery;

    /// <summary>Presents one admitted full-size screenshot in the session Details pane; the presenter owns the bitmap.</summary>
    internal Func<ScreenshotThumbnail, Bitmap, Func<bool>, string>? PresentScreenshotDetails { get; set; }
    internal Task ScreenshotOperation => screenshotGallery?.Operation ?? Task.CompletedTask;

    /// <summary>Thumbnails by original request for the observed page of the selected private conversation only.</summary>
    public IReadOnlyDictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>> ScreenshotThumbnails =>
        ConversationReadingAvailable && screenshotGallery is { } gallery ? gallery.Thumbnails : NoScreenshots;

    private void ObserveScreenshots()
    {
        if (screenshots is null) { return; }
        if (screenshotGallery is null)
        {
            if (closed) { return; }
            screenshotGallery = new(screenshots, logger);
            screenshotGallery.Changed += OnScreenshotsChanged;
        }
        screenshotGallery.Observe(!closed && ConversationReadingAvailable ? selected?.Authority : null, ObservedConversationMessages);
        if (closed)
        {
            screenshotGallery.Changed -= OnScreenshotsChanged;
            screenshotGallery.Dispose();
        }
        OnPropertyChanged(nameof(ScreenshotThumbnails));
    }

    private void OnScreenshotsChanged(object? sender, EventArgs args)
    {
        if (screenshotGallery?.HasUnavailable == true)
        {
            status = "Some retained screenshots for this conversation could not be shown and may be damaged. "
                + "No other image was substituted; deleting the session removes them.";
            OnPropertyChanged(nameof(Status));
        }
        OnPropertyChanged(nameof(ScreenshotThumbnails));
    }

    /// <summary>Revalidates and opens the exact retained screenshot behind a presented thumbnail in Details.</summary>
    public async Task OpenScreenshotAsync(ScreenshotThumbnail thumbnail)
    {
        ArgumentNullException.ThrowIfNull(thumbnail);
        if (closed || screenshotGallery is not { } gallery || !ConversationReadingAvailable || selected is not { } target
            || thumbnail.Summary.Session != target.Authority.SessionId || !gallery.Contains(thumbnail))
        { throw new InvalidOperationException("This screenshot is not on the selected conversation's observed page."); }
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        bool Current() => !closed && access.CanInspect && access.ControlRevision == control && selectionEpoch == epoch
            && selected == target && ConversationReadingAvailable && gallery.Contains(thumbnail);
        var image = await gallery.OpenAsync(thumbnail, lifetime.Token);
        if (!Current() || PresentScreenshotDetails is not { } present)
        {
            image.Dispose();
            throw new OperationCanceledException("The selected conversation or screenshot changed before Details opened.");
        }
        status = present(thumbnail, image, Current);
        OnPropertyChanged(nameof(Status));
    }
}
