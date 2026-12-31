using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Infrastructure;
using Kora.Application.ViewModels;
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

    [Fact]
    public Task OverflowingListKeepsEverySwitchClearOfTheScrollBar() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = 900, Height = 500, Kind = CustomizationKind.Skill };
            try
            {
                window.Show();
                var sources = Enumerable.Range(0, 30).Select(index => new CustomizationSource("skill-" + index, CustomizationKind.Skill,
                    CustomizationScope.User, "skill-" + index, @"C:\Profiles\skills\skill-" + index, "SKILL.md")).ToArray();
                window.ShowSources(sources, _ => false, _ => false, _ => { }, (_, _) => { });
                window.UpdateLayout();
                var switches = window.GetVisualDescendants().OfType<ToggleSwitch>().ToArray();
                switches.Should().HaveCount(30);
                var viewer = switches[0].FindAncestorOfType<ScrollViewer>()!;
                var bar = viewer.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>()
                    .Single(item => item.Orientation == Avalonia.Layout.Orientation.Vertical);
                bar.IsEffectivelyVisible.Should().BeTrue("thirty rows overflow a 500 pixel window");
                var barLeft = Avalonia.VisualExtensions.TranslatePoint(bar, default, window)!.Value.X;
                foreach (var use in switches)
                {
                    var right = Avalonia.VisualExtensions.TranslatePoint(use, new(use.Bounds.Width, 0), window)!.Value.X;
                    right.Should().BeLessThanOrEqualTo(barLeft + 0.5, "the scroll bar mustn't cover a switch or its On/Off label");
                }
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task NarrowLocationsKeepEachPathOnOneLineWithTheFullPathAndMatchingActions() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = 900, Kind = CustomizationKind.Agent };
            try
            {
                window.Show();
                // A selected item keeps the editor beside the list, the narrowest Locations layout.
                window.View.SetSource(new CustomizationSource("helper", CustomizationKind.Agent, CustomizationScope.Kora, "helper",
                    @"C:\Definitions\helper", "helper.agent.md"), false);
                window.UpdateLayout();
                window.GetVisualDescendants().OfType<Button>().Single(button => button.IsEffectivelyVisible
                    && string.Equals(AutomationProperties.GetName(button), "Back to the customization list", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                window.View.Locations.IsEffectivelyVisible.Should().BeTrue("← List brings the list back beside the item");
                const string prefix = @"C:\Profiles\Shared\Documents\Customizations\VeryLongDirectoryNameWithoutSpaces\";
                static AsyncCommand Command() => new(() => Task.CompletedTask, exception => Assert.Fail(exception.Message));
                ArtifactSourceRow[] rows = [new(prefix + "first", Command(), Command()), new(prefix + "second", Command(), Command())];
                var list = window.View.Locations.GetLogicalDescendants().OfType<ItemsControl>().Single();
                list.ItemsSource = rows;
                window.UpdateLayout();
                foreach (var row in rows)
                {
                    var controls = list.GetVisualDescendants().OfType<Control>().Where(control => ReferenceEquals(control.DataContext, row));
                    var path = controls.OfType<TextBlock>().Single(block => string.Equals(block.Text, row.Path, StringComparison.Ordinal));
                    path.Bounds.Width.Should().BePositive().And.BeLessThan(400);
                    path.TextLayout.TextLines.Should().ContainSingle("a location never wraps onto more lines");
                    path.TextLayout.TextLines[0].HasCollapsed.Should().BeTrue("a path wider than the list is shortened");
                    path.TextLayout.Width.Should().BeLessThanOrEqualTo(path.Bounds.Width + 0.5);
                    ToolTip.GetTip(path).Should().Be(row.Path);
                    ControlAutomationPeer.CreatePeerForElement(path)!.GetName().Should().Be(row.Path);
                    var actions = controls.OfType<Button>().ToArray();
                    actions.Single(button => string.Equals(AutomationProperties.GetName(button), "Change " + row.Path, StringComparison.Ordinal))
                        .Command.Should().BeSameAs(row.EditCommand);
                    actions.Single(button => string.Equals(AutomationProperties.GetName(button), "Remove " + row.Path, StringComparison.Ordinal))
                        .Command.Should().BeSameAs(row.RemoveCommand);
                }
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task LocationsUseTheEditorWidthOnlyWhileNothingIsSelectedAndTheEditorSideIsEmpty() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = 1250, Height = 800, Kind = CustomizationKind.Instruction };
            try
            {
                window.Show();
                static AsyncCommand Command() => new(() => Task.CompletedTask, exception => Assert.Fail(exception.Message));
                var row = new ArtifactSourceRow(@"C:\Users\person\AppData\Roaming\Code - Insiders\User\prompts", Command(), Command());
                var list = window.View.Locations.GetLogicalDescendants().OfType<ItemsControl>().Single();
                list.ItemsSource = new[] { row };
                window.UpdateLayout();
                var path = list.GetVisualDescendants().OfType<TextBlock>().Single(block => string.Equals(block.Text, row.Path, StringComparison.Ordinal));
                window.View.Locations.Bounds.Width.Should().BeGreaterThan(900, "nothing is selected, so Locations takes the editor's width");
                path.TextLayout.TextLines.Should().ContainSingle();
                path.TextLayout.TextLines[0].HasCollapsed.Should().BeFalse("the full path fits on one line");

                var source = new CustomizationSource("notes", CustomizationKind.Instruction, CustomizationScope.Kora, "notes",
                    @"C:\Definitions\notes", "notes.instructions.md");
                window.View.SetSource(source, false);
                window.UpdateLayout();
                window.View.Locations.Bounds.Width.Should().BeLessThanOrEqualTo(380, "a selected item keeps the editor beside the list");
                window.Editor.Bounds.Width.Should().BeGreaterThan(500);

                window.View.SetSource(null, false);
                window.Status.Text = "Renamed to notes-2. Select it to keep editing.";
                window.UpdateLayout();
                window.View.Locations.Bounds.Width.Should().BeLessThanOrEqualTo(380, "a status message keeps the editor side visible");
                window.Status.IsEffectivelyVisible.Should().BeTrue();

                window.Status.Text = string.Empty;
                window.UpdateLayout();
                window.View.Locations.Bounds.Width.Should().BeGreaterThan(900);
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
                    .Should().Equal(["Built-in (0)", "Kora (0)", "User (0)", "Other (0)"], "every category stays listed with its count");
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
