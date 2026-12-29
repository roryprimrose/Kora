using System.Globalization;
using System.Windows.Input;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Controls;
using Kora.Core.Configuration;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsSliderTests
{
    [Fact]
    public Task Unit_labels_follow_singular_plural_transitions_without_changing_finished_input() =>
        HeadlessSession.RunAsync(() =>
        {
            foreach (var (unit, singular) in new[]
            {
                ("seconds", "second"),
                ("minutes", "minute"),
                ("words", "word"),
                ("%", "%"),
                ("pixels", "pixels"),
            })
            {
                var source = new Selection();
                source.Refresh(1);
                var field = new SettingsSlider { Label = "Amount", Unit = unit, DataContext = source, Width = 300 };
                field.Bind(SettingsSlider.ValueProperty, new Binding(nameof(Selection.Value)) { Mode = BindingMode.TwoWay });
                AutomationProperties.SetHelpText(field, "Existing setting guidance.");
                var window = Show(field);
                try
                {
                    var slider = field.FindControl<Slider>("SliderInput")!;
                    var label = field.FindControl<TextBlock>("ValueLabel")!;
                    label.Text.Should().Be(unit is "%" ? "1%" : "1 " + singular);
                    AutomationProperties.GetName(slider).Should().Be($"Amount ({singular})");
                    slider.Focus();
                    window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                    label.Text.Should().Be(unit is "%" ? "2%" : "2 " + unit);
                    AutomationProperties.GetName(slider).Should().Be($"Amount ({unit})");
                    source.Writes.Should().BeEmpty("a wording update is still only a preview before release");
                    window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                    window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                    label.Text.Should().Be(unit is "%" ? "1%" : "1 " + singular);
                    AutomationProperties.GetName(slider).Should().Be($"Amount ({singular})");
                    window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                    source.Writes.Should().Equal(2, 1);
                    source.Refresh(0);
                    label.Text.Should().Be(unit is "%" ? "0%" : "0 " + unit);
                    AutomationProperties.GetName(slider).Should().Be($"Amount ({unit})");
                    AutomationProperties.SetName(field, "Original accessible name");
                    source.Refresh(1);
                    AutomationProperties.GetName(slider).Should().Be("Original accessible name");
                    AutomationProperties.GetHelpText(slider).Should().Be("Existing setting guidance.");
                }
                finally { window.Close(); }
            }
        });

    [Theory]
    [InlineData(0, 100)]
    [InlineData(75, 200)]
    [InlineData(1, 60)]
    [InlineData(0, 5)]
    public Task Sparse_rendered_marks_do_not_remove_intermediate_keyboard_or_pointer_values(int minimum, int maximum) =>
        HeadlessSession.RunAsync(() =>
        {
            var source = new Selection();
            source.Refresh(minimum + 2);
            var field = new SettingsSlider { Minimum = minimum, Maximum = maximum, DataContext = source, Width = 300 };
            field.Bind(SettingsSlider.ValueProperty, new Binding(nameof(Selection.Value)) { Mode = BindingMode.TwoWay });
            var window = Show(field);
            try
            {
                var slider = field.FindControl<Slider>("SliderInput")!;
                slider.TickPlacement = TickPlacement.Outside;
                window.UpdateLayout();
                var bars = slider.GetVisualDescendants().OfType<TickBar>().Where(bar => bar.IsVisible).ToArray();
                bars.Should().HaveCount(2);
                foreach (var bar in bars)
                {
                    var drawing = new DrawingGroup();
                    using (var context = drawing.Open()) { bar.Render(context); }
                    drawing.Children.Count.Should().BeInRange(2, 11, "large ranges have at most eleven rendered dashes per rail");
                    if (maximum - minimum == 5) { drawing.Children.Should().HaveCount(6, "small ranges retain every graduation"); }
                }
                slider.Focus();
                window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                source.Writes.Should().BeEmpty();
                window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                source.Value.Should().Be(minimum + 3);

                var track = slider.GetVisualDescendants().OfType<Track>().Single();
                var thumb = slider.GetVisualDescendants().OfType<Thumb>().Single();
                var start = ThumbPoint(slider, window);
                var end = start + new Vector((track.Bounds.Width - thumb.Bounds.Width) / (maximum - minimum), 0);
                window.MouseDown(start, MouseButton.Left);
                window.MouseMove(end, RawInputModifiers.LeftMouseButton);
                slider.Value.Should().Be(minimum + 4);
                source.Writes.Should().Equal(minimum + 3);
                window.MouseUp(end, MouseButton.Left);
                source.Writes.Should().Equal(minimum + 3, minimum + 4);
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task Keyboard_and_pointer_publish_one_exact_finished_value_before_applying() => HeadlessSession.RunAsync(() =>
    {
        var source = new Selection();
        var applied = new List<int?>();
        var field = new SettingsSlider { Label = "Volume", Unit = "%", DataContext = source, Width = 300 };
        field.Bind(SettingsSlider.ValueProperty, new Binding(nameof(Selection.Value)) { Mode = BindingMode.TwoWay });
        field.ApplyCommand = new Apply(() => applied.Add(source.Value));
        var window = Show(field);
        try
        {
            var slider = field.FindControl<Slider>("SliderInput")!;
            var label = field.FindControl<TextBlock>("ValueLabel")!;
            slider.Focus();
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            label.Text.Should().Be("42%");
            source.Writes.Should().BeEmpty();
            applied.Should().BeEmpty();
            window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            source.Writes.Should().Equal(42);
            applied.Should().Equal(42);
            window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            source.Writes.Should().Equal([42], "duplicate releases and navigation never save");

            var start = ThumbPoint(slider, window);
            var end = start + new Vector(50, 0);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(25, 0), RawInputModifiers.LeftMouseButton);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            slider.Value.Should().BeGreaterThan(42);
            slider.Value.Should().Be(Math.Truncate(slider.Value));
            source.Writes.Should().Equal([42], "dragging never reaches even an eager saving setter");
            var candidate = (int)slider.Value;
            window.MouseUp(end, MouseButton.Left);
            source.Writes.Should().Equal(42, candidate);
            applied.Should().Equal([42, candidate], "capture loss and release cannot apply twice");

            slider.Focus();
            window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
            window.KeyRelease(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
            source.Value.Should().Be(100);
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            source.Writes.Should().HaveCount(3, "a key at the bound is not a change");
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData("refresh")]
    [InlineData("disable")]
    [InlineData("detach")]
    [InlineData("blur")]
    [InlineData("refuse")]
    public Task Refresh_revocation_and_refusal_do_not_save_stale_input_or_show_false_success(string transition) =>
        HeadlessSession.RunAsync(() =>
        {
            var source = new Selection();
            var applied = 0;
            var field = new SettingsSlider { Label = "Delay", Unit = "seconds", DataContext = source, Width = 300 };
            field.Bind(SettingsSlider.ValueProperty, new Binding(nameof(Selection.Value)) { Mode = BindingMode.TwoWay });
            field.ApplyCommand = new Apply(() => applied++);
            var other = new Button { Content = "Other setting" };
            var panel = new StackPanel { Children = { field, other } };
            var window = Show(panel);
            try
            {
                var slider = field.FindControl<Slider>("SliderInput")!;
                slider.Focus();
                window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                if (transition is "refresh") { source.Refresh(55); }
                if (transition is "disable") { field.IsEnabled = false; }
                if (transition is "detach") { window.Content = null; window.Content = panel; slider.Focus(); }
                if (transition is "blur") { other.Focus(); }
                if (transition is "refuse") { source.Refuse = true; }
                window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                if (transition is "refuse")
                {
                    source.Writes.Should().Equal(41);
                    source.Value.Should().Be(40);
                    field.Value.Should().Be(40);
                    slider.Value.Should().Be(40, "the saved value remains visible after a refused eager setter");
                    applied.Should().Be(0, "a refused binding must not save the previous value");
                }
                else
                {
                    source.Writes.Should().BeEmpty();
                    applied.Should().Be(0);
                    slider.Value.Should().Be(source.Value);
                }
                if (transition is "refresh") { slider.Value.Should().Be(55); }
            }
            finally { window.Close(); }
        });

    [Fact]
    public async Task Settings_keep_all_seven_domain_ranges_units_and_values_and_defer_the_eager_summary_setter()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await fixture.InitializeAsync();
            await fixture.Main.RefreshSpeechTextCommand.ExecuteAsync();
            var window = new SettingsWindow(fixture.Main);
            window.Show();
            try
            {
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.ShowFilter(SpeechTextCommand.DelayId);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                fixture.Main.CaptionRowDelaySeconds.Should().Be(1, "the caption delay row shows the saved delay without applying it");
                var fields = browser.Items.SelectMany(page => page.GetLogicalDescendants()).OfType<SettingsSlider>().ToArray();
                fields.Length.Should().Be(7);
                foreach (var (name, minimum, maximum, initial, unit, valueLabel) in new[]
                {
                    ("Volume", 0, 100, 100, "%", "100%"),
                    ("App text size", 75, 200, 100, "%", "100%"),
                    ("Hide responses after", 1, 60, 5, "seconds", "5 seconds"),
                    ("Presence timeout", 1, 60, 10, "seconds", "10 seconds"),
                    ("Keep captions after speech", 0, 30, 1, "seconds", "1 second"),
                    ("Check-in interval", 1, 60, 5, "minutes", "5 minutes"),
                    ("Maximum spoken summary words", 1, 80, 80, "words", "80 words"),
                })
                {
                    var field = fields.Single(item => string.Equals(item.Label, name, StringComparison.Ordinal));
                    var card = field.GetLogicalAncestors().OfType<Border>().First(control => SettingsSearch.GetId(control).Length > 0);
                    browser.ShowFilter(SettingsSearch.GetId(card).Split(' ')[0]);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var input = field.FindControl<Slider>("SliderInput")!;
                    input.Minimum.Should().Be(minimum);
                    input.Maximum.Should().Be(maximum);
                    input.SmallChange.Should().Be(1);
                    input.LargeChange.Should().Be(1);
                    input.TickFrequency.Should().Be(1);
                    input.IsSnapToTickEnabled.Should().BeTrue();
                    input.Value.Should().Be(initial, name);
                    field.Unit.Should().Be(unit);
                    AutomationProperties.GetName(input).Should().NotBeNullOrWhiteSpace();
                    field.FindControl<TextBlock>("ValueLabel")!.Text.Should().Be(valueLabel);
                }
                browser.ShowFilter("settings.speech-audio.output.summary-words");
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var words = fields.Single(item => string.Equals(item.Unit, "words", StringComparison.Ordinal)).FindControl<Slider>("SliderInput")!;
                words.Focus();
                window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                fixture.Main.SelectedSummaryWords.Should().Be(80);
                window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                fixture.Main.SelectedSummaryWords.Should().Be(79);
                await fixture.Main.ResetSummaryWordsCommand.ExecuteAsync();
                words.Value.Should().Be(80);
                window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                fixture.Main.SelectedSummaryWords.Should().Be(80, "a refreshed saved value is not a new edit");
                fixture.Voice.StartCalls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(AppearanceOption.ReaderTextScale, 100, 125, "%", false)]
    [InlineData(AppearanceOption.PresenceTimeout, 10, 17, " seconds", false)]
    [InlineData(AppearanceOption.ReaderTextScale, 100, 125, "%", true)]
    public Task Released_appearance_slider_keeps_its_preview_until_the_save_is_resolved(
        AppearanceOption option, int original, int chosen, string suffix, bool fail) => HeadlessSession.RunAsync(async () =>
    {
        var token = TestContext.Current.CancellationToken;
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writes = new List<int>();
        await using var fixture = new NativeUxFixtureSession(Path.GetFullPath("."), appearanceStoreFactory: paths =>
            new DelayedAppearanceStore(new LocalPreferenceStore(paths), contents =>
            {
                writes.Add(int.Parse(contents, CultureInfo.InvariantCulture));
                entered.TrySetResult();
                release.Wait(token);
                if (fail) { throw new IOException("Simulated preference write failure."); }
            }));
        await fixture.InitializeAsync();
        var main = fixture.Main;
        var window = new SettingsWindow(main);
        window.Show();
        try
        {
            var id = AppearanceOptionRegistry.Get(option).Id;
            window.ShowFilter(id);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var card = window.View.GetLogicalDescendants().OfType<Border>().Single(control =>
                string.Equals(SettingsSearch.GetId(control), id, StringComparison.Ordinal));
            var field = card.GetLogicalDescendants().OfType<SettingsSlider>().Single();
            var slider = field.FindControl<Slider>("SliderInput")!;
            var label = field.FindControl<TextBlock>("ValueLabel")!;
            var track = slider.GetVisualDescendants().OfType<Track>().Single();
            var thumb = slider.GetVisualDescendants().OfType<Thumb>().Single();
            var start = ThumbPoint(slider, window);
            var step = (track.Bounds.Width - thumb.Bounds.Width) / (slider.Maximum - slider.Minimum);
            var end = start + new Vector((chosen - original) * step, 0);
            var values = new List<double>();
            var labels = new List<string?>();
            slider.PropertyChanged += (_, args) => { if (args.Property == Slider.ValueProperty) { values.Add(slider.Value); } };
            label.PropertyChanged += (_, args) => { if (args.Property == TextBlock.TextProperty) { labels.Add(label.Text); } };
            int Confirmed() => option == AppearanceOption.ReaderTextScale ? main.ReaderTextScalePercent : main.PresenceTimeoutSeconds;

            slider.Value.Should().Be(original);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            slider.Value.Should().Be(chosen);
            main.AppearanceUpdate.IsCompleted.Should().BeTrue("dragging only previews");
            window.MouseUp(end, MouseButton.Left);
            (await Task.WhenAny(entered.Task, main.AppearanceUpdate).WaitAsync(token)).Should().BeSameAs(entered.Task);
            Dispatcher.UIThread.RunJobs();
            Confirmed().Should().Be(original);
            slider.Value.Should().Be(chosen);
            label.Text.Should().Be($"{chosen}{suffix}");
            var expected = new List<int> { chosen };
            var expectedWrites = new List<int> { chosen };
            if (option == AppearanceOption.PresenceTimeout)
            {
                slider.Focus();
                for (var i = 1; i <= 2; i++)
                {
                    window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                    window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                    expected.Add(chosen + i);
                }
                expectedWrites.Add(expected[^1]);
                Confirmed().Should().Be(original);
            }
            release.Set();
            await main.AppearanceUpdate.WaitAsync(token);
            Dispatcher.UIThread.RunJobs();
            if (fail) { expected.Add(original); }
            values.Should().Equal(expected.Select(value => (double)value));
            labels.Should().Equal(expected.Select(value => $"{value}{suffix}"));
            writes.Should().Equal(expectedWrites);
            Confirmed().Should().Be(expected[^1]);
            if (fail)
            {
                main.AppearanceSettingStatus.Should().Contain("couldn't be confirmed");
                return;
            }
            await (option == AppearanceOption.ReaderTextScale ? main.ResetReaderTextScaleCommand : main.ResetPresenceTimeoutCommand).ExecuteAsync();
            slider.Value.Should().Be(original);
            label.Text.Should().Be($"{original}{suffix}");
            writes.Should().Equal(expectedWrites.Append(original));
        }
        finally
        {
            release.Set();
            await main.AppearanceUpdate.WaitAsync(token);
            window.Close();
        }
    });

    private sealed class DelayedAppearanceStore(IPreferenceStore store, Action<string> beforeWrite) : IPreferenceStore
    {
        public string? ReadText(string fileName) => store.ReadText(fileName);
        public string[]? ReadLines(string fileName) => store.ReadLines(fileName);
        public void Delete(string fileName) => store.Delete(fileName);
        public void WriteLines(string fileName, IEnumerable<string> contents) => store.WriteLines(fileName, contents);
        public void WriteText(string fileName, string contents)
        {
            if (fileName is "reader-text-scale-percent.txt" or "presence-inactivity-timeout-seconds.txt") { beforeWrite(contents); }
            store.WriteText(fileName, contents);
        }
    }

    private static Point ThumbPoint(Slider slider, Window window)
    {
        var thumb = slider.GetVisualDescendants().OfType<Thumb>().Single();
        return thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
    }

    private static Window Show(Control content)
    {
        var window = new Window { Content = content, Width = 400, Height = 300 };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private sealed class Selection : ObservableObject
    {
        private int? value = 40;
        public List<int?> Writes { get; } = [];
        public bool Refuse { get; set; }
        public int? Value
        {
            get => value;
            set
            {
                Writes.Add(value);
                if (!Refuse) { this.value = value; }
                OnPropertyChanged();
            }
        }
        public void Refresh(int saved)
        {
            value = saved;
            OnPropertyChanged(nameof(Value));
        }
    }

    private sealed class Apply(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}
