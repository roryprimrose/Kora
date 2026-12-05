using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;

using Kora.Application.Documentation;

namespace Kora;

// Decodes only the bundled bytes it was admitted with, while attached, and follows the effective theme.
internal sealed class NativeDocumentImage : Decorator
{
    private const string ActualThemeVariantPropertyName = "ActualThemeVariant";
    private readonly NativeImagePart part;
    private readonly Image image;
    private Bitmap? bitmap;
    private bool showsLightTheme;

    public NativeDocumentImage(NativeImagePart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        this.part = part;
        image = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        AutomationProperties.SetName(image, part.AlternativeText);
        Child = image;
        MaxWidth = (double)part.Asset.PixelWidth / UserDocumentationImage.PixelsPerDisplayUnit;
        MaxHeight = (double)part.Asset.PixelHeight / UserDocumentationImage.PixelsPerDisplayUnit;
        HorizontalAlignment = HorizontalAlignment.Left;
        Margin = new Thickness(0, 4, 0, 10);
    }

    internal Bitmap? Bitmap => bitmap;

    internal bool ShowsLightThemeVariant => bitmap is not null && showsLightTheme;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Load();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        image.Source = null;
        bitmap?.Dispose();
        bitmap = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (bitmap is not null
            && string.Equals(change.Property.Name, ActualThemeVariantPropertyName, StringComparison.Ordinal))
        {
            Load();
        }
    }

    private void Load()
    {
        var lightTheme = ActualThemeVariant == ThemeVariant.Light && part.Asset.LightThemePng is not null;
        if (!ReferenceEquals(Child, image) || bitmap is not null && lightTheme == showsLightTheme)
        {
            return;
        }
        var bytes = lightTheme ? part.Asset.LightThemePng!.Value : part.Asset.Png;
        Bitmap next;
        try
        {
            using var stream = new MemoryStream(bytes.ToArray(), writable: false);
            next = new Bitmap(stream);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ShowUnavailable();
            return;
        }
        image.Source = next;
        bitmap?.Dispose();
        bitmap = next;
        showsLightTheme = lightTheme;
    }

    private void ShowUnavailable()
    {
        image.Source = null;
        bitmap?.Dispose();
        bitmap = null;
        MaxHeight = double.PositiveInfinity;
        Child = new TextBlock
        {
            Text = $"Image unavailable: {part.AlternativeText}",
            TextWrapping = TextWrapping.Wrap,
        };
    }
}
