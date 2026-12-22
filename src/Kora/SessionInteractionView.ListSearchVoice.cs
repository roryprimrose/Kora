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
        AddHandler(LostFocusEvent, OnListSearchVoiceFocusLost);
        owner.Deactivated += OnListSearchVoiceActivationChanged;
        owner.Closed += OnListSearchVoiceClosed;
        host.BindSessionMetadataSearchVoice(this, new SessionMetadataSearchVoiceTarget(
            ListSearchVoiceFocused,
            () =>
            {
                var model = (SessionsViewModel)DataContext!;
                var source = model.CaptureListSearchVoiceAdmission();
                var focus = listSearchVoiceFocusRevision;
                var presentation = auditPresentation?.Capture() ?? (static () => false);
                return () => ListSearchVoiceFocused() && ReferenceEquals(DataContext, model)
                    && focus == listSearchVoiceFocusRevision && presentation() && source();
            },
            (action, origin, admitted) =>
            {
                var model = (SessionsViewModel)DataContext!;
                var focus = listSearchVoiceFocusRevision;
                var presentation = auditPresentation?.Capture() ?? (static () => false);
                return model.ApplyListSearchVoiceAsync(action, false, origin,
                    () => admitted() && ReferenceEquals(DataContext, model)
                        && focus == listSearchVoiceFocusRevision && presentation());
            }, SessionMetadataSearchVoiceCommand.Surface.SessionList, "session-list", "Session list",
            action => ((SessionsViewModel)DataContext!).ListSearchVoiceReadback(action, "Session list"),
            action => ((SessionsViewModel)DataContext!).ListSearchVoiceUnavailableReason(action, false)));

        void OnListSearchVoiceClosed(object? sender, EventArgs args)
        {
            host.UnbindSessionMetadataSearchVoice(this);
            RemoveHandler(LostFocusEvent, OnListSearchVoiceFocusLost);
            owner.Deactivated -= OnListSearchVoiceActivationChanged;
            owner.Closed -= OnListSearchVoiceClosed;
        }
    }

    private bool ListSearchVoiceFocused() => DataContext is SessionsViewModel && IsEffectivelyVisible
        && ListQuery.IsEffectivelyVisible
        && (ListQuery.IsKeyboardFocusWithin || ListSearchKind.IsKeyboardFocusWithin || ListNameAvailability.IsKeyboardFocusWithin
            || SearchList.IsKeyboardFocusWithin || NextListSearch.IsKeyboardFocusWithin
            || CancelListSearch.IsKeyboardFocusWithin || ClearListSearch.IsKeyboardFocusWithin)
        && TopLevel.GetTopLevel(this) is Window { IsActive: true, IsVisible: true, WindowState: not WindowState.Minimized };

    private void OnListSearchVoiceFocusLost(object? sender, RoutedEventArgs args) => listSearchVoiceFocusRevision++;
    private void OnListSearchVoiceActivationChanged(object? sender, EventArgs args) => listSearchVoiceFocusRevision++;
}
