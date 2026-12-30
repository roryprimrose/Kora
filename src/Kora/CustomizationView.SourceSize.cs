using System.Globalization;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

using Kora.Controls;
using Kora.Core.Artifacts;

namespace Kora;

// How big the text in the source box is, against the largest file Kora saves.
internal sealed partial class CustomizationView
{
    internal readonly NamedTextBlock SourceSizeStatus = new() { TextWrapping = TextWrapping.Wrap, [!TextBlock.FontSizeProperty] = DesktopTypography.Size(11), Opacity = 0.8 };

    private void BindSourceSize()
    {
        AutomationProperties.SetAutomationId(SourceSizeStatus, "SourceBufferSize");
        AutomationProperties.SetName(SourceSizeStatus, "Size of this file");
        Editor.PropertyChanged += OnSourceSizeChanged;
        Closed += (_, _) =>
        {
            Editor.PropertyChanged -= OnSourceSizeChanged;
            SourceSizeStatus.Text = string.Empty;
        };
        UpdateSourceSize();
    }

    private void OnSourceSizeChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == TextBox.TextProperty) { UpdateSourceSize(); }
    }

    private void UpdateSourceSize()
    {
        var text = Editor.Text ?? string.Empty;
        if (text.Length == 0) { SourceSizeStatus.Text = string.Empty; return; }
        var size = ArtifactFileDocument.MeasureSourceBuffer(text);
        SourceSizeStatus.Text = size.Utf8Bytes is not { } bytes
            ? "Size unknown: the text contains a character that can't be saved."
            : bytes > ArtifactDefinition.MaximumContentLength
                ? string.Create(CultureInfo.CurrentCulture,
                    $"Too large to save: {bytes:N0} bytes. Files can be up to {ArtifactDefinition.MaximumContentLength:N0} bytes.")
                : string.Create(CultureInfo.CurrentCulture,
                    $"{bytes:N0} of {ArtifactDefinition.MaximumContentLength:N0} bytes.");
    }
}
