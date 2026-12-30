using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace Kora;

// Keep every word in a single selectable text layout. An embedded control would occupy
// one character, with its bottom edge as the baseline, even for a multi-line label.
internal sealed class GuideParagraph : Panel
{
    private readonly TextBlock? marker;
    private readonly List<(LinkButton Button, int Start, int Length)> links = [];

    internal GuideParagraph(TextBlock text, string prefix)
    {
        Text = text;
        Margin = prefix.Length == 0 ? text.Margin : new Thickness(0, 1, 0, 3);
        text.Margin = default;
        if (prefix.Length > 0)
        {
            marker = new TextBlock
            {
                Text = prefix.Replace("- ", "\u2022 ", StringComparison.Ordinal).TrimEnd(),
                FontFamily = text.FontFamily,
                FontWeight = text.FontWeight,
                VerticalAlignment = VerticalAlignment.Top,
            };
            marker.Bind(TextBlock.FontSizeProperty, text.GetObservable(TextBlock.FontSizeProperty));
            marker.Bind(TextBlock.LineHeightProperty, text.GetObservable(TextBlock.LineHeightProperty));
            marker.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("KoraAccentBrush"));
            Children.Add(marker);
        }
        Children.Add(text);
    }

    internal TextBlock Text { get; }

    internal HyperlinkButton AddLink(Run label, int start, int length)
    {
        var button = new LinkButton(label);
        links.Add((button, start, length));
        Children.Add(button);
        return button;
    }

    private double Gutter => marker is null ? 0 : marker.DesiredSize.Width + Text.FontSize * 0.65;

    protected override Size MeasureOverride(Size availableSize)
    {
        marker?.Measure(availableSize);
        var gutter = Gutter;
        Text.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - gutter)));
        foreach (var link in links) { link.Button.Measure(availableSize); }
        return new Size(gutter + Text.DesiredSize.Width, Math.Max(Text.DesiredSize.Height, marker?.DesiredSize.Height ?? 0));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (marker is not null) { marker.Arrange(new Rect(marker.DesiredSize)); }
        var gutter = Gutter;
        Text.Arrange(new Rect(gutter, 0, Math.Max(0, finalSize.Width - gutter), finalSize.Height));
        foreach (var link in links)
        {
            var ranges = Text.TextLayout.HitTestTextRange(link.Start, link.Length);
            link.Button.Place(ranges.ToArray(), new Vector(Text.Bounds.X, Text.Bounds.Y));
        }
        return finalSize;
    }

    // One keyboard stop per destination, with pointer and focus bounds only over its glyph ranges.
    private sealed class LinkButton : HyperlinkButton
    {
        private static readonly TextDecorationCollection HoverUnderline =
        [
            new TextDecoration
            {
                Location = TextDecorationLocation.Underline,
                StrokeThicknessUnit = TextDecorationUnit.FontRenderingEmSize,
                StrokeThickness = 0.12,
            },
        ];
        private Rect[] fragments = [];

        static LinkButton() => AffectsRender<LinkButton>(IsFocusedProperty, ForegroundProperty);

        internal LinkButton(Run label)
        {
            Template = null;
            FocusAdorner = null;
            RenderTransform = null;
            HorizontalAlignment = HorizontalAlignment.Stretch;
            VerticalAlignment = VerticalAlignment.Stretch;
            UseLayoutRounding = false;
            Bind(ForegroundProperty, this.GetResourceObservable("KoraAccentBrush"));
            label.Bind(TextElement.ForegroundProperty, this.GetObservable(ForegroundProperty));
            PointerEntered += (_, _) => label.TextDecorations = HoverUnderline;
            PointerExited += (_, _) => label.TextDecorations = TextDecorations.Underline;
        }

        protected override Type StyleKeyOverride => typeof(HyperlinkButton);

        internal void Place(Rect[] ranges, Vector origin)
        {
            var bounds = ranges.Aggregate(default(Rect), (area, next) => area.Union(next));
            var offset = new Vector(-bounds.X, -bounds.Y);
            fragments = ranges;
            for (var i = 0; i < fragments.Length; i++) { fragments[i] = fragments[i].Translate(offset); }
            Arrange(bounds.Translate(origin));
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            var outline = IsFocused ? new Pen(Foreground, 1.5) : null;
            foreach (var fragment in fragments)
            {
                context.DrawRectangle(Brushes.Transparent, null, fragment);
                if (outline is not null) { context.DrawRectangle(null, outline, fragment.Deflate(0.75)); }
            }
        }
    }
}
