using Avalonia.Controls;
using Avalonia.Interactivity;

using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Commands;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private long listSearchVoiceFocusRevision;

    internal void BindListSearchVoice(MainViewModel host, Window owner)
    {
        var voiceLifetime = new NativeViewLifetime(this, owner, () => DataContext is SessionsViewModel { CanPresentDetails: true });
        AddHandler(LostFocusEvent, OnListSearchVoiceFocusLost);
        voiceLifetime.ActivationChanged += OnListSearchVoiceActivationChanged;
        owner.Closed += OnListSearchVoiceClosed;
        host.BindSessionMetadataSearchVoice(this, new SessionMetadataSearchVoiceTarget(
            ListSearchVoiceFocused,
            () =>
            {
                var model = DataContext as SessionsViewModel;
                var source = model?.CaptureListSearchVoiceAdmission();
                var focus = listSearchVoiceFocusRevision;
                var presentation = voiceLifetime.Capture();
                return () => ListSearchVoiceFocused() && ReferenceEquals(DataContext, model)
                    && focus == listSearchVoiceFocusRevision && presentation() && source?.Invoke() == true;
            },
            (action, origin, admitted) =>
            {
                var model = (SessionsViewModel)DataContext!;
                var focus = listSearchVoiceFocusRevision;
                var presentation = voiceLifetime.Capture();
                return model.ApplyListSearchVoiceAsync(action, true, origin,
                    () => admitted() && ReferenceEquals(DataContext, model)
                        && focus == listSearchVoiceFocusRevision && presentation());
            }, SessionMetadataSearchVoiceCommand.Surface.SessionList, "sessions-list", "Sessions list",
            action => ((SessionsViewModel)DataContext!).ListSearchVoiceReadback(action, "Sessions list"),
            action => ((SessionsViewModel)DataContext!).ListSearchVoiceUnavailableReason(action, true)));

        void OnListSearchVoiceClosed(object? sender, EventArgs args)
        {
            host.UnbindSessionMetadataSearchVoice(this);
            RemoveHandler(LostFocusEvent, OnListSearchVoiceFocusLost);
            voiceLifetime.ActivationChanged -= OnListSearchVoiceActivationChanged;
            voiceLifetime.Dispose();
            owner.Closed -= OnListSearchVoiceClosed;
        }
    }

    private bool ListSearchVoiceFocused() => DataContext is SessionsViewModel && IsEffectivelyVisible
        && SessionNameQuery.IsEffectivelyVisible
        && (SessionNameQuery.IsKeyboardFocusWithin || SearchSessionNames.IsKeyboardFocusWithin
            || NextSessionNameSearch.IsKeyboardFocusWithin || CancelSessionNameSearch.IsKeyboardFocusWithin
            || ClearSessionNameSearch.IsKeyboardFocusWithin)
        && TopLevel.GetTopLevel(this) is Window { IsActive: true, IsVisible: true, WindowState: not WindowState.Minimized };

    private void OnListSearchVoiceFocusLost(object? sender, RoutedEventArgs args) => listSearchVoiceFocusRevision++;
    private void OnListSearchVoiceActivationChanged(object? sender, EventArgs args) => listSearchVoiceFocusRevision++;
}
