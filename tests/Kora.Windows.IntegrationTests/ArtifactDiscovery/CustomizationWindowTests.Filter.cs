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
            window.FilterSummary.Text.Should().Be("0 of 1 artifacts");
            window.ClearFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.FilterSummary.Text.Should().Be("1 of 1 artifacts");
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
                window.FilterSummary.Text.Should().Contain("Add").And.NotContain("0 of 0");
                window.GetLogicalDescendants().OfType<TextBlock>().Where(block =>
                    block.Text?.Contains("No artifacts", StringComparison.Ordinal) == true)
                    .Should().ContainSingle().Which.Text.Should().Contain("Add").And.NotContain("Clear");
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
    public Task NarrowLocationsShowDistinctFullPathsAndKeepTheMatchingActions() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var window = new CustomizationWindow(_ => { }, f.Main) { Width = 900, Kind = CustomizationKind.Agent };
            try
            {
                window.Show();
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
                    path.Bounds.Width.Should().BePositive().And.BeLessThan(380);
                    path.TextLayout.TextLines.Count.Should().BeGreaterThan(1);
                    path.TextLayout.Width.Should().BeLessThanOrEqualTo(path.Bounds.Width + 0.5);
                    path.TextLayout.Height.Should().BeLessThanOrEqualTo(path.Bounds.Height + 0.5);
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
                    window.FilterSummary.Text.Should().Be(count + " of 6 artifacts");
                }

                AutomationProperties.GetName(window.Search).Should().Contain("Filter artifacts");
                AutomationProperties.GetLabeledBy(window.Search).Should().BeOfType<TextBlock>()
                    .Which.Text.Should().Be("Filter artifacts");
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
                window.GetLogicalDescendants().OfType<Expander>().Should().BeEmpty();
                window.GetLogicalDescendants().OfType<TextBlock>().Where(block =>
                    block.Text?.Contains("No artifacts", StringComparison.Ordinal) == true)
                    .Should().ContainSingle().Which.Text.Should().Contain("match this filter").And.Contain("Clear");
                window.ClearFilter.IsEnabled.Should().BeTrue();
                window.ClearFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.Search.Text.Should().BeEmpty();
                Rows().Should().HaveCount(6);
                window.FilterSummary.Text.Should().Be("6 of 6 artifacts");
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
