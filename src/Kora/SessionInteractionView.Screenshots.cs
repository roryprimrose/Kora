using System.Globalization;

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private Bitmap? screenshotImage;
    private Func<bool>? screenshotAdmission;
    internal ScreenshotThumbnail? ActiveScreenshot { get; private set; }

    /// <summary>Shows one retained screenshot passively in the expanded Details pane; ownership of the bitmap transfers here.</summary>
    internal bool ShowScreenshot(ScreenshotThumbnail thumbnail, Bitmap image, Func<bool> admitted)
    {
        if (!admitted() || observedModel?.CanPresentDetails != true
            || observedModel.SelectedSessionRecord?.Authority.SessionId != thumbnail.Summary.Session
            || TopLevel.GetTopLevel(this) is not ResponseWindow window || !window.PrepareDetailsLayout())
        {
            image.Dispose();
            return false;
        }
        HideDetails();
        screenshotImage = image;
        screenshotAdmission = admitted;
        ActiveScreenshot = thumbnail;
        var summary = thumbnail.Summary;
        var picture = new Image
        {
            Source = image,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(picture, thumbnail.Label);
        var caption = new TextBlock
        {
            Text = thumbnail.Label + " - captured " + summary.CapturedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
                + ", " + summary.Width.ToString(CultureInfo.CurrentCulture) + " x " + summary.Height.ToString(CultureInfo.CurrentCulture)
                + " px. Retained with this conversation and removed when the session is deleted.",
            TextWrapping = TextWrapping.Wrap,
        };
        var reader = new ScrollViewer
        {
            Name = "ScreenshotReader",
            Content = picture,
            Focusable = true,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        AutomationProperties.SetName(reader, "Screenshot: " + thumbnail.Label);
        var content = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 8 };
        content.Children.Add(caption);
        Grid.SetRow(reader, 1);
        content.Children.Add(reader);
        DetailsHeading.Text = thumbnail.Label;
        DetailsContent.Content = content;
        PresentDocumentTabs();
        RevealDetails();
        // Give the full image the available width without replacing the user's document split.
        if (!IsNarrow)
        {
            ReadingPanes.ColumnDefinitions[0].Width = new(ConversationPane.MinWidth);
            ReadingPanes.ColumnDefinitions[2].Width = new(1, GridUnitType.Star);
        }
        if (!admitted())
        {
            HideDetails();
            return false;
        }
        reader.Focus();
        return true;
    }

    private void ClearScreenshotDetails()
    {
        screenshotAdmission = null;
        ActiveScreenshot = null;
        if (screenshotImage is { } image)
        {
            screenshotImage = null;
            image.Dispose();
        }
    }
}
