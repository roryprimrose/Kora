using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;

namespace Kora.Controls;

/// <summary>
/// A whole-number spinner that accepts only digits. Typing never applies a value: Enter, leaving the field or
/// the arrows apply a valid entry, and an invalid entry stays visible with an error until it is fixed.
/// </summary>
public sealed class WholeNumberUpDown : NumericUpDown, IDiscardableNumberEntry
{
    private TextBox? editor;
    private ButtonSpinner? spinner;

    public WholeNumberUpDown()
    {
        FormatString = "0";
        Increment = 1;
        Styles.Add(new WholeNumberUpDownStyles());
    }

    /// <summary>Whether the visible text is an entry that cannot be applied.</summary>
    public bool HasInvalidEntry { get; private set; }

    protected override Type StyleKeyOverride => typeof(NumericUpDown);

    public void DiscardInvalidEntry()
    {
        if (HasInvalidEntry) { ShowText(CommittedText()); }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        editor = e.NameScope.Find<TextBox>("PART_TextBox");
        spinner = e.NameScope.Find<ButtonSpinner>("PART_Spinner");
        if (editor is not null) { WholeNumberText.Restrict(editor, () => Minimum < 0); }
        Validate();
    }

    // The base control applies every parsable keystroke; this control applies only finished entries.
    protected override void OnTextChanged(string? oldValue, string? newValue) => Validate();

    protected override void OnValueChanged(decimal? oldValue, decimal? newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        Validate();
    }

    protected override void OnMinimumChanged(decimal oldValue, decimal newValue)
    {
        base.OnMinimumChanged(oldValue, newValue);
        Validate();
    }

    protected override void OnMaximumChanged(decimal oldValue, decimal newValue)
    {
        base.OnMaximumChanged(oldValue, newValue);
        Validate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            base.OnKeyDown(e);
            return;
        }
        Commit();
        e.Handled = HasInvalidEntry;
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        Commit();
        var unfinished = HasInvalidEntry ? Text : null;
        // The base control would replace an invalid entry with the last value, or apply an empty entry as no value.
        if (unfinished is not null) { ShowText(CommittedText()); }
        base.OnLostFocus(e);
        if (unfinished is not null) { ShowText(unfinished); }
    }

    protected override void OnSpin(SpinEventArgs e)
    {
        if (HasInvalidEntry) { ShowText(CommittedText()); }
        else { Commit(); }
        base.OnSpin(e);
    }

    private void Commit()
    {
        if (!WholeNumberText.TryParse(Text, Bound(Minimum), Bound(Maximum), out var candidate)) { return; }
        if (Value != candidate) { SetCurrentValue(ValueProperty, (decimal?)candidate); }
        else if (!string.Equals(Text, CommittedText(), StringComparison.Ordinal)) { ShowText(CommittedText()); }
    }

    private void Validate()
    {
        var text = Text ?? string.Empty;
        var invalid = !string.Equals(text, CommittedText(), StringComparison.Ordinal)
            && !WholeNumberText.TryParse(text, Bound(Minimum), Bound(Maximum), out _);
        HasInvalidEntry = invalid;
        if (spinner is null) { return; }
        DataValidationErrors.SetError(spinner, invalid
            ? new DataValidationException(WholeNumberText.RangeMessage(Bound(Minimum), Bound(Maximum)))
            : null);
    }

    private void ShowText(string text)
    {
        SetCurrentValue(TextProperty, text);
        if (editor is not null) { editor.Text = text; }
    }

    private string CommittedText() => Value is { } value ? value.ToString(FormatString, NumberFormat) : string.Empty;

    private static long Bound(decimal value) =>
        value <= long.MinValue ? long.MinValue : value >= long.MaxValue ? long.MaxValue : (long)decimal.Round(value);
}
