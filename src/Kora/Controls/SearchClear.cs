using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

using Path = Avalonia.Controls.Shapes.Path;

namespace Kora;

internal static class SearchClear
{
    internal static void Attach(TextBox input, string label, Action? clear = null, Button? button = null)
    {
        button ??= new Button();
        button.Width = 24;
        button.Height = 24;
        button.MinWidth = button.MinHeight = 0;
        button.Padding = default;
        // Fluent measures the two border pixels outside InnerRightContent. Let
        // the transparent hit area use them without growing a 24px search field.
        button.Margin = new(0, -1, 3, -1);
        button.VerticalAlignment = VerticalAlignment.Center;
        button.TabIndex = input.TabIndex;
        button.FocusAdorner = null;
        button.Background = Brushes.Transparent;
        button.BorderThickness = default;
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);

        // The regular button presenter paints over compact input borders on hover.
        // Keep the full hit target, but draw only the glyph and an inset focus ring.
        button.Template = new FuncControlTemplate<Button>((owner, _) => new Grid
        {
            Background = Brushes.Transparent,
            Children =
            {
                new Path
                {
                    Width = 12, Height = 12, Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Data = Geometry.Parse("M 3,3 L 13,13 M 13,3 L 3,13"),
                    StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round,
                    [!Path.StrokeProperty] = input[!TextBox.ForegroundProperty],
                },
                new Border
                {
                    Margin = new(3), CornerRadius = new(3), BorderThickness = new(1),
                    [!Border.BorderBrushProperty] = input[!TextBox.ForegroundProperty],
                    [!Visual.IsVisibleProperty] = owner[!Button.IsFocusedProperty],
                },
            },
        });
        button.Styles.Add(new Style(selector => selector.OfType<Button>().Not(s => s.Class(":pointerover")).Not(s => s.Class(":focus")))
        {
            Setters = { new Setter(Visual.OpacityProperty, 0.75) },
        });
        void Update() => button.IsEnabled = button.IsVisible = !string.IsNullOrEmpty(input.Text);
        input.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBox.TextProperty) { Update(); }
        };
        button.Click += (_, args) =>
        {
            args.Handled = true;
            if (clear is null) { input.SetCurrentValue(TextBox.TextProperty, string.Empty); }
            else { clear(); }
            input.Focus();
        };
        Update();
        input.InnerRightContent = button;
    }
}
