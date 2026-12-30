using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Controls;
using Kora.Core.Configuration.RegisteredSettings;
using Kora.Core.Conversation;
using Kora.NativeUxFixture;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SettingsBrowserTests
{
    private static readonly string[] ExactQueries = ["test.option", "TEST.OPTION", "Specific setting"];
    private static readonly string[] CaptionIds =
    [
        "settings.responses.presentation.speech-text",
        "settings.responses.presentation.speech-text-placement",
        "settings.responses.presentation.speech-text-dismissal-delay",
        "settings.responses.presentation.speech-text-screen",
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InlineClearRestoresFilteredSettingsAndKeepsSearchFocusAndSelectedSection(bool keyboard)
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var browser = PointerBrowser();
            var window = new Window { Width = 1000, Height = 600, Content = browser };
            try
            {
                browser.Initialize();
                window.Show();
                window.UpdateLayout();
                var search = browser.SearchField;
                var clear = search.InnerRightContent.Should().BeOfType<Button>().Which;
                ControlAutomationPeer.CreatePeerForElement(clear)!.GetName().Should().Be("Clear settings search");
                clear.IsVisible.Should().BeFalse();
                clear.IsEnabled.Should().BeFalse();
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var speech = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Speech & audio");

                search.Focus().Should().BeTrue();
                window.KeyTextInput("settings.speech-audio.input.microphone");
                Dispatcher.UIThread.RunJobs();
                browser.Filter.Should().Be("settings.speech-audio.input.microphone");
                browser.MatchCount.Should().Be(1);
                clear.IsEnabled.Should().BeTrue();

                ActivateClear();

                browser.MatchCount.Should().Be(3);
                browser.SectionTree.SelectedItem.Should().BeSameAs(all);
                all.Items.Cast<TreeViewItem>().Should().OnlyContain(item => item.IsVisible);
                browser.IsSettingVisible("settings.appearance.theme.dark").Should().BeTrue();

                browser.SectionTree.SelectedItem = speech;
                window.KeyTextInput("microphone");
                Dispatcher.UIThread.RunJobs();
                browser.MatchCount.Should().Be(1);

                ActivateClear();

                browser.SectionTree.SelectedItem.Should().BeSameAs(speech);
                browser.MatchCount.Should().Be(2);
                browser.IsSettingVisible("settings.speech-audio.input.microphone").Should().BeTrue();
                browser.IsSettingVisible("settings.speech-audio.output.volume").Should().BeTrue();
                browser.IsSettingVisible("settings.appearance.theme.dark").Should().BeFalse();
                window.KeyTextInput("volume");
                Dispatcher.UIThread.RunJobs();
                browser.Filter.Should().Be("volume");
                browser.MatchCount.Should().Be(1);
                clear.IsEnabled.Should().BeTrue();

                void ActivateClear()
                {
                    if (keyboard)
                    {
                        clear.Focus().Should().BeTrue();
                        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    }
                    else { ClickControl(window, clear); }
                    Dispatcher.UIThread.RunJobs();
                    search.Text.Should().BeEmpty();
                    browser.Filter.Should().BeEmpty();
                    search.IsFocused.Should().BeTrue();
                    clear.IsEnabled.Should().BeFalse();
                }
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClickingSectionLabelOrTrailingRowExpandsAndFiltersWithoutChangingLeafSelection(bool trailingRow)
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var browser = PointerBrowser();
            var window = new Window { Width = 1000, Height = 600, Content = browser };
            try
            {
                browser.Initialize();
                window.Show();
                window.UpdateLayout();
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var speech = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Speech & audio");

                ClickSection(window, speech, trailingRow);

                speech.IsExpanded.Should().BeTrue();
                browser.SectionTree.SelectedItem.Should().BeSameAs(speech);
                browser.MatchCount.Should().Be(2);
                browser.IsSettingVisible("settings.speech-audio.input.microphone").Should().BeTrue();
                browser.IsSettingVisible("settings.speech-audio.output.volume").Should().BeTrue();
                browser.IsSettingVisible("settings.appearance.theme.dark").Should().BeFalse();

                var output = speech.Items.Cast<TreeViewItem>().Single(item => item.Header is "Output");
                ClickSection(window, output, trailingRow);
                browser.SectionTree.SelectedItem.Should().BeSameAs(output);
                browser.MatchCount.Should().Be(1);
                browser.IsSettingVisible("settings.speech-audio.output.volume").Should().BeTrue();
                browser.IsSettingVisible("settings.speech-audio.input.microphone").Should().BeFalse();
                output.IsExpanded.Should().BeFalse("a leaf has nothing to expand");
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task FilteredModelsAllowsClicksBetweenServicesAndBackToTheFilteredOverview()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Environment.CurrentDirectory, silentCaption: true);
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var models = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Models");
                var copilot = models.Items.Cast<TreeViewItem>().Single(item => item.Header is "GitHub Copilot");
                var claude = models.Items.Cast<TreeViewItem>().Single(item => item.Header is "Claude");
                var details = window.FindControl<StackPanel>("CopilotDetails")!;
                browser.ShowFilter("settings.providers");
                Dispatcher.UIThread.RunJobs();
                browser.SectionTree.SelectedItem.Should().BeSameAs(models);
                var overviewCount = browser.MatchCount;
                ClickSection(window, models, trailingRow: false);
                ClickSection(window, copilot, trailingRow: false);
                Dispatcher.UIThread.RunJobs();

                browser.SectionTree.SelectedItem.Should().BeSameAs(copilot);
                browser.Filter.Should().Be("settings.providers");
                browser.MatchCount.Should().Be(1);
                details.IsEffectivelyVisible.Should().BeTrue();
                browser.IsSettingVisible("settings.providers.profile").Should().BeFalse();
                claude.IsEffectivelyVisible.Should().BeTrue();

                ClickSection(window, claude, trailingRow: true);
                browser.SectionTree.SelectedItem.Should().BeSameAs(claude);
                window.FindControl<StackPanel>("ClaudeDetails")!.IsEffectivelyVisible.Should().BeTrue();
                browser.IsSettingVisible("settings.models.claude-reply-size").Should().BeFalse();
                details.IsEffectivelyVisible.Should().BeFalse();

                ClickSection(window, models, trailingRow: false);
                browser.MatchCount.Should().Be(overviewCount);
                browser.IsSettingVisible("settings.providers.profile").Should().BeTrue();
                ClickSection(window, all, trailingRow: false);
                browser.SectionTree.SelectedItem.Should().BeSameAs(all);
                browser.Filter.Should().Be("settings.providers");
                browser.MatchCount.Should().Be(overviewCount);
                all.Items.Cast<TreeViewItem>().Where(item => item.IsVisible).Should().Equal(models);

                browser.ShowFilter("settings.models.github-copilot");
                browser.SectionTree.SelectedItem.Should().BeSameAs(copilot);
                ClickSection(window, models, trailingRow: false);
                browser.SectionTree.SelectedItem.Should().BeSameAs(models);
                browser.MatchCount.Should().Be(1);
                details.IsEffectivelyVisible.Should().BeTrue();
                claude.IsVisible.Should().BeFalse();
                browser.ShowFilter("settings.models.github-copilot");
                browser.SectionTree.SelectedItem.Should().BeSameAs(copilot);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task KeyboardNavigationUnderExactSearchSurvivesValueUpdatesAndClearing()
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var browser = PointerBrowser();
            var window = new Window { Width = 1000, Height = 600, Content = browser };
            try
            {
                browser.Initialize();
                window.Show();
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var speech = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Speech & audio");
                speech.IsExpanded = true;
                var input = speech.Items.Cast<TreeViewItem>().Single(item => item.Header is "Input");
                var microphone = browser.GetVisualDescendants().OfType<Border>()
                    .Single(control => SettingsSearch.GetId(control) is "settings.speech-audio.input.microphone");
                browser.ShowFilter("settings.speech-audio.input.microphone");
                Dispatcher.UIThread.RunJobs();
                all.Focus().Should().BeTrue();
                MoveDown();
                browser.SectionTree.SelectedItem.Should().BeSameAs(speech);
                browser.MatchCount.Should().Be(1);
                MoveDown();
                browser.SectionTree.SelectedItem.Should().BeSameAs(input);

                SettingsSearch.SetValue(microphone, "Studio microphone");
                browser.SectionTree.SelectedItem.Should().BeSameAs(input);
                browser.Filter.Should().Be("settings.speech-audio.input.microphone");
                browser.MatchCount.Should().Be(1);
                ClickControl(window, browser.SearchField.InnerRightContent.Should().BeOfType<Button>().Which);
                Dispatcher.UIThread.RunJobs();
                browser.Filter.Should().BeEmpty();
                browser.SectionTree.SelectedItem.Should().BeSameAs(input);
                browser.MatchCount.Should().Be(1);

                browser.ShowFilter("Studio");
                ClickSection(window, input, trailingRow: false);
                SettingsSearch.SetValue(microphone, "Desk microphone");
                browser.MatchCount.Should().Be(0);
                ClickSection(window, all, trailingRow: false);
                browser.Filter.Should().Be("Studio");
                browser.MatchCount.Should().Be(0);
                SettingsSearch.SetValue(microphone, "Studio microphone");
                browser.MatchCount.Should().Be(1);
                speech.IsVisible.Should().BeTrue();

                void MoveDown()
                {
                    window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                    window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                    Dispatcher.UIThread.RunJobs();
                }
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task ClickingAlreadySelectedCollapsedSectionExpandsAndDoubleClickNeverCollapses()
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var browser = PointerBrowser();
            var window = new Window { Width = 1000, Height = 600, Content = browser };
            try
            {
                browser.Initialize();
                window.Show();
                window.UpdateLayout();
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var speech = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Speech & audio");
                browser.SectionTree.SelectedItem = speech;
                speech.IsExpanded.Should().BeFalse();
                var selectionChanges = 0;
                browser.SelectionChanged += (_, _) => selectionChanges++;
                var doubleTaps = 0;
                browser.SectionTree.AddHandler(InputElement.DoubleTappedEvent, (_, _) => doubleTaps++,
                    RoutingStrategies.Bubble, handledEventsToo: true);
                var collapses = 0;
                speech.Collapsed += (_, args) =>
                {
                    if (ReferenceEquals(args.Source, speech)) { collapses++; }
                };

                ClickSection(window, speech, trailingRow: false);
                speech.IsExpanded.Should().BeTrue();
                ClickSection(window, speech, trailingRow: false);

                speech.IsExpanded.Should().BeTrue();
                doubleTaps.Should().Be(1, "the native pointer sequence must exercise the header double-tap route");
                collapses.Should().Be(0, "double-clicking must not even briefly collapse the section");
                selectionChanges.Should().Be(0, "expansion must not depend on a selection change");
                browser.SectionTree.SelectedItem.Should().BeSameAs(speech);
                browser.MatchCount.Should().Be(2);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task SectionArrowStillTogglesWithoutRowExpansionOrSelection()
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var browser = PointerBrowser();
            var window = new Window { Width = 1000, Height = 600, Content = browser };
            try
            {
                browser.Initialize();
                window.Show();
                window.UpdateLayout();
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var speech = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Speech & audio");
                var arrow = SectionPart(speech, "PART_ExpandCollapseChevron");
                ClickControl(window, arrow);
                speech.IsExpanded.Should().BeTrue();
                browser.SectionTree.SelectedItem.Should().BeSameAs(all);
                browser.MatchCount.Should().Be(3);

                ClickControl(window, arrow);
                speech.IsExpanded.Should().BeFalse();
                browser.SectionTree.SelectedItem.Should().BeSameAs(all);
                browser.MatchCount.Should().Be(3);

                ClickSection(window, speech, trailingRow: false);
                speech.IsExpanded.Should().BeTrue();
                browser.SectionTree.SelectedItem.Should().BeSameAs(speech);
                ClickControl(window, arrow);
                speech.IsExpanded.Should().BeFalse();
                browser.SectionTree.SelectedItem.Should().BeSameAs(speech);
                browser.MatchCount.Should().Be(2);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task LeadingNamespacesSelectTheirTreeNodeAndExcludeIncidentalWordsAndSegmentPrefixes()
    {
        await HeadlessSession.RunAsync(() =>
        {
            static Border Setting(string id, string group, string title)
            {
                var control = new Border { Child = new TextBlock { Text = title, Classes = { "settings-title" } } };
                SettingsSearch.SetId(control, id);
                SettingsSearch.SetGroup(control, group);
                return control;
            }
            var show = Setting("settings.appearance.presence.show", "Presence", "Show presence");
            var size = Setting("settings.appearance.presence.size", "Presence", "Presence size");
            var theme = Setting("settings.appearance.theme-and-reading.theme", "Theme and reading", "Theme");
            var other = Setting("settings.responses.output.mode", "Output", "settings.appearance.presence");
            var prefix = Setting("settings.appearance.presence-extra.show", "Presence extra", "Other presence");
            using var browser = new SettingsBrowser
            {
                Items =
                {
                    new SettingsPage { Header = "Appearance", Content = new StackPanel { Children = { show, size, theme, prefix } } },
                    new SettingsPage { Header = "Responses", Content = other },
                },
            };
            browser.Initialize();
            browser.SelectedItem = browser.Items[1];
            browser.ShowFilter("settings.appearance");
            browser.MatchCount.Should().Be(4);
            ((TreeViewItem)browser.SectionTree.SelectedItem!).Header.Should().Be("Appearance");
            browser.ShowFilter(" SETTINGS.APPEARANCE.PRESENCE ");
            browser.MatchCount.Should().Be(2);
            ((TreeViewItem)browser.SectionTree.SelectedItem!).Header.Should().Be("Presence");
            browser.IsSettingVisible("settings.responses.output.mode").Should().BeFalse();
            browser.IsSettingVisible("settings.appearance.presence-extra.show").Should().BeFalse();
            browser.ShowFilter("settings.appearance.presence.show");
            browser.MatchCount.Should().Be(1);
            browser.ExactSettingId.Should().Be("settings.appearance.presence.show");
            browser.ShowFilter("appearance.presence.show");
            browser.MatchCount.Should().Be(0, "old full IDs are not compatibility aliases or keyword searches");
            browser.ShowFilter("settings.appearance.pres");
            browser.MatchCount.Should().Be(0, "partial segments are not namespace paths");
            browser.ShowFilter("appearance.presence");
            browser.MatchCount.Should().Be(0, "dotted namespace paths require the settings prefix");
            browser.ShowFilter("appearance");
            browser.MatchCount.Should().Be(4, "plain page names still select their section");
            browser.ShowFilter("settings");
            browser.MatchCount.Should().Be(5);
        });
    }

    [Fact]
    public async Task PageOnlyNamespaceOpensStatusPages()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var status = new TextBlock { Text = "Ready" };
            SettingsSearch.SetId(status, "settings.readiness");
            var readiness = new SettingsPage { Header = "Readiness", ShowsSettingCount = false, Content = status };
            using var browser = new SettingsBrowser { Items = { readiness } };
            browser.Initialize();
            browser.ShowFilter("readiness");
            browser.SelectedItem.Should().BeSameAs(readiness);
            browser.IsSettingVisible("settings.readiness").Should().BeTrue();
            browser.ShowFilter("settings.readiness");
            browser.SelectedItem.Should().BeSameAs(readiness);
            browser.IsSettingVisible("settings.readiness").Should().BeTrue();
        });
    }

    [Fact]
    public async Task ExactIdsAndTitlesExcludeIncidentalDescriptionMatchesAndIdPrefixes()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var first = new Border { Child = new TextBlock { Text = "Specific setting", Classes = { "settings-title" } } };
            var other = new Border { Child = new TextBlock { Text = "Specific setting test.option", Classes = { "settings-description" } } };
            SettingsSearch.SetId(first, "test.option");
            SettingsSearch.SetId(other, "test.option-extra");
            using var browser = new SettingsBrowser
            {
                Items = { new SettingsPage { Header = "Test", Content = new StackPanel { Children = { first, other } } } },
            };
            browser.Initialize();
            foreach (var query in ExactQueries)
            {
                browser.ShowFilter(query);
                browser.MatchCount.Should().Be(1);
                browser.IsSettingVisible("test.option").Should().BeTrue();
                browser.IsSettingVisible("test.option-extra").Should().BeFalse();
            }
            browser.Filter = "specific";
            Dispatcher.UIThread.RunJobs();
            browser.MatchCount.Should().Be(2);
        });
    }

    [Theory]
    [InlineData("background")]
    [InlineData("search")]
    [InlineData("section")]
    public async Task AllSettingsRevealsLaterPagesProgressivelyUnlessNavigationNeedsThemNow(string reveal)
    {
        await HeadlessSession.RunAsync(() =>
        {
            static SettingsPage Page(string header, string id)
            {
                var editor = new Border { Child = new TextBlock { Text = header + " setting", Classes = { "settings-title" } } };
                SettingsSearch.SetId(editor, id);
                return new SettingsPage { Header = header, Content = editor };
            }
            var pages = new[] { Page("First", "test.first"), Page("Second", "test.second"), Page("Third", "test.third") };
            using var browser = new SettingsBrowser();
            foreach (var page in pages) { browser.Items.Add(page); }
            browser.Initialize();
            browser.IsSettingVisible("test.first").Should().BeTrue();
            browser.IsSettingVisible("test.third").Should().BeFalse("unrevealed settings fail closed");
            browser.MatchCount.Should().Be(3);
            switch (reveal)
            {
                case "background": Dispatcher.UIThread.RunJobs(); break;
                case "search": browser.ShowFilter("test"); break;
                default: browser.SelectedItem = pages[2]; break;
            }
            browser.IsFullyRevealed.Should().BeTrue();
            browser.IsSettingVisible("test.third").Should().BeTrue();
            if (reveal is "background") { pages.Should().OnlyContain(page => page.IsVisible); }
        });
    }

    [Fact]
    public async Task RowsRejectMultiplePublicIds()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var row = new Border();
            SettingsSearch.SetId(row, "test.first test.second");
            using var browser = new SettingsBrowser { Items = { new SettingsPage { Header = "Test", Content = row } } };
            FluentActions.Invoking(browser.Initialize).Should().Throw<InvalidOperationException>()
                .WithMessage("*exactly one setting ID*");
        });
    }

    [Fact]
    public async Task DuplicateIdsFailExplicitlyIgnoringCase()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var first = new Border();
            var second = new Border();
            SettingsSearch.SetId(first, "test.option");
            SettingsSearch.SetId(second, "TEST.OPTION");
            using var browser = new SettingsBrowser
            {
                Items = { new SettingsPage { Header = "Test", Content = new StackPanel { Children = { first, second } } } },
            };
            FluentActions.Invoking(browser.Initialize).Should().Throw<InvalidOperationException>();
        });
    }

    [Theory]
    [InlineData("SETTINGS.APPEARANCE.THEME-AND-READING.THEME", "settings.appearance.theme-and-reading.theme")]
    [InlineData("reading text size", "settings.appearance.theme-and-reading.reader-text-scale")]
    [InlineData("app text size", "settings.appearance.theme-and-reading.reader-text-scale")]
    [InlineData("stop the presence dots", "settings.appearance.theme-and-reading.reduced-motion")]
    [InlineData("settings.speech-audio.output.windows-rate", "settings.speech-audio.output.windows-rate")]
    public async Task SearchMatchesIdsTitlesAndDescriptionsAcrossPages(string query, string id)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                browser.SelectedItem.Should().BeNull();
                browser.MatchCount.Should().BeGreaterThan(50);
                browser.Filter = query;
                Dispatcher.UIThread.RunJobs();
                browser.IsSettingVisible(id).Should().BeTrue();
                browser.MatchCount.Should().Be(1);
                f.Main.IsVoiceEnabled.Should().BeFalse();
                f.Main.IsManualCallActive.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task FilterIsWiderThanItsPlaceholderNeedsAndCentresItVertically()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                window.UpdateLayout();
                var search = window.GetVisualDescendants().OfType<TextBox>()
                    .Single(box => string.Equals(box.Name, "SettingsFilter", StringComparison.Ordinal));
                var placeholder = search.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => string.Equals(text.Name, "PART_Placeholder", StringComparison.Ordinal));
                search.Bounds.Size.Should().Be(new Size(300, 26));

                var top = placeholder.TranslatePoint(default, search)!.Value.Y;
                var bottom = search.Bounds.Height - top - placeholder.Bounds.Height;
                top.Should().BeApproximately(bottom, 0.5);
                top.Should().BeGreaterThan(search.Padding.Top + search.BorderThickness.Top,
                    "the placeholder sits in the middle of the box, not against its top padding");

                var clear = search.InnerRightContent.Should().BeOfType<Button>().Which;
                search.Text = new string('w', 100);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var clearPosition = clear.TranslatePoint(default, search)!.Value;
                clearPosition.X.Should().BeGreaterThan(search.Bounds.Width / 2);
                (clearPosition.X + clear.Bounds.Width).Should().BeLessThanOrEqualTo(search.Bounds.Width - search.BorderThickness.Right);
                clearPosition.Y.Should().BeGreaterThanOrEqualTo(search.BorderThickness.Top);
                (clearPosition.Y + clear.Bounds.Height).Should().BeLessThanOrEqualTo(search.Bounds.Height - search.BorderThickness.Bottom);
                var viewport = search.GetVisualDescendants().OfType<ScrollViewer>()
                    .Single(viewer => ReferenceEquals(viewer.TemplatedParent, search));
                var viewportPosition = viewport.TranslatePoint(default, search)!.Value;
                (viewportPosition.X + viewport.Bounds.Width).Should().BeLessThanOrEqualTo(clearPosition.X,
                    "long search text scrolls before the inline clear button instead of underneath it");
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task EveryCardStartsItsControlsAndCogLevelWithTheTopOfItsDescription()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var cards = window.GetVisualDescendants().OfType<Border>()
                    .Where(border => border.Classes.Contains("settings-card") && border.IsEffectivelyVisible)
                    .Select(border => border.Child).OfType<Grid>()
                    .Where(grid => grid.ColumnDefinitions.Count > 1).ToArray();
                cards.Should().HaveCountGreaterThan(40);
                foreach (var grid in cards)
                {
                    grid.RowDefinitions.Should().HaveCount(2, "the title has its own row above the description and controls");
                    var description = grid.Children.Single(control => Grid.GetRow(control) == 1 && Grid.GetColumn(control) == 0
                        && control is StackPanel or TextBlock);
                    foreach (var control in grid.Children.Where(child => Grid.GetColumn(child) > 0 && child.IsVisible))
                    {
                        Grid.GetRow(control).Should().Be(1);
                        control.Bounds.Y.Should().Be(description.Bounds.Y, $"{control.GetType().Name} in a card starts at its description");
                    }
                }
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task HierarchyIntersectsSearchAndRetainsUnsavedValuesAndEditorInstances()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var name = window.FindControl<SettingsPage>("SpeechAudioTab");
                f.Main.AssistantNameInput = "Unsaved Vega";
                browser.Filter = "Unsaved Vega";
                Dispatcher.UIThread.RunJobs();
                browser.IsSettingVisible("settings.speech-audio.input.name").Should().BeTrue();
                browser.MatchCount.Should().Be(1);
                f.Main.AssistantNameInput = "Unsaved Orion";
                Dispatcher.UIThread.RunJobs();
                browser.MatchCount.Should().Be(0);

                browser.Filter = "speech";
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var appearance = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Appearance");
                var presence = appearance.Items.Cast<TreeViewItem>().Single(item => item.Header is "Presence");
                browser.SectionTree.SelectedItem = presence;
                Dispatcher.UIThread.RunJobs();
                browser.IsSettingVisible("settings.appearance.presence.speech-scaling").Should().BeTrue();
                browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeFalse();
                browser.IsSettingVisible("settings.appearance.theme-and-reading.theme").Should().BeFalse();
                browser.SectionTree.SelectedItem = all;
                browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeTrue();
                browser.Filter.Should().Be("speech");
                ClickControl(window, browser.SearchField.InnerRightContent.Should().BeOfType<Button>().Which);
                Dispatcher.UIThread.RunJobs();
                browser.MatchCount.Should().BeGreaterThan(50);
                window.FindControl<SettingsPage>("SpeechAudioTab").Should().BeSameAs(name);
                f.Main.AssistantNameInput.Should().Be("Unsaved Orion");
                f.Main.AssistantName.Should().NotBe("Unsaved Orion");
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task ConversationSendingMovesToSessionsWithoutChangingTheSavedPreferenceOrLegacyPaths()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await using var admission = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var preferences = new LocalPromptSubmissionPreferences(f);
            var original = PromptSubmissionDefaults.Default with { Send = PromptSubmissionMode.StopAndSend };
            preferences.Save(original);
            f.Main.BindPromptSubmissionConfiguration(new(preferences, admission, f.Audit));

            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            SettingsWindow? shown = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<SettingsWindow>((window, _) => shown = window);
            controller.Navigate(SettingsSection.SpeechAudio, static () => true);
            var window = shown ?? throw new InvalidOperationException("Native Settings did not open.");
            try
            {
                const string enterId = "settings.speech-audio.input.enter-submits";
                const string defaultsId = "settings.speech-audio.input.submission-defaults";
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var sessions = window.FindControl<SettingsPage>("SessionsTab")!;
                browser.IsSettingVisible(enterId).Should().BeFalse();
                browser.IsSettingVisible(defaultsId).Should().BeFalse();

                browser.SearchField.Text = "Speech & audio Enter";
                Dispatcher.UIThread.RunJobs();
                browser.IsSettingVisible(enterId).Should().BeFalse("keyword searches stay within the selected page");
                browser.ShowFilter("Speech & audio Enter");
                browser.IsSettingVisible(enterId).Should().BeTrue();
                browser.ShowFilter("Press Enter");
                browser.IsSettingVisible(enterId).Should().BeTrue();
                browser.ExactSettingId.Should().BeNull();
                browser.ShowFilter("Speech & audio queue");
                browser.IsSettingVisible(defaultsId).Should().BeTrue();

                browser.ShowFilter("settings.speech-audio.input");
                browser.IsSettingVisible(enterId).Should().BeTrue();
                browser.IsSettingVisible(defaultsId).Should().BeTrue();
                browser.IsSettingVisible("settings.speech-audio.input.device").Should().BeTrue();
                void ParentSearchIncludesSending(string parent)
                {
                    browser.ShowFilter(parent);
                    browser.IsSettingVisible(enterId).Should().BeTrue(parent);
                    browser.IsSettingVisible(defaultsId).Should().BeTrue(parent);
                    browser.IsSettingVisible("settings.speech-audio.input.device").Should().BeTrue(parent);
                    browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeTrue(parent);
                    browser.IsSettingVisible("settings.sessions.permissions.permission-default").Should().BeFalse(parent);
                }
                ParentSearchIncludesSending("settings.speech-audio");
                ParentSearchIncludesSending("speech-audio");
                browser.ShowFilter(enterId);
                browser.MatchCount.Should().Be(1);
                browser.RevealSetting(enterId);
                browser.SelectedItem.Should().BeSameAs(sessions);
                browser.ShowGroup(sessions, "Sending");
                browser.MatchCount.Should().Be(2);
                preferences.Load().Should().Be(original, "navigation never saves a preference");

                window.UpdateLayout();
                var toggle = window.FindControl<CheckBox>("EnterSubmitsToggle")!;
                toggle.IsChecked.Should().BeTrue();
                toggle.Focus().Should().BeTrue();
                var command = f.Main.DisableEnterSubmitsCommand;
                var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnCommandChanged(object? sender, EventArgs args)
                {
                    if (command.CanExecute(null)) { finished.TrySetResult(); }
                }
                command.CanExecuteChanged += OnCommandChanged;
                try
                {
                    window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    await finished.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
                }
                finally { command.CanExecuteChanged -= OnCommandChanged; }
                toggle.IsChecked.Should().BeFalse();
                new LocalPromptSubmissionPreferences(f).Load().Should().Be(original with { EnterSubmits = false });
                f.Voice.StartCalls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CaptionControlsShareOneStatusAndKeepTheirPreviousSearchPath(bool captionsAvailable)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var f = new NativeUxFixtureSession(Path.GetTempPath(), silentCaption: captionsAvailable);
            await f.InitializeAsync();
            if (captionsAvailable)
            {
                // Opening Settings also starts this discovery; await its admission before testing search.
                await f.Main.PrepareResponseChoicesCommand.ExecuteAsync();
                f.Main.SpeechTextChoices.Should().NotBeEmpty();
            }
            else
            {
                f.Main.CanChangeSpeechText.Should().BeFalse();
                f.Main.SpeechCaptionPlacement.Should().BeNull();
            }
            var status = f.Main.SpeechTextConfigurationStatus;
            if (captionsAvailable)
            {
                status.Should().BeEmpty();
            }
            else
            {
                status.Should().StartWith("Caption settings aren't available in this app instance, so captions remain off.");
            }
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var responses = window.FindControl<SettingsPage>("ResponsesTab")!;
                browser.ShowFilter("settings.responses.presentation");
                CaptionIds.Should().OnlyContain(id => browser.IsSettingVisible(id));

                browser.ShowGroup(responses, "Captions");
                browser.MatchCount.Should().Be(CaptionIds.Length);
                CaptionIds.Should().OnlyContain(id => browser.IsSettingVisible(id));
                AssertSingleCaptionStatus();

                browser.ShowFilter("settings.responses.presentation.speech-text-placement");
                browser.MatchCount.Should().Be(1);
                AssertSingleCaptionStatus();
                if (f.SilentSpeech is { } speech) { speech.AdmittedRequests.Should().Be(0); }
                f.Voice.StartCalls.Should().Be(0);

                void AssertSingleCaptionStatus()
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    f.Main.SpeechTextConfigurationStatus.Should().Be(status);
                    var captionStatus = window.GetVisualDescendants().OfType<NamedTextBlock>()
                        .Where(block => block.Parent is StackPanel panel
                            && panel.Children.OfType<TextBlock>().Any(header => string.Equals(header.Text, "Captions", StringComparison.Ordinal)))
                        .Should().ContainSingle().Which;
                    captionStatus.Text.Should().Be(status);
                    if (captionsAvailable)
                    {
                        captionStatus.IsEffectivelyVisible.Should().BeFalse();
                    }
                    else
                    {
                        window.GetVisualDescendants().OfType<TextBlock>()
                            .Where(block => block.IsEffectivelyVisible && string.Equals(block.Text, status, StringComparison.Ordinal))
                            .Should().ContainSingle().Which.Should().BeSameAs(captionStatus);
                    }
                }
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task HierarchyHidesEmptySearchCategoriesWithoutHidingOtherMatchingSections()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var appearance = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Appearance");
                var speech = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Speech & audio");
                appearance.IsExpanded = true;
                speech.IsExpanded = true;
                var presence = appearance.Items.Cast<TreeViewItem>().Single(item => item.Header is "Presence");
                var output = speech.Items.Cast<TreeViewItem>().Single(item => item.Header is "Output");
                speech.Items.Cast<TreeViewItem>().Any(item => item.Header is "Setup").Should().BeFalse();

                browser.Filter = "settings.speech-audio.output.windows-rate";
                Dispatcher.UIThread.RunJobs();
                browser.MatchCount.Should().Be(1);
                all.Items.Cast<TreeViewItem>().Where(item => item.IsEffectivelyVisible).Should().Equal(speech);
                speech.Items.Cast<TreeViewItem>().Where(item => item.IsEffectivelyVisible).Should().Equal(output);
                appearance.IsVisible.Should().BeFalse();

                browser.Filter = "speech";
                Dispatcher.UIThread.RunJobs();
                browser.SectionTree.SelectedItem = presence;
                Dispatcher.UIThread.RunJobs();
                browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeFalse();
                speech.IsEffectivelyVisible.Should().BeTrue("matching alternatives must remain available outside the selected section");
                output.IsEffectivelyVisible.Should().BeTrue();
                browser.SectionTree.SelectedItem = output;
                browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeTrue();
                presence.IsEffectivelyVisible.Should().BeTrue();
                browser.Filter.Should().Be("speech");

                browser.Filter = "no-matching-setting";
                Dispatcher.UIThread.RunJobs();
                browser.MatchCount.Should().Be(0);
                all.IsEffectivelyVisible.Should().BeTrue("All settings is the scope-recovery destination");
                all.Items.Cast<TreeViewItem>().Should().OnlyContain(item => !item.IsVisible);

                browser.Filter = string.Empty;
                Dispatcher.UIThread.RunJobs();
                all.Items.Cast<TreeViewItem>().Should().OnlyContain(item => item.IsVisible);
                speech.Items.Cast<TreeViewItem>().Should().OnlyContain(item => item.IsVisible);
                browser.SectionTree.SelectedItem.Should().BeSameAs(output);
                browser.SectionTree.SelectedItem = all;
                browser.MatchCount.Should().BeGreaterThan(50);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task HierarchyTracksDisplayedValueMatchesAndRestoresCategoriesAfterSearchClears()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var all = browser.SectionTree.Items.Cast<TreeViewItem>().Single();
                var speech = all.Items.Cast<TreeViewItem>().Single(item => item.Header is "Speech & audio");
                speech.IsExpanded = true;
                var input = speech.Items.Cast<TreeViewItem>().Single(item => item.Header is "Input");
                f.Main.AssistantNameInput = "Unsaved Vega";
                browser.ShowFilter("Unsaved Vega");
                Dispatcher.UIThread.RunJobs();
                all.Items.Cast<TreeViewItem>().Where(item => item.IsEffectivelyVisible).Should().Equal(speech);
                speech.Items.Cast<TreeViewItem>().Where(item => item.IsEffectivelyVisible).Should().Equal(input);

                f.Main.AssistantNameInput = "Unsaved Orion";
                Dispatcher.UIThread.RunJobs();
                browser.MatchCount.Should().Be(0);
                speech.IsVisible.Should().BeFalse();

                browser.Filter = string.Empty;
                Dispatcher.UIThread.RunJobs();
                all.Items.Cast<TreeViewItem>().Should().OnlyContain(item => item.IsVisible);
                speech.Items.Cast<TreeViewItem>().Should().OnlyContain(item => item.IsVisible);
                f.Main.AssistantNameInput.Should().Be("Unsaved Orion");
                f.Main.AssistantName.Should().NotBe("Unsaved Orion");
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task EverydaySearchTermsFindExistingSettingsWithoutChangingDraftsOrLeavingTheSelectedSection()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var saved = f.Main.SavedPlaybackVolume;
                f.Main.SelectedPlaybackVolume = 73;
                browser.SearchField.Text = "TALK  slower";
                Dispatcher.UIThread.RunJobs();
                browser.MatchCount.Should().Be(1);
                browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeTrue();

                browser.ShowFilter("speak");
                browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeTrue();
                browser.IsSettingVisible("settings.speech-audio.output.playback-volume").Should().BeTrue();
                browser.ShowFilter("speak quieter");
                browser.MatchCount.Should().Be(1);
                browser.IsSettingVisible("settings.speech-audio.output.playback-volume").Should().BeTrue();
                browser.ShowFilter("switch headphones");
                browser.IsSettingVisible("settings.speech-audio.output.device").Should().BeTrue();
                browser.ShowFilter("change mic");
                browser.IsSettingVisible("settings.speech-audio.input.device").Should().BeTrue();
                browser.ShowFilter("pin chat");
                browser.IsSettingVisible("settings.appearance.response-window.topmost").Should().BeTrue();

                browser.ShowFilter("settings.appearance");
                browser.SearchField.Text = "speak quieter";
                Dispatcher.UIThread.RunJobs();
                browser.MatchCount.Should().Be(0);
                browser.ShowFilter("speak quieter headphones");
                browser.MatchCount.Should().Be(0);
                f.Main.SelectedPlaybackVolume.Should().Be(73);
                f.Main.SavedPlaybackVolume.Should().Be(saved);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task NumericAndCompoundDisplayedDraftValuesAreSearchableWithoutSaving()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                var saved = f.Main.SavedPlaybackVolume;
                f.Main.SelectedPlaybackVolume = 73;
                browser.ShowFilter("73");
                browser.IsSettingVisible("settings.speech-audio.output.playback-volume").Should().BeTrue();
                f.Main.SavedPlaybackVolume.Should().Be(saved);
                var zone = f.Main.QuietHoursZones[^1];
                f.Main.QuietHoursZone = zone;
                browser.ShowFilter(zone);
                browser.IsSettingVisible("settings.speech-audio.quiet-hours.quiet-hours").Should().BeTrue();
                browser.ShowFilter("no-matching-setting");
                browser.MatchCount.Should().Be(0);
                browser.ShowFilter("73");
                f.Main.SelectedPlaybackVolume.Should().Be(73);
                f.Main.QuietHoursZone.Should().Be(zone);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task EveryRegisteredSettingCanBeFoundAndSearchNeverIndexesUndeclaredEditorText()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var window = new SettingsWindow(f.Main);
            try
            {
                window.Show();
                var browser = window.FindControl<SettingsBrowser>("SettingsTabs")!;
                foreach (var setting in RegisteredSettingRegistry.Settings)
                {
                    browser.ShowFilter(setting.Id);
                    browser.IsSettingVisible(setting.Id).Should().BeTrue(setting.Id + " must have an existing editor destination");
                }
                f.Main.SpeechComparisonPhrase = "not-a-setting-value";
                browser.ShowFilter("not-a-setting-value");
                browser.MatchCount.Should().Be(0);
                browser.ShowFilter("voice speed");
                browser.SearchField.Text.Should().Be("voice speed");
                browser.SelectedItem.Should().BeNull();
                browser.IsSettingVisible("settings.speech-audio.output.windows-rate").Should().BeTrue();
            }
            finally { window.Close(); }
        });
    }

    private static SettingsBrowser PointerBrowser()
    {
        static Border Setting(string id, string group)
        {
            var card = new Border { Child = new TextBlock { Text = group, Classes = { "settings-title" } } };
            SettingsSearch.SetId(card, id);
            SettingsSearch.SetGroup(card, group);
            return card;
        }

        return new SettingsBrowser
        {
            Items =
            {
                new SettingsPage
                {
                    Header = "Speech & audio",
                    Content = new StackPanel
                    {
                        Children =
                        {
                            Setting("settings.speech-audio.input.microphone", "Input"),
                            Setting("settings.speech-audio.output.volume", "Output"),
                        },
                    },
                },
                new SettingsPage { Header = "Appearance", Content = Setting("settings.appearance.theme.dark", "Theme") },
            },
        };
    }

    private static Control SectionPart(TreeViewItem item, string name) =>
        item.GetVisualDescendants().OfType<Control>()
            .Single(control => string.Equals(control.Name, name, StringComparison.Ordinal) && ReferenceEquals(control.TemplatedParent, item));

    private static void ClickSection(Window window, TreeViewItem item, bool trailingRow)
    {
        window.UpdateLayout();
        if (trailingRow)
        {
            var row = SectionPart(item, "PART_LayoutRoot");
            ClickControl(window, row, new Point(row.Bounds.Width - 3, row.Bounds.Height / 2));
        }
        else
        {
            var header = SectionPart(item, "PART_HeaderPresenter");
            ClickControl(window, header.GetVisualDescendants().OfType<TextBlock>().Single());
        }
    }

    private static void ClickControl(Window window, Control control, Point? position = null)
    {
        window.UpdateLayout();
        var point = control.TranslatePoint(position ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }
}
