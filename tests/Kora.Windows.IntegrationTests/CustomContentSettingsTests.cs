using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Definitions;
using Kora.Controls;
using Kora.Core.Customizations;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class CustomContentSettingsTests
{
    [Fact]
    public async Task Clicking_an_item_switch_turns_that_item_off_and_shows_the_saved_state()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var control = new ContentStub();
            f.Main.BindCustomContent(control);
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var tabs = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                control.Lists.Should().Be(0, "nothing is listed until the page is opened");
                tabs.SelectedItem = tabs.Items.OfType<SettingsPage>().Single(tab => tab.Header is "Custom content");
                await f.Main.CustomContentUpdate;
                window.UpdateLayout();
                control.Lists.Should().Be(1);
                var headers = window.GetVisualDescendants().OfType<Expander>().Where(group => group.Classes.Contains("content-group"))
                    .Select(group => group.GetVisualDescendants().OfType<TextBlock>().First().Text).ToArray();
                headers.Should().Equal("Built-in", "Kora", "User");
                var toggle = window.GetVisualDescendants().OfType<ToggleSwitch>().Single();
                toggle.IsChecked.Should().BeTrue();
                Avalonia.Automation.AutomationProperties.GetName(toggle).Should().Be("Use notes");
                toggle.BringIntoView();
                window.UpdateLayout();
                var point = toggle.TranslatePoint(new Point(toggle.Bounds.Width / 2, toggle.Bounds.Height / 2), window)
                    ?? throw new InvalidOperationException("The switch is not attached to its window.");

                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                await f.Main.CustomContentUpdate;
                window.UpdateLayout();

                control.Changes.Should().Equal(("skill.notes", true));
                window.GetVisualDescendants().OfType<ToggleSwitch>().Single().IsChecked.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    private sealed class ContentStub : ICustomContentControl
    {
        private readonly HashSet<string> disabled = new(StringComparer.Ordinal);
        internal List<(string Id, bool Disabled)> Changes { get; } = [];
        public event EventHandler? Changed;

        internal int Lists { get; private set; }

        public Task<IReadOnlyList<CustomizationSource>> List(Func<bool> eligible, CancellationToken token)
        {
            Lists++;
            return Task.FromResult<IReadOnlyList<CustomizationSource>>(
                [new("skill.notes", CustomizationKind.Skill, CustomizationScope.User, "notes", "C:\\content\\notes", "SKILL.md")]);
        }

        public bool IsDisabled(CustomizationSource source) => disabled.Contains(source.Id);

        public Task SetDisabled(CustomizationSource source, bool value, Func<bool> eligible, CancellationToken token)
        {
            Changes.Add((source.Id, value));
            if (value) { disabled.Add(source.Id); } else { disabled.Remove(source.Id); }
            Changed?.Invoke(this, EventArgs.Empty);
            return Task.CompletedTask;
        }
    }
}
