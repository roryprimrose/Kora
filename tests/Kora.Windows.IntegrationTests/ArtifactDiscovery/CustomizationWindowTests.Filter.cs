using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Voice;
using Kora.Core.Customizations;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed partial class CustomizationWindowTests
{
    [Fact]
    public Task FailedListStaysUnknownAcrossFiltersUntilAnExplicitRefreshAndDoesNotShowUnrelatedDictation() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var service = f.Main.BindComposerDictation(NullLogger<ComposerDictationService>.Instance);
            await using var host = OwnedHost.Create(f, service);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<CustomizationWindow>((_, _) => host.OwnsHost = false);
            host.Controller.Open();
            await host.Controller.WaitForOperation();
            var window = host.Window!;
            window.FilterSummary.Text.Should().Contain("couldn't be loaded").And.Contain("Refresh");
            window.Status.Text.Should().BeNullOrEmpty("a failed read isn't an uncertain save");
            window.Editor.IsVisible.Should().BeFalse();
            window.Request.IsVisible.Should().BeFalse();
            service.Retire("Unrelated composer revocation");
            window.View.BodyDictation!.Controls.Children.OfType<TextBlock>().Single().Text.Should().BeNullOrEmpty();
            host.OwnsHost = true;
            window.Search.Text = "not in this list";
            window.FilterSummary.Text.Should().Contain("couldn't be loaded");
            window.GetLogicalDescendants().OfType<Expander>().Where(item => item.Classes.Contains("content-group"))
                .Should().BeEmpty();
            Click(window, "Refresh");
            await host.Controller.WaitForOperation();
            window.FilterSummary.Text.Should().BeEmpty();
            window.GetLogicalDescendants().OfType<TextBlock>()
                .Should().Contain(block => block.Text != null && block.Text.Contains("Nothing of this type matches", StringComparison.Ordinal));
            window.ClearFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.GetLogicalDescendants().OfType<TextBlock>()
                .Should().NotContain(block => block.Text != null && block.Text.Contains("Nothing of this type matches", StringComparison.Ordinal));
            window.Editor.IsVisible.Should().BeFalse();
            service.IsActive.Should().BeFalse();
        });

    [Fact]
    public Task EmptyCategoryOffersAddRatherThanClearEvenWithAFilter() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main);
            try
            {
                window.Show();
                window.FilterSummary.Text.Should().Contain("hasn't loaded").And.Contain("Refresh");
                window.Kind = CustomizationKind.Agent;
                window.Search.Focus().Should().BeTrue();
                window.SetVoiceCaptureAvailable(false);
                window.PushToTalkButton.IsEffectivelyVisible.Should().BeFalse();
                window.Search.Text = "test";
                window.ShowSources([], _ => false, _ => false, _ => { }, (_, _) => { });
                window.FilterSummary.Text.Should().BeEmpty();
                window.GetLogicalDescendants().OfType<TextBlock>().Should().NotContain(block =>
                    block.Text != null && block.Text.Contains("matches your search", StringComparison.Ordinal),
                    "an empty type has nothing to clear; its groups offer + instead");
                window.GetLogicalDescendants().OfType<TextBlock>().Where(block =>
                    block.Text?.Contains("Choose +", StringComparison.Ordinal) == true).Should().HaveCount(2, "Kora and User can be added to");
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task EditorVoiceControlsAndDictationWarningAreOnlyShownForEditableText() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            await host.Write(CustomizationKind.Instruction, "example", OwnedHost.Text(CustomizationKind.Instruction, "example", "Body"));
            await host.Run("instructions edit example");
            var window = host.Window!;
            var source = window.View.ShownSource!;
            var warning = window.View.BodyDictation!.Controls.Children.OfType<TextBlock>().Single();
            window.PushToTalkButton.IsEffectivelyVisible.Should().BeTrue();
            warning.IsEffectivelyVisible.Should().BeTrue();
            warning.Text.Should().Contain("Dictation isn't available").And.Contain("microphone is off");

            window.SetSource(source with { IsReadOnly = true }, false);
            window.SetVoiceCaptureAvailable(false);
            window.PushToTalkButton.IsEffectivelyVisible.Should().BeFalse();
            warning.IsEffectivelyVisible.Should().BeFalse();
            window.SetSource(source, false);
            warning.IsEffectivelyVisible.Should().BeTrue();
            window.SetSource(null, false);
            window.Search.Focus().Should().BeTrue();
            window.PushToTalkButton.IsEffectivelyVisible.Should().BeFalse();
            warning.IsEffectivelyVisible.Should().BeFalse();
        });

    [Theory]
    [InlineData(900)]
    [InlineData(1240)]
    public Task OverflowingListKeepsEverySwitchClearOfTheScrollBar(int width) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = width, Height = 600, Kind = CustomizationKind.Skill };
            try
            {
                window.Show();
                var sources = Enumerable.Range(0, 30).Select(index => new CustomizationSource("skill-" + index, CustomizationKind.Skill,
                    CustomizationScope.User, "skill-" + index, @"C:\Profiles\skills\skill-" + index, "SKILL.md")).ToArray();
                var changes = new List<bool>();
                window.ShowSources(sources, source => source == sources[1], _ => false, _ => { }, (_, enabled) => changes.Add(enabled));
                window.UpdateLayout();
                var switches = window.GetVisualDescendants().OfType<ToggleSwitch>().ToArray();
                switches.Should().HaveCount(30);
                var viewer = switches[0].FindAncestorOfType<ScrollViewer>()!;
                var bar = viewer.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
                    .Single(item => item.Orientation == Avalonia.Layout.Orientation.Vertical);
                bar.IsEffectivelyVisible.Should().BeTrue("thirty rows overflow the window");
                var barLeft = bar.TranslatePoint(default, window)!.Value.X;
                var adds = viewer.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("content-group-add")).ToArray();
                adds.Should().HaveCount(2);
                foreach (var control in switches.Cast<Control>().Concat(adds))
                {
                    var right = control.TranslatePoint(new(control.Bounds.Width, 0), window)!.Value.X;
                    (barLeft - right).Should().BeApproximately(12, 0.5);
                    control.Bounds.Width.Should().Be(40);
                }
                foreach (var use in switches)
                {
                    use.Bounds.Height.Should().BeGreaterThanOrEqualTo(32);
                    use.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(text => text.IsEffectivelyVisible);
                    var track = use.GetVisualDescendants().OfType<Border>().First(border => border.IsEffectivelyVisible);
                    track.Bounds.Size.Should().Be(new Size(32, 16));
                    track.TranslatePoint(default, use).Should().Be(new Point(4, 8));
                    var thumb = use.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>()
                        .Single(ellipse => ellipse.IsEffectivelyVisible && ellipse.Opacity > 0);
                    var centre = thumb.TranslatePoint(new(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), use);
                    centre.Should().Be(new Point(use.IsChecked == true ? 28 : 12, 16));
                }

                var first = switches[0];
                var peer = ControlAutomationPeer.CreatePeerForElement(first)!;
                peer.GetName().Should().Be("Use skill-0");
                var provider = peer.GetProvider<IToggleProvider>()!;
                provider.ToggleState.Should().Be(ToggleState.On);
                first.BringIntoView();
                window.UpdateLayout();
                using var frame = window.CaptureRenderedFrame();
                var point = first.TranslatePoint(new(20, 4), window)!.Value;
                var hit = window.InputHitTest(point) as Visual;
                (ReferenceEquals(hit, first) || hit?.GetVisualAncestors().Contains(first) == true)
                    .Should().BeTrue($"the padding at {point} must hit the switch, not {hit?.GetType().Name}");
                window.MouseMove(point);
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                provider.ToggleState.Should().Be(ToggleState.Off);
                first.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                provider.ToggleState.Should().Be(ToggleState.On);
                changes.Should().Equal(false, true);
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task SourceListUsesTheEditorWidthOnlyWhileNothingIsSelectedAndTheEditorSideIsEmpty() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = 1250, Height = 800, Kind = CustomizationKind.Instruction };
            try
            {
                window.Show();
                window.UpdateLayout();
                window.View.SourceList.Bounds.Width.Should().BeGreaterThan(900, "nothing is selected, so the list takes the editor's width");

                var source = new CustomizationSource("notes", CustomizationKind.Instruction, CustomizationScope.Kora, "notes",
                    @"C:\Definitions\notes", "notes.instructions.md");
                window.View.SetSource(source, false);
                window.UpdateLayout();
                window.View.SourceList.Bounds.Width.Should().BeLessThanOrEqualTo(380, "a selected item keeps the editor beside the list");
                window.Editor.Bounds.Width.Should().BeGreaterThan(500);

                window.View.SetSource(null, false);
                window.Status.Text = "Renamed to notes-2. Select it to keep editing.";
                window.UpdateLayout();
                window.View.SourceList.Bounds.Width.Should().BeLessThanOrEqualTo(380, "a status message keeps the editor side visible");
                window.Status.IsEffectivelyVisible.Should().BeTrue();

                window.Status.Text = string.Empty;
                window.UpdateLayout();
                window.View.SourceList.Bounds.Width.Should().BeGreaterThan(900);
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task UnusableItemsAreHiddenButSwitchedOffItemsStayListedWithTheirSwitch() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var sources = Enum.GetValues<CustomizationKind>().SelectMany(sourceKind => new[]
            {
                new CustomizationSource(sourceKind + "-on", sourceKind, CustomizationScope.User,
                    "Lookup on", @"C:\Profiles\on", "source.md"),
                new CustomizationSource(sourceKind + "-off", sourceKind, CustomizationScope.BuiltIn,
                    "Lookup off", @"C:\Definitions\off", "source.md", IsReadOnly: true),
                new CustomizationSource(sourceKind + "-unusable", sourceKind, CustomizationScope.Kora,
                    "Lookup unusable", @"C:\Profiles\unusable", "source.md",
                    UnavailableReason: "Kora can't use this file because its format isn't supported."),
            }).ToArray();
            var uses = new List<(CustomizationSource Source, bool Enabled)>();
            CustomizationWindow? window = null;
            void Render() => window!.ShowSources(sources, source => source.Id.EndsWith("-off", StringComparison.Ordinal), _ => false, _ => { },
                (source, enabled) => uses.Add((source, enabled)));
            window = new(action => { if (action is "Filter") { Render(); } }, f.Main);
            try
            {
                window.Show();
                window.Kind = CustomizationKind.Instruction;
                Render();
                Grid[] Items() => window.GetLogicalDescendants().OfType<Expander>()
                    .SelectMany(group => ((StackPanel)group.Content!).Children.OfType<Grid>()).ToArray();
                string[] Names() => Items().Select(item => ((StackPanel)item.Children.OfType<Button>()
                    .Single(button => button is not ToggleSwitch).Content!).Children.OfType<TextBlock>().First().Text!).ToArray();

                Names().Should().BeEquivalentTo("Lookup on", "Lookup off");
                Items().Select(item => item.Children.OfType<ToggleSwitch>().Single().IsChecked)
                    .Should().BeEquivalentTo(new bool?[] { true, false });
                var koraGroup = window.GetLogicalDescendants().OfType<Expander>()
                    .Single(group => AutomationProperties.GetName(group)?.StartsWith("Kora", StringComparison.Ordinal) == true);
                AutomationProperties.GetName(koraGroup).Should().Be("Kora (0)", "a location with only unusable files has nothing to list");
                ((StackPanel)koraGroup.Content!).Children.OfType<Grid>().Should().BeEmpty();
                window.Search.Text = "lookup";
                window.UpdateLayout();
                window.Kinds.GetVisualDescendants().OfType<Border>().Where(badge => badge.Classes.Contains("count-badge") && badge.IsVisible)
                    .Select(badge => ((TextBlock)badge.Child!).Text).Should().Equal(Enumerable.Repeat("2", 5),
                    "counts leave out items Kora can't use");

                var off = Items().Single(item => item.Children.OfType<ToggleSwitch>().Single().IsChecked == false)
                    .Children.OfType<ToggleSwitch>().Single();
                off.IsChecked = true;
                off.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                uses.Should().ContainSingle().Which.Enabled.Should().BeTrue();
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData(CustomizationKind.Instruction)]
    [InlineData(CustomizationKind.Skill)]
    [InlineData(CustomizationKind.Agent)]
    [InlineData(CustomizationKind.McpServer)]
    [InlineData(CustomizationKind.Prompt)]
    public Task ArtifactFilterUpdatesEveryCategoryFromDisplayedMetadataWithoutSelectionOrDraftChanges(CustomizationKind kind) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var sources = Enum.GetValues<CustomizationKind>().SelectMany(sourceKind =>
                Enum.GetValues<CustomizationScope>().SelectMany(scope => new[]
                {
                    new CustomizationSource(sourceKind + "-" + scope + "-lookup", sourceKind, scope,
                        "Lookup records", @"C:\Profiles\lookup", "source.md"),
                    new CustomizationSource(sourceKind + "-" + scope + "-archive", sourceKind, scope,
                        "Archive records", @"C:\Definitions\archive", "source.md"),
                })).ToArray();
            var selected = new List<CustomizationSource>();
            var actions = new List<string>();
            var uses = new List<(CustomizationSource Source, bool Enabled)>();
            CustomizationWindow? window = null;
            void Render() => window!.ShowSources(sources,
                source => source.Name.StartsWith("Archive", StringComparison.Ordinal),
                source => source.Name.StartsWith("Lookup", StringComparison.Ordinal), selected.Add,
                (source, enabled) => uses.Add((source, enabled)));
            window = new(action =>
            {
                actions.Add(action);
                if (action is "Filter") { Render(); }
            }, f.Main);
            try
            {
                window.Show();
                window.Kind = kind;
                Render();
                Grid[] Items() => window.GetLogicalDescendants().OfType<Expander>()
                    .SelectMany(group => ((StackPanel)group.Content!).Children.OfType<Grid>()).ToArray();
                Button[] Rows() => Items().Select(item => item.Children.OfType<Button>().Single(button => button is not ToggleSwitch)).ToArray();
                ToggleSwitch[] Switches() => Items().Select(item => item.Children.OfType<ToggleSwitch>().Single()).ToArray();
                string[] Names() => Rows().Select(row => ((StackPanel)row.Content!).Children
                    .OfType<TextBlock>().First().Text!).ToArray();
                void Expect(string? filter, int count)
                {
                    window.Search.Text = filter;
                    Rows().Should().HaveCount(count);
                    window.FilterSummary.Text.Should().BeEmpty("the groups' count pills replace the old summary line");
                }

                AutomationProperties.GetName(window.Search).Should().Be("Search customizations");
                window.View.IsNamePromptVisible.Should().BeFalse();
                Rows().Should().HaveCount(6);
                window.ClearFilter.IsEnabled.Should().BeFalse();
                window.GetLogicalDescendants().OfType<Expander>().Should().OnlyContain(group => group.Classes.Contains("content-group"),
                    "groups use the flat list style rather than bordered expanders");
                Rows().Should().OnlyContain(row => row.Classes.Contains("content-item"));
                Rows()[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var original = selected.Should().ContainSingle().Which;
                original.Kind.Should().Be(kind);
                window.Editor.Text = "Unsaved definition text";
                window.Request.Text = "Unsent authoring request";
                actions.Clear();

                Expect("look", 3);
                window.UpdateLayout();
                window.Kinds.GetVisualDescendants().OfType<Border>().Where(badge => badge.Classes.Contains("count-badge") && badge.IsVisible)
                    .Select(badge => ((TextBlock)badge.Child!).Text).Should().Equal(Enumerable.Repeat("3", 5),
                    "while searching, every type shows how many of its items match");
                Names().Should().OnlyContain(name => name == "Lookup records");
                Rows().Should().OnlyContain(row => ((StackPanel)row.Content!).Children.OfType<TextBlock>()
                    .Any(text => text.Text!.StartsWith("Changed outside ", StringComparison.Ordinal)),
                    "an item whose content changed outside Kora says so in the list");
                Expect("  LOOKUP RECORDS  ", 3);
                Expect(@"c:\PROFILES", 3);
                Expect("Built-IN", 2);
                Expect("kora", 2);
                Expect("user", 2);
                Expect("DISABLED", 3);
                Names().Should().OnlyContain(name => name == "Archive records");
                Rows().Should().NotContain(row => ((StackPanel)row.Content!).Children.OfType<TextBlock>()
                    .Any(text => text.Text!.StartsWith("Changed outside ", StringComparison.Ordinal)));
                Switches().Should().OnlyContain(use => use.IsChecked == false, "a disabled item shows its switch off");
                AutomationProperties.GetName(Switches()[0]).Should().Be("Use Archive records");
                uses.Should().BeEmpty();
                Expect("no such artifact", 0);
                window.GetLogicalDescendants().OfType<Expander>().Select(AutomationProperties.GetName)
                    .Should().Equal(["Built-in (0)", "Kora (0)", "User (0)"], "every category stays listed with its count");
                var manage = window.GetLogicalDescendants().OfType<Button>().Single(button => button.Classes.Contains("content-group-manage"));
                AutomationProperties.GetName(manage).Should().Be(kind == CustomizationKind.McpServer ? "Manage configuration files" : "Manage folders");
                var adds = window.GetLogicalDescendants().OfType<Button>().Where(button => button.Classes.Contains("content-group-add")).ToArray();
                adds.Select(AutomationProperties.GetName).Should().Equal(kind == CustomizationKind.McpServer
                    ? ["Add to Kora"] : ["Add to Kora", "Add to User"]);
                adds[^1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var target = kind == CustomizationKind.McpServer ? "Kora" : "User";
                window.Scope.Should().Be(kind == CustomizationKind.McpServer ? CustomizationScope.Kora : CustomizationScope.User,
                    "+ chooses that category as the destination for a new item");
                window.View.IsNamePromptVisible.Should().BeTrue("+ asks for the new item's ID");
                window.View.NamePromptCaption.Should().StartWith("New ").And.EndWith(" in " + target);
                window.GetLogicalDescendants().OfType<TextBlock>().Where(block =>
                    block.Text?.Contains("Nothing of this type matches", StringComparison.Ordinal) == true)
                    .Should().ContainSingle().Which.Text.Should().Contain("X in the search box");
                window.ClearFilter.IsEnabled.Should().BeTrue();
                window.ClearFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.Search.Text.Should().BeEmpty();
                Rows().Should().HaveCount(6);
                window.FilterSummary.Text.Should().BeEmpty();
                window.ClearFilter.IsEnabled.Should().BeFalse();
                Expect(" \t ", 6);
                Expect(null, 6);
                actions.Should().OnlyContain(action => action == "Filter",
                    "typing must not select, read, save, enable or invoke an artifact");
                selected.Should().ContainSingle().Which.Should().BeSameAs(original);
                window.SelectedSource.Should().BeSameAs(original);
                window.Editor.Text.Should().Be("Unsaved definition text");
                window.Request.Text.Should().Be("Unsent authoring request");

                window.Search.Text = "archive";
                foreach (var next in Enum.GetValues<CustomizationKind>())
                {
                    window.Kind = next;
                    Names().Should().HaveCount(3).And.OnlyContain(name => name == "Archive records");
                    window.Search.Text.Should().Be("archive");
                    Rows()[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    selected[^1].Kind.Should().Be(next);
                }
                window.Search.Text = "lookup";
                Switches().Should().OnlyContain(use => use.IsChecked == true);
                Switches()[0].IsChecked = false;
                Switches()[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                uses.Should().ContainSingle().Which.Should().Be((sources.First(source => source.Kind == window.Kind
                    && source.Scope == CustomizationScope.BuiltIn && string.Equals(source.Name, "Lookup records", StringComparison.Ordinal)), false));
                selected[^1].Kind.Should().Be(Enum.GetValues<CustomizationKind>()[^1], "switching an item doesn't select it");
                window.ClearPrivateText();
                window.Search.Text.Should().BeEmpty();
                window.FilterSummary.Text.Should().BeEmpty();
                Rows().Should().BeEmpty();
            }
            finally { window.Close(); }
        });
}
