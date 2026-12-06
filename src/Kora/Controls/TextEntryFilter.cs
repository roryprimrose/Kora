using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Kora.Controls;

/// <summary>
/// Limits a text box to the characters its setting accepts. Typed characters outside the set are ignored, and a
/// paste or other change that adds one is undone, so the field only ever holds characters the setting can use.
/// </summary>
public sealed class TextEntryFilter : AvaloniaObject
{
    public static readonly AttachedProperty<string?> AllowedCharactersProperty =
        AvaloniaProperty.RegisterAttached<TextEntryFilter, TextBox, string?>("AllowedCharacters");
    private static readonly AttachedProperty<string?> AcceptedTextProperty =
        AvaloniaProperty.RegisterAttached<TextEntryFilter, TextBox, string?>("AcceptedText");

    static TextEntryFilter()
    {
        AllowedCharactersProperty.Changed.AddClassHandler<TextBox>(OnAllowedCharactersChanged);
    }

    public static string? GetAllowedCharacters(TextBox box) => box.GetValue(AllowedCharactersProperty);
    public static void SetAllowedCharacters(TextBox box, string? value) => box.SetValue(AllowedCharactersProperty, value);

    internal static bool IsAllowed(string? text, string? allowed) =>
        string.IsNullOrEmpty(allowed) || string.IsNullOrEmpty(text) || text.All(allowed.Contains);

    private static void OnAllowedCharactersChanged(TextBox box, AvaloniaPropertyChangedEventArgs args)
    {
        box.RemoveHandler(InputElement.TextInputEvent, OnTextInput);
        box.PropertyChanged -= OnTextChanged;
        if (string.IsNullOrEmpty(args.NewValue as string)) { return; }
        box.SetValue(AcceptedTextProperty, box.Text);
        box.AddHandler(InputElement.TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
        box.PropertyChanged += OnTextChanged;
    }

    private static void OnTextInput(object? sender, TextInputEventArgs args)
    {
        if (sender is TextBox box && !IsAllowed(args.Text, GetAllowedCharacters(box))) { args.Handled = true; }
    }

    private static void OnTextChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (sender is not TextBox box || args.Property != TextBox.TextProperty) { return; }
        var text = args.NewValue as string;
        if (IsAllowed(text, GetAllowedCharacters(box)))
        {
            box.SetValue(AcceptedTextProperty, text);
            return;
        }
        var accepted = box.GetValue(AcceptedTextProperty);
        var caret = box.CaretIndex;
        box.Text = accepted;
        box.CaretIndex = Math.Min(caret, accepted?.Length ?? 0);
    }
}
