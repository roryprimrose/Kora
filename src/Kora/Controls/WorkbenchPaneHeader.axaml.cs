using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Kora.Controls;

internal sealed partial class WorkbenchPaneHeader : UserControl
{
    public static readonly StyledProperty<string?> HeadingProperty =
        AvaloniaProperty.Register<WorkbenchPaneHeader, string?>(nameof(Heading));
    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<WorkbenchPaneHeader, string?>(nameof(Subtitle));
    public static readonly StyledProperty<string?> AssistantInitialProperty =
        AvaloniaProperty.Register<WorkbenchPaneHeader, string?>(nameof(AssistantInitial));

    public WorkbenchPaneHeader()
    {
        InitializeComponent();
        SizeChanged += (_, args) => Frame.Padding = new(args.NewSize.Width < 460 ? 12 : 30, 8);
    }

    public string? Heading { get => GetValue(HeadingProperty); set => SetValue(HeadingProperty, value); }
    public string? Subtitle { get => GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
    public string? AssistantInitial { get => GetValue(AssistantInitialProperty); set => SetValue(AssistantInitialProperty, value); }

    internal void SetIcon(Geometry? icon)
    {
        Initial.IsVisible = false;
        Icon.Data = icon;
    }
}
