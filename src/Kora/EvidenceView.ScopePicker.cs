using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Kora;

internal sealed partial class EvidenceView
{
    private Func<bool>? scopePickerCurrent;
    internal Task ScopePickerOperation { get; private set; } = Task.CompletedTask;

    private void BindScopePicker(EvidenceViewModel model)
    {
        (ListBoxItem Row, EvidenceViewModel.ScopeChoice Choice)? pressedScope = null;
        ScopeOptions.ItemTemplate = new FuncDataTemplate<EvidenceViewModel.ScopeChoice>((choice, _) =>
        {
            if (choice is null) { return null; }
            var text = new TextBlock { Text = choice.Label, TextWrapping = TextWrapping.Wrap,
                [!TextBlock.FontSizeProperty] = DesktopTypography.Size(choice.IsHeading ? 11 : 13),
                FontWeight = choice.IsHeading ? FontWeight.SemiBold : FontWeight.Normal };
            if (choice.IsHeading) { text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable("KoraMutedForegroundBrush")); }
            Avalonia.Automation.AutomationProperties.SetName(text, choice.Session is null || choice.Contextual ? choice.Label
                : (choice.Archived ? "Done: " : "Active: ") + choice.Label);
            return text;
        });
        ScopeOptions.ContainerPrepared += (_, args) =>
        {
            if (args.Container is ListBoxItem item && item.DataContext is EvidenceViewModel.ScopeChoice choice)
            {
                item.IsEnabled = !choice.IsHeading;
                item.Focusable = !choice.IsHeading;
                item.MinHeight = choice.IsHeading ? 28 : 32;
            }
        };
        ScopePopup.Opened += async (_, _) => await (ScopePickerOperation = OpenAsync());
        ScopePopup.Closed += (_, _) =>
        {
            pressedScope = null;
            scopePickerCurrent = null;
            ScopeOptions.SelectedItem = null;
            model.ScopeSearch = string.Empty;
        };
        MoreScopes.Click += async (_, _) =>
        {
            if (scopePickerCurrent?.Invoke() == true) { await (ScopePickerOperation = model.LoadScopesAsync()); }
            else { CloseScopePicker(); }
        };
        ScopeOptions.AddHandler(PointerPressedEvent, (_, args) =>
        {
            if (args.GetCurrentPoint(ScopeOptions).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
            {
                var row = (args.Source as Avalonia.Visual)?.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();
                pressedScope = row is { DataContext: EvidenceViewModel.ScopeChoice { IsHeading: false } choice } ? (row, choice) : null;
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        ScopeOptions.AddHandler(PointerReleasedEvent, (_, args) =>
        {
            if (args.InitialPressMouseButton != MouseButton.Left) { return; }
            var pressed = pressedScope;
            pressedScope = null;
            // Scroll capture retargets releases; validate the pressed row's current bounds instead.
            if (pressed is { } click && click.Row.IsEffectivelyVisible && click.Row.IsEffectivelyEnabled
                && ScopeOptions.IsVisualAncestorOf(click.Row) && ReferenceEquals(click.Row.DataContext, click.Choice)
                && new Avalonia.Rect(click.Row.Bounds.Size).Contains(args.GetPosition(click.Row))
                && new Avalonia.Rect(ScopeOptions.Bounds.Size).Contains(args.GetPosition(ScopeOptions)))
            { args.Handled = true; Commit(click.Choice); }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        ScopeOptions.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.KeyModifiers == KeyModifiers.None && args.Key is Key.Enter or Key.Space
                && ScopeOptions.SelectedItem is EvidenceViewModel.ScopeChoice choice)
            { args.Handled = true; Commit(choice); }
        }, RoutingStrategies.Tunnel);
        ScopeSearch.KeyDown += (_, args) =>
        {
            if (args.Key is not (Key.Down or Key.Up)) { return; }
            var choices = ScopeOptions.Items.OfType<EvidenceViewModel.ScopeChoice>().Where(choice => !choice.IsHeading);
            if (!string.IsNullOrEmpty(model.ScopeSearch)) { choices = choices.Where(choice => choice.Session is not null && !choice.Contextual); }
            var choice = args.Key == Key.Down ? choices.FirstOrDefault() : choices.LastOrDefault();
            if (choice is not null)
            {
                ScopeOptions.SelectedItem = choice;
                ScopeOptions.ScrollIntoView(choice);
                ScopeOptions.ContainerFromItem(choice)?.Focus(NavigationMethod.Directional);
            }
            args.Handled = true;
        };
        ScopePopupContent.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (IsClipboardShortcut(args)) { args.Handled = true; }
            else if (args.Key == Key.Escape)
            { args.Handled = true; CloseScopePicker(restoreFocus: true); }
        }, RoutingStrategies.Tunnel);
        ScopeChoice.KeyDown += (_, args) =>
        {
            if (args.Key is Key.Down or Key.F4 && !ScopePopup.IsOpen)
            { args.Handled = true; ScopeChoice.IsChecked = true; }
        };
        model.PropertyChanged += OnModelChanged;
        lifetime.PresentationChanged += OnPickerPresentationChanged;
        Closed += (_, _) =>
        {
            CloseScopePicker();
            model.PropertyChanged -= OnModelChanged;
            lifetime.PresentationChanged -= OnPickerPresentationChanged;
        };

        async Task OpenAsync()
        {
            if (!IsBoundTo(model) || !IsNativePresented || !model.ShowSearch)
            { CloseScopePicker(); return; }
            var presented = CapturePresentation();
            var admitted = model.CaptureScopeAdmission();
            var revision = model.FilterRevision;
            scopePickerCurrent = () => !disposed && IsBoundTo(model) && presented() && admitted()
                && model.ShowSearch && revision == model.FilterRevision;
            if (!model.EnsurePresentationAdmission() || !ScopePopup.IsOpen || scopePickerCurrent?.Invoke() != true)
            { CloseScopePicker(); return; }
            model.ScopeSearch = string.Empty;
            ScopeSearch.Focus(NavigationMethod.Tab);
            await model.LoadInitialScopesAsync();
            if (scopePickerCurrent?.Invoke() != true) { CloseScopePicker(); }
        }

        void Commit(EvidenceViewModel.ScopeChoice choice)
        {
            if (scopePickerCurrent?.Invoke() != true || !model.TryChooseScope(choice))
            { CloseScopePicker(); return; }
            CloseScopePicker(restoreFocus: true);
        }

        void OnModelChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (ScopePopup.IsOpen && scopePickerCurrent?.Invoke() != true) { CloseScopePicker(); }
        }

        void OnPickerPresentationChanged(object? sender, EventArgs args)
        {
            if (!IsNativePresented) { CloseScopePicker(); }
        }
    }

    private void CloseScopePicker(bool restoreFocus = false)
    {
        ScopePopup.IsOpen = false;
        scopePickerCurrent = null;
        if (restoreFocus && IsNativePresented) { ScopeChoice.Focus(NavigationMethod.Tab); }
    }

    private static bool IsClipboardShortcut(KeyEventArgs args) =>
        args.KeyModifiers.HasFlag(KeyModifiers.Control) && args.Key is Key.C or Key.X or Key.Insert
        || args.KeyModifiers.HasFlag(KeyModifiers.Shift) && args.Key == Key.Delete;
}
