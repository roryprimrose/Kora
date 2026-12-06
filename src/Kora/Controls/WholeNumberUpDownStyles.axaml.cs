using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Kora.Controls;

/// <summary>The appearance of every <see cref="WholeNumberUpDown"/>, carried by the control so each window renders it the same way.</summary>
public sealed partial class WholeNumberUpDownStyles : Styles
{
    public WholeNumberUpDownStyles() => AvaloniaXamlLoader.Load(this);
}
