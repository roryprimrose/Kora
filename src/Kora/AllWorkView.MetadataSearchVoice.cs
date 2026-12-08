using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using Kora.Application.Presentation;
using Kora.Application.ViewModels;

namespace Kora;

internal sealed partial class AllWorkView
{
    private MainViewModel? metadataSearchVoiceHost;
    private long metadataSearchFocusRevision;

    internal void BindMetadataSearchVoice(MainViewModel host)
    {
        if (metadataSearchVoiceHost is not null) { throw new InvalidOperationException("Metadata search is already bound."); }
        metadataSearchVoiceHost = host;
        AddHandler(LostFocusEvent, OnMetadataSearchFocusLost);
        lifetime.ActivationChanged += OnMetadataSearchActivationChanged;
        Disposed += OnMetadataSearchDisposed;
        host.BindSessionMetadataSearchVoice(this, new SessionMetadataSearchVoiceTarget(
            MetadataSearchFocused,
            () =>
            {
                var source = Model.CaptureMetadataSearchVoiceAdmission();
                var focus = metadataSearchFocusRevision;
                var presentation = CapturePresentation();
                return () => MetadataSearchFocused() && focus == metadataSearchFocusRevision && presentation() && source();
            },
            (action, origin, admitted) =>
            {
                var focus = metadataSearchFocusRevision;
                var presentation = CapturePresentation();
                return Model.ApplyMetadataSearchVoiceAsync(action, origin,
                    () => admitted() && focus == metadataSearchFocusRevision && presentation());
            }));
    }

    private bool MetadataSearchFocused() => !disposed && IsEffectivelyVisible && IsKeyboardFocusWithin
        && TopLevel.GetTopLevel(this) is Window { IsActive: true, IsVisible: true, WindowState: not WindowState.Minimized };

    private void OnMetadataSearchFocusLost(object? sender, RoutedEventArgs args) => metadataSearchFocusRevision++;
    private void OnMetadataSearchActivationChanged(object? sender, EventArgs args) => metadataSearchFocusRevision++;

    private void OnMetadataSearchDisposed(object? sender, EventArgs args)
    {
        metadataSearchVoiceHost!.UnbindSessionMetadataSearchVoice(this);
        metadataSearchVoiceHost = null;
        RemoveHandler(LostFocusEvent, OnMetadataSearchFocusLost);
        lifetime.ActivationChanged -= OnMetadataSearchActivationChanged;
        Disposed -= OnMetadataSearchDisposed;
    }
}
