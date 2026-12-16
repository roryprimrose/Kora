using System.Globalization;
using System.Windows.Input;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace Kora.Controls;

/// <summary>A whole-number setting whose binding is updated only when the user finishes moving the slider.</summary>
public sealed partial class SettingsSlider : UserControl
{
    public static readonly StyledProperty<string> LabelProperty =
        AvaloniaProperty.Register<SettingsSlider, string>(nameof(Label), string.Empty);
    public static readonly StyledProperty<bool> IsLabelVisibleProperty =
        AvaloniaProperty.Register<SettingsSlider, bool>(nameof(IsLabelVisible), true);
    public static readonly StyledProperty<string> UnitProperty =
        AvaloniaProperty.Register<SettingsSlider, string>(nameof(Unit), string.Empty);
    public static readonly StyledProperty<int> MinimumProperty =
        AvaloniaProperty.Register<SettingsSlider, int>(nameof(Minimum));
    public static readonly StyledProperty<int> MaximumProperty =
        AvaloniaProperty.Register<SettingsSlider, int>(nameof(Maximum), 100);
    public static readonly StyledProperty<int?> ValueProperty =
        AvaloniaProperty.Register<SettingsSlider, int?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<ICommand?> ApplyCommandProperty =
        AvaloniaProperty.Register<SettingsSlider, ICommand?>(nameof(ApplyCommand));

    private readonly Slider slider;
    private readonly TextBlock valueLabel;
    private TickBar[] tickBars = [];
    private double? inputStart;
    private bool publishing;

    public SettingsSlider()
    {
        AvaloniaXamlLoader.Load(this);
        slider = this.FindControl<Slider>("SliderInput")!;
        valueLabel = this.FindControl<TextBlock>("ValueLabel")!;
        slider.AddHandler(PointerPressedEvent, OnInputStarted, RoutingStrategies.Tunnel, handledEventsToo: true);
        slider.AddHandler(KeyDownEvent, OnKeyStarted, RoutingStrategies.Tunnel, handledEventsToo: true);
        slider.LostFocus += (_, _) => SynchronizeValue();
        slider.PropertyChanged += (_, change) =>
        {
            if (change.Property == Slider.ValueProperty) { UpdatePresentation(); }
            if (change.Property == Slider.MinimumProperty || change.Property == Slider.MaximumProperty) { UpdateTickMarks(); }
        };
        slider.TemplateApplied += (_, args) =>
        {
            tickBars = [args.NameScope.Get<TickBar>("TopTickBar"), args.NameScope.Get<TickBar>("BottomTickBar")];
            UpdateTickMarks();
        };
        SettingApply.SetCommand(slider, new CommitCommand(this));
        SynchronizeValue();
    }

    public string Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public bool IsLabelVisible { get => GetValue(IsLabelVisibleProperty); set => SetValue(IsLabelVisibleProperty, value); }
    public string Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public int Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public int Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public ICommand? ApplyCommand { get => GetValue(ApplyCommandProperty); set => SetValue(ApplyCommandProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (slider is null) { return; }
        if (change.Property == ValueProperty && !publishing) { SynchronizeValue(); }
        if (change.Property == LabelProperty || change.Property == UnitProperty || change.Property == AutomationProperties.NameProperty
            || change.Property == AutomationProperties.HelpTextProperty) { UpdatePresentation(); }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        SynchronizeValue();
        base.OnDetachedFromVisualTree(e);
    }

    private void SynchronizeValue()
    {
        // A refresh or replaced surface retires any unfinished input instead of saving it on a later release.
        inputStart = null;
        slider.SetCurrentValue(Slider.ValueProperty, (double)(Value ?? Minimum));
        UpdatePresentation();
    }

    private void OnInputStarted(object? sender, PointerPressedEventArgs args) => inputStart = slider.Value;

    private void UpdateTickMarks()
    {
        var spacing = Math.Max(1, Math.Ceiling((slider.Maximum - slider.Minimum) / 10));
        // Only the rendered bars use sparse marks; the slider still snaps and steps by one.
        foreach (var ticks in tickBars)
        {
            ticks.TickFrequency = spacing;
        }
    }

    private void OnKeyStarted(object? sender, KeyEventArgs args)
    {
        if (args.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
        { inputStart ??= slider.Value; }
    }

    private void Commit()
    {
        var start = inputStart;
        inputStart = null;
        if (start is null || slider.Value == start || !IsEffectivelyEnabled || !IsEffectivelyVisible
            || ApplyCommand?.CanExecute(null) == false) { SynchronizeValue(); return; }
        var candidate = checked((int)slider.Value);
        if (candidate == Value) { return; }
        publishing = true;
        try
        {
            SetCurrentValue(ValueProperty, candidate);
            // Eager setters may refuse synchronously; binding notifications raised inside a setter can be suppressed.
            BindingOperations.GetBindingExpressionBase(this, ValueProperty)?.UpdateTarget();
        }
        finally { publishing = false; SynchronizeValue(); }
        if (Value == candidate) { ApplyCommand?.Execute(null); }
    }

    private void UpdatePresentation()
    {
        var unit = slider.Value == 1 ? Unit switch
        {
            "seconds" => "second",
            "minutes" => "minute",
            "words" => "word",
            _ => Unit,
        } : Unit;
        valueLabel.Text = Value is null && inputStart is null
            ? "Not selected"
            : slider.Value.ToString("0", CultureInfo.CurrentCulture)
                + (string.Equals(unit, "%", StringComparison.Ordinal) ? "%" : " " + unit);
        var name = AutomationProperties.GetName(this);
        AutomationProperties.SetName(slider, string.IsNullOrWhiteSpace(name)
            ? string.IsNullOrEmpty(unit) ? Label : $"{Label} ({unit})"
            : name);
        AutomationProperties.SetHelpText(slider, AutomationProperties.GetHelpText(this));
    }

    private sealed class CommitCommand(SettingsSlider owner) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => owner.Commit();
    }
}
