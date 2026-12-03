using System.Windows.Input;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

using AwesomeAssertions;

using Kora.Controls;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingApplyTests
{
    private static readonly string[] Choices = ["One", "Two", "Three"];
    private static readonly string[] Items = ["First", "Second"];

    [Fact]
    public Task Dropdown_applies_only_a_selection_the_user_makes() => HeadlessSession.RunAsync(() =>
    {
        var command = new CountingCommand();
        var choices = new ComboBox { ItemsSource = Choices, SelectedIndex = 0 };
        SettingApply.SetCommand(choices, command);
        var window = Show(choices);
        try
        {
            choices.SelectedIndex = 1;
            command.Count.Should().Be(0, "a refreshed or reloaded selection is not the user's change");

            choices.Focus();
            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);

            choices.SelectedIndex.Should().Be(2);
            command.Count.Should().Be(1);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Slider_applies_when_the_user_finishes_a_change_not_while_the_value_moves() => HeadlessSession.RunAsync(() =>
    {
        var command = new CountingCommand();
        var slider = new Slider { Minimum = -10, Maximum = 10, TickFrequency = 1, IsSnapToTickEnabled = true, Width = 200 };
        SettingApply.SetCommand(slider, command);
        var window = Show(slider);
        try
        {
            slider.Value = 4;
            command.Count.Should().Be(0, "a moving or refreshed value is not a finished change");

            slider.Focus();
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);

            slider.Value.Should().Be(5);
            command.Count.Should().Be(1);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Checkbox_shows_the_saved_state_until_its_command_changes_it() => HeadlessSession.RunAsync(() =>
    {
        var on = new CountingCommand();
        var off = new CountingCommand();
        var toggle = new CheckBox { IsChecked = false };
        SettingApply.SetOnCommand(toggle, on);
        SettingApply.SetOffCommand(toggle, off);
        var window = Show(toggle);
        try
        {
            Click(toggle);

            on.Count.Should().Be(1);
            off.Count.Should().Be(0);
            toggle.IsChecked.Should().BeFalse("a refused or failed change must never look applied");
            toggle.IsChecked = true;
            Click(toggle);
            off.Count.Should().Be(1);
            toggle.IsChecked.Should().BeTrue();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Checkbox_in_a_list_applies_to_its_own_item() => HeadlessSession.RunAsync(() =>
    {
        var on = new CountingCommand();
        var list = new ListBox
        {
            ItemsSource = Items,
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((_, _) =>
            {
                var box = new CheckBox();
                SettingApply.SetOnCommand(box, on);
                return box;
            }),
        };
        var window = Show(list);
        try
        {
            var second = list.ContainerFromIndex(1)!.GetLogicalDescendants().OfType<CheckBox>().Single();

            Click(second);

            list.SelectedItem.Should().Be("Second");
            on.Count.Should().Be(1);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Two_way_checkbox_applies_after_the_user_changes_it() => HeadlessSession.RunAsync(() =>
    {
        var command = new CountingCommand();
        var toggle = new CheckBox { IsChecked = false };
        SettingApply.SetCommand(toggle, command);
        var window = Show(toggle);
        try
        {
            toggle.IsChecked = true;
            command.Count.Should().Be(0);
            Click(toggle);
            command.Count.Should().Be(1);
            toggle.IsChecked.Should().BeFalse("the user's change stays for the two-way binding to save");
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Text_applies_when_the_user_presses_Enter_or_leaves_it() => HeadlessSession.RunAsync(() =>
    {
        var command = new CountingCommand();
        var text = new TextBox();
        var other = new Button { Content = "Next" };
        SettingApply.SetCommand(text, command);
        var window = Show(new StackPanel { Children = { text, other } });
        try
        {
            text.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            command.Count.Should().Be(1);
            other.Focus();
            command.Count.Should().Be(2);
            SettingApply.SetCommand(text, null);
            text.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            command.Count.Should().Be(2);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Number_field_applies_only_a_changed_valid_value() => HeadlessSession.RunAsync(() =>
    {
        var command = new CountingCommand();
        var field = new SettingsNumberField { Label = "Days", Minimum = 1, Maximum = 30, Value = 5, SavedValue = 5, ApplyCommand = command };
        var other = new Button { Content = "Next" };
        var window = Show(new StackPanel { Children = { field, other } });
        try
        {
            var input = field.FindControl<TextBox>("NumberInput")!;
            field.FindControl<Button>("ActionButton")!.IsVisible.Should().BeFalse("an applied field has no Save button");
            input.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            command.Count.Should().Be(0, "an unchanged value is not applied");

            input.Text = "40";
            other.Focus();
            command.Count.Should().Be(0, "an invalid value is never applied");
            field.Value.Should().Be(5);

            input.Focus();
            input.Text = "12";
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            command.Count.Should().Be(1);
            field.Value.Should().Be(12);
        }
        finally { window.Close(); }
    });

    private static Window Show(Control content)
    {
        var window = new Window { Content = content, Width = 400, Height = 300 };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    // A ToggleButton toggles its value and then raises Click when the user clicks it.
    private static void Click(CheckBox toggle)
    {
        toggle.IsChecked = toggle.IsChecked != true;
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private sealed class CountingCommand : ICommand
    {
        public int Count { get; private set; }
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Count++;
    }
}
