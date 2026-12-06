using Avalonia.Controls;

using Kora.Application.ViewModels;

namespace Kora;

internal sealed partial class ContentLocationsView : UserControl
{
    public ContentLocationsView()
    {
        InitializeComponent();
        var picker = new ContentLocationPicker(this);
        DataContextChanged += (_, _) => (DataContext as MainViewModel)?.BindArtifactLocationPickers(picker, picker);
    }
}
