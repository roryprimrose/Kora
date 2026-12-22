using Avalonia;
using Avalonia.Controls;

namespace Kora.Controls;

// Optional context, prompt, scrollable content and explicit actions. The owner supplies the decision.
internal sealed class NativeQuestionLayout : Grid
{
    public NativeQuestionLayout()
    {
        Margin = new Thickness(12);
        RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto");
        RowSpacing = 8;
    }
}
