using System.Collections.Immutable;
using System.Runtime.InteropServices;

using Avalonia.Media.Imaging;

using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora;

/// <summary>
/// Owns decoded screenshot thumbnails for the observed messages of one exact session generation. Thumbnails are
/// passive presentation of retained session content: retiring the session, selection or privacy admission
/// cancels loading and disposes every decoded image.
/// </summary>
internal sealed partial class ConversationScreenshotGallery(SessionScreenshotReader reader, ILogger logger) : IDisposable
{
    internal const int ThumbnailWidth = 160;
    private static readonly IReadOnlyDictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>> None =
        new Dictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>>();
    private readonly HashSet<HostId<RequestIdentity>> observedRequests = [];
    private IReadOnlyDictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>> thumbnails = None;
    private IReadOnlyList<HostId<RequestIdentity>> completedRequests = [];
    private WorkSessionAuthorization? owner;
    private CancellationTokenSource? lifetime;
    private bool loading;
    private bool disposed;

    internal event EventHandler? Changed;
    internal Task Operation { get; private set; } = Task.CompletedTask;
    internal IReadOnlyDictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>> Thumbnails => thumbnails;
    internal bool HasUnavailable { get; private set; }

    internal bool Contains(ScreenshotThumbnail thumbnail) =>
        thumbnails.TryGetValue(thumbnail.Summary.Request, out var retained) && retained.Contains(thumbnail);

    /// <summary>Loads thumbnails for completed observed turns of the admitted session; null retires everything.</summary>
    internal void Observe(WorkSessionAuthorization? session, IEnumerable<ConversationMessage> messages)
    {
        if (disposed) { return; }
        if (session is null) { Retire(); return; }
        if (owner != session)
        {
            Retire();
            owner = session;
            lifetime = new();
        }
        completedRequests = [.. messages.Where(message => message.Request.SessionId == session.SessionId && message.Outcome is not null)
            .Select(message => message.Request.RequestId).Distinct()];
        if (!loading && completedRequests.Any(request => !observedRequests.Contains(request)))
        { Operation = LoadAsync(session, lifetime!); }
    }

    /// <summary>Reads, revalidates and decodes the exact full-size retained image; the caller owns the bitmap.</summary>
    internal async Task<Bitmap> OpenAsync(ScreenshotThumbnail thumbnail, CancellationToken cancellationToken)
    {
        if (disposed || !Contains(thumbnail))
        { throw new InvalidOperationException("This screenshot is no longer presented for the selected conversation."); }
        var content = await reader.ReadAsync(thumbnail.Summary, cancellationToken);
        var image = await Task.Run(() => Decode(content.Png, width: null), cancellationToken);
        if (!disposed && Contains(thumbnail)) { return image; }
        image.Dispose();
        throw new OperationCanceledException("The screenshot was retired while it was being read.");
    }

    private async Task LoadAsync(WorkSessionAuthorization session, CancellationTokenSource source)
    {
        loading = true;
        var token = source.Token;
        try
        {
            while (ReferenceEquals(lifetime, source) && completedRequests.Where(request => !observedRequests.Contains(request))
                .ToArray() is { Length: > 0 } pending)
            {
                var decoded = await DecodeAsync(session, pending, token);
                if (!ReferenceEquals(lifetime, source))
                {
                    Release(decoded.Values.SelectMany(static item => item));
                    return;
                }
                observedRequests.UnionWith(pending);
                if (decoded.Count != 0)
                {
                    var next = thumbnails.ToDictionary();
                    foreach (var (request, items) in decoded) { next[request] = items; }
                    thumbnails = next;
                }
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Unavailable(logger, exception.GetType().Name);
            if (ReferenceEquals(lifetime, source))
            {
                // Retire this generation's pending requests rather than retrying a failing inventory on every notification.
                observedRequests.UnionWith(completedRequests);
                HasUnavailable = true;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            if (ReferenceEquals(lifetime, source)) { loading = false; }
        }
    }

    private async Task<Dictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>>> DecodeAsync(
        WorkSessionAuthorization session, IReadOnlyList<HostId<RequestIdentity>> pending, CancellationToken token)
    {
        var index = await reader.ListAsync(session.SessionId, token);
        var decoded = new Dictionary<HostId<RequestIdentity>, IReadOnlyList<ScreenshotThumbnail>>();
        try
        {
            foreach (var request in pending)
            {
                var items = new List<ScreenshotThumbnail>();
                decoded[request] = items;
                foreach (var summary in index.ForRequest(request))
                {
                    try
                    {
                        var content = await reader.ReadAsync(summary, token);
                        items.Add(new(summary, await Task.Run(() => Decode(content.Png, Math.Min(summary.Width, ThumbnailWidth)), token)));
                    }
                    catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
                    {
                        // One corrupt or removed capture is reported without hiding the turn's other screenshots.
                        Unavailable(logger, exception.GetType().Name);
                        HasUnavailable = true;
                    }
                }
                if (items.Count == 0) { decoded.Remove(request); }
            }
            return decoded;
        }
        catch
        {
            Release(decoded.Values.SelectMany(static item => item));
            throw;
        }
    }

    private static Bitmap Decode(ImmutableArray<byte> png, int? width)
    {
        using var stream = new MemoryStream(ImmutableCollectionsMarshal.AsArray(png)!, writable: false);
        return width is { } thumbnail ? Bitmap.DecodeToWidth(stream, thumbnail, BitmapInterpolationMode.MediumQuality) : new(stream);
    }

    private void Retire()
    {
        var retired = lifetime;
        lifetime = null;
        retired?.Cancel();
        retired?.Dispose();
        owner = null;
        loading = false;
        observedRequests.Clear();
        completedRequests = [];
        HasUnavailable = false;
        var previous = thumbnails;
        thumbnails = None;
        if (previous.Count == 0) { return; }
        Changed?.Invoke(this, EventArgs.Empty);
        Release(previous.Values.SelectMany(static item => item));
    }

    private static void Release(IEnumerable<ScreenshotThumbnail> retired)
    {
        foreach (var thumbnail in retired) { thumbnail.Image.Dispose(); }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        Retire();
        disposed = true;
    }
}
