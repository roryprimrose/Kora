using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Infrastructure;
using Kora.Controls;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class WholeNumberUpDownTests
{
    [Theory]
    [InlineData("a")]
    [InlineData(".")]
    [InlineData("-")]
    [InlineData("+")]
    public async Task Typing_rejects_characters_that_cannot_form_a_whole_number(string typed)
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var host = Host.Create();
            host.Editor.CaretIndex = 1;
            host.Window.KeyTextInput(typed);
            host.Window.UpdateLayout();

            host.Editor.Text.Should().Be("5");
            host.Number.HasInvalidEntry.Should().BeFalse();
            host.Draft.Value.Should().Be(5);
        });
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("ten")]
    [InlineData("1e1")]
    public async Task Pasted_text_that_is_not_a_whole_number_is_undone(string text)
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var host = Host.Create();
            host.Editor.Text = text;
            host.Window.UpdateLayout();

            host.Editor.Text.Should().Be("5");
            host.Draft.Value.Should().Be(5);
        });
    }

    [Fact]
    public async Task Typing_applies_nothing_until_enter_and_then_applies_the_finished_number_once()
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var host = Host.Create();
            host.Editor.Text = "1";
            host.Editor.Text = "15";
            host.Window.UpdateLayout();
            host.Draft.Writes.Should().BeEmpty();

            host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            host.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);

            host.Draft.Writes.Should().Equal(15);
            host.Number.HasInvalidEntry.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData("150")]
    [InlineData("0")]
    [InlineData("")]
    public async Task Invalid_entry_stays_red_after_leaving_and_is_never_applied(string text)
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var host = Host.Create();
            var box = host.Spinner.GetVisualDescendants().OfType<Border>().First();
            var height = box.Bounds.Height;
            host.Editor.Text = text;
            host.Window.UpdateLayout();
            host.Number.HasInvalidEntry.Should().BeTrue();
            box.Bounds.Height.Should().Be(height, "the error message sits below the box instead of squashing it");
            DataValidationErrors.GetHasErrors(host.Spinner).Should().BeTrue();
            DataValidationErrors.GetErrors(host.Spinner)!.Cast<object>().Single()
                .Should().Be("Enter a whole number from 1 to 60.");

            host.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            host.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            host.Other.Focus();
            host.Window.UpdateLayout();

            host.Editor.Text.Should().Be(text);
            host.Number.HasInvalidEntry.Should().BeTrue();
            DataValidationErrors.GetHasErrors(host.Spinner).Should().BeTrue();
            host.Draft.Writes.Should().BeEmpty();
            host.Draft.Value.Should().Be(5);

            host.Editor.Focus();
            host.Editor.Text = "45";
            host.Other.Focus();
            host.Window.UpdateLayout();
            host.Draft.Writes.Should().Equal(45);
            DataValidationErrors.GetHasErrors(host.Spinner).Should().BeFalse();
        });
    }

    [Fact]
    public async Task Arrows_step_from_a_typed_number_or_from_the_current_value_after_an_invalid_entry()
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var host = Host.Create();
            host.Editor.Text = "30";
            host.Spinner.RaiseEvent(new SpinEventArgs(Spinner.SpinEvent, SpinDirection.Increase));
            host.Draft.Writes.Should().Equal(30, 31);
            host.Editor.Text.Should().Be("31");

            host.Editor.Text = "99";
            host.Spinner.RaiseEvent(new SpinEventArgs(Spinner.SpinEvent, SpinDirection.Decrease));
            host.Draft.Writes.Should().Equal(30, 31, 30);
            host.Editor.Text.Should().Be("30");
            host.Number.HasInvalidEntry.Should().BeFalse();
        });
    }

    [Fact]
    public async Task Choosing_a_setting_action_replaces_an_invalid_entry_even_when_the_value_is_unchanged()
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var host = Host.Create();
            host.Editor.Text = "150";
            host.Window.UpdateLayout();
            host.Actions.Flyout!.ShowAt(host.Actions);
            host.Window.UpdateLayout();
            var reset = ((MenuFlyout)host.Actions.Flyout).Items.OfType<MenuItem>().First();

            reset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            host.Window.UpdateLayout();

            host.Draft.Resets.Should().Be(1);
            host.Draft.Value.Should().Be(5);
            host.Editor.Text.Should().Be("5");
            host.Number.HasInvalidEntry.Should().BeFalse();
            DataValidationErrors.GetHasErrors(host.Spinner).Should().BeFalse();
        });
    }

    private sealed class Host : IDisposable
    {
        private Host(Window window, WholeNumberUpDown number, Button other, SettingActionsButton actions, Draft draft)
        {
            Window = window;
            Number = number;
            Other = other;
            Actions = actions;
            Draft = draft;
            Editor = number.GetVisualDescendants().OfType<TextBox>().Single();
            Spinner = number.GetVisualDescendants().OfType<ButtonSpinner>().Single();
        }

        public Window Window { get; }
        public WholeNumberUpDown Number { get; }
        public TextBox Editor { get; }
        public ButtonSpinner Spinner { get; }
        public Button Other { get; }
        public SettingActionsButton Actions { get; }
        public Draft Draft { get; }

        public static Host Create()
        {
            var draft = new Draft();
            var number = new WholeNumberUpDown { Minimum = 1, Maximum = 60, DataContext = draft,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            number.Bind(NumericUpDown.ValueProperty, new Binding(nameof(Draft.Value)) { Mode = BindingMode.TwoWay });
            var actions = new SettingActionsButton
            {
                SettingName = "Response timeout",
                ResetCommand = new AsyncCommand(() => { draft.Reset(); return Task.CompletedTask; },
                    exception => throw new InvalidOperationException("Unexpected reset failure.", exception)),
            };
            var other = new Button { Content = "Other" };
            var grid = new Grid { ColumnDefinitions = new("*,Auto,Auto"), Children = { number, other, actions } };
            Grid.SetColumn(other, 1);
            Grid.SetColumn(actions, 2);
            var window = new Window { Width = 500, Height = 160, Content = grid };
            window.Show();
            window.Activate();
            window.UpdateLayout();
            var host = new Host(window, number, other, actions, draft);
            host.Editor.Focus();
            draft.Writes.Clear();
            return host;
        }

        public void Dispose() => Window.Close();
    }

    private sealed class Draft : ObservableObject
    {
        private int value = 5;

        public int Value
        {
            get => value;
            set
            {
                if (SetProperty(ref this.value, value)) { Writes.Add(value); }
            }
        }

        public List<int> Writes { get; } = [];

        public int Resets { get; private set; }

        public void Reset()
        {
            Resets++;
            Value = 5;
        }
    }
}
