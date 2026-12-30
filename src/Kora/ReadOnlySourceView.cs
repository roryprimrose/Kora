using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

using Kora.CodeHighlighting;
using Kora.Core.Presentation.CodeHighlighting;

namespace Kora;

internal sealed class ReadOnlySourceView : Grid
{
    private readonly TextBox find = new() { PlaceholderText = "Find in source", MinWidth = 140, IsUndoEnabled = false };
    private readonly TextBlock feedback = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Func<bool> admitted;
    internal NativeCodeBlock Code { get; }

    internal ReadOnlySourceView(string text, CodeLanguage language, Func<bool> admitted)
    {
        this.admitted = admitted;
        Code = new(new(text, language), new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"), [!TextBlock.FontSizeProperty] = DesktopTypography.Size(14),
        }, canRead: admitted, numberedSource: true);
        RowDefinitions = new("Auto,Auto,*");
        RowSpacing = 6;
        var next = new Button { Content = "Find next" };
        AutomationProperties.SetName(find, "Find in source");
        SearchClear.Attach(find, "Clear Find in source", () =>
        {
            find.Text = string.Empty;
            Code.SelectionReader!.ClearSelection();
            feedback.Text = string.Empty;
        });
        next.Click += (_, _) => FindNext();
        find.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter) { return; }
            args.Handled = true;
            FindNext();
        };
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.F && args.KeyModifiers == KeyModifiers.Control && admitted())
            { args.Handled = true; find.Focus(); }
        };
        Children.Add(new WrapPanel { Children = { find, next } });
        feedback.Text = "Turn off Wrap code for line numbers. Selection stays here and can't be copied to the clipboard.";
        Grid.SetRow(feedback, 1);
        Children.Add(feedback);
        var viewport = new ScrollViewer { Content = Code };
        Grid.SetRow(viewport, 2);
        Children.Add(viewport);
    }

    internal void FindNext()
    {
        if (!admitted()) { Retire(); return; }
        if (find.Text is not { Length: > 0 } term) { feedback.Text = "Enter text to find in this file."; return; }
        var selection = Code.SelectionReader!;
        var source = selection.Text!;
        var index = source.IndexOf(term, Math.Max(selection.SelectionStart, selection.SelectionEnd), StringComparison.OrdinalIgnoreCase);
        if (index < 0) { index = source.IndexOf(term, StringComparison.OrdinalIgnoreCase); }
        if (index < 0) { feedback.Text = "No match in this file. Change the search text."; return; }
        Code.SelectToggle!.IsChecked = true;
        selection.CaretIndex = index + term.Length;
        selection.SelectionStart = index;
        selection.SelectionEnd = index + term.Length;
        feedback.Text = "Match selected in plain text. Turn off Select literal code to see syntax colours.";
    }

    internal void Retire()
    {
        find.Text = string.Empty;
        Code.Retire();
    }
}
