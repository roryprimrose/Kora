using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Kora;

internal sealed class ReplyPresentationFence : IDisposable
{
    private readonly Control presenter;
    private Window? root;
    private long revision;
    private long resizeRevision;

    internal ReplyPresentationFence(Control presenter)
    {
        this.presenter = presenter;
        presenter.PropertyChanged += Changed;
        presenter.AttachedToVisualTree += Attached;
        presenter.DetachedFromVisualTree += Detached;
        ObserveRoot();
    }

    internal Func<bool> Capture(bool includeResize = true)
    {
        if (!presenter.IsEffectivelyVisible)
        { throw new InvalidOperationException("The original reply presenter is not visible."); }
        var version = Interlocked.Read(ref revision);
        var size = Interlocked.Read(ref resizeRevision);
        // Provider/source validators run off-dispatcher; only the native events read controls.
        return () => Interlocked.Read(ref revision) == version
            && (!includeResize || Interlocked.Read(ref resizeRevision) == size);
    }

    internal void Retire() => Interlocked.Increment(ref revision);
    internal void RetireForResize() => Interlocked.Increment(ref resizeRevision);

    private void Changed(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == Visual.IsVisibleProperty || args.Property == StyledElement.DataContextProperty) { Retire(); }
    }

    private void Attached(object? sender, VisualTreeAttachmentEventArgs args)
    { Retire(); ObserveRoot(); }

    private void Detached(object? sender, VisualTreeAttachmentEventArgs args)
    { Retire(); ReleaseRoot(); }

    private void ObserveRoot()
    {
        ReleaseRoot();
        root = presenter as Window ?? TopLevel.GetTopLevel(presenter) as Window;
        if (root is not null && !ReferenceEquals(root, presenter)) { root.PropertyChanged += Changed; }
    }

    private void ReleaseRoot()
    {
        if (root is not null && !ReferenceEquals(root, presenter)) { root.PropertyChanged -= Changed; }
        root = null;
    }

    public void Dispose()
    {
        Retire();
        ReleaseRoot();
        presenter.PropertyChanged -= Changed;
        presenter.AttachedToVisualTree -= Attached;
        presenter.DetachedFromVisualTree -= Detached;
    }
}
