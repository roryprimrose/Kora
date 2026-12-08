using Avalonia.Controls;
using Avalonia.Interactivity;

using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Commands;

namespace Kora;

internal sealed partial class SessionsManagementView
{
    private long listSearchVoiceFocusRevision;

    internal void BindListSearchVoice(MainViewModel host)
    {
        AddHandler(LostFocusEvent, OnListSearchVoiceFocusLost);
        lifetime.ActivationChanged += OnListSearchVoiceActivationChanged;
        Closed += OnListSearchVoiceClosed;
        host.BindSessionMetadataSearchVoice(this, new SessionMetadataSearchVoiceTarget(
            ListSearchVoiceFocused,
            () =>
            {
                var model = (SessionsViewModel)DataContext!;
                var source = model.CaptureListSearchVoiceAdmission();
                var focus = listSearchVoiceFocusRevision;
                var presentation = CapturePresentation();
                return () => ListSearchVoiceFocused() && ReferenceEquals(DataContext, model)
                    && focus == listSearchVoiceFocusRevision && presentation() && source();
            },
            (action, origin, admitted) =>
            {
                var model = (SessionsViewModel)DataContext!;
                var focus = listSearchVoiceFocusRevision;
                var presentation = CapturePresentation();
                return model.ApplyListSearchVoiceAsync(action, false, origin,
                    () => admitted() && ReferenceEquals(DataContext, model)
                        && focus == listSearchVoiceFocusRevision && presentation());
            }, SessionMetadataSearchVoiceCommand.Surface.SessionList, "session-management-list", "Session management list",
            action => ((SessionsViewModel)DataContext!).ListSearchVoiceReadback(action, "Session management list"),
            action => ((SessionsViewModel)DataContext!).ListSearchVoiceUnavailableReason(action, false)));

        void OnListSearchVoiceClosed(object? sender, EventArgs args)
        {
            host.UnbindSessionMetadataSearchVoice(this);
            RemoveHandler(LostFocusEvent, OnListSearchVoiceFocusLost);
            lifetime.ActivationChanged -= OnListSearchVoiceActivationChanged;
            Closed -= OnListSearchVoiceClosed;
        }
    }

    private bool ListSearchVoiceFocused() => !disposed && DataContext is SessionsViewModel && IsEffectivelyVisible
        && ListQuery.IsEffectivelyVisible
        && (ListQuery.IsKeyboardFocusWithin || ListSearchKind.IsKeyboardFocusWithin || ListNameAvailability.IsKeyboardFocusWithin
            || SearchList.IsKeyboardFocusWithin || NextListSearch.IsKeyboardFocusWithin
            || CancelListSearch.IsKeyboardFocusWithin || ClearListSearch.IsKeyboardFocusWithin)
        && TopLevel.GetTopLevel(this) is Window { IsActive: true, IsVisible: true, WindowState: not WindowState.Minimized };

    private void OnListSearchVoiceFocusLost(object? sender, RoutedEventArgs args) => listSearchVoiceFocusRevision++;
    private void OnListSearchVoiceActivationChanged(object? sender, EventArgs args) => listSearchVoiceFocusRevision++;
}
