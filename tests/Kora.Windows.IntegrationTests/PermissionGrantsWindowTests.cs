using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Interaction;
using Kora.Application.Interaction.FileAccess;
using Kora.Controls;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Network;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class PermissionGrantsWindowTests
{
    private static ScrollableListBox ListFor(ExactGrantsWindow window, string category)
    {
        window.UpdateLayout();
        return window.GetVisualDescendants().OfType<ScrollableListBox>().Single(list =>
            string.Equals(AutomationProperties.GetName(list), "Saved permissions: " + category, StringComparison.Ordinal));
    }

    private static void VerifyCount(Expander section, string label, int count)
    {
        section.UpdateLayout();
        var header = section.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name is "ExpanderHeader");
        ControlAutomationPeer.CreatePeerForElement(header)!.GetName().Should().Be($"{label} ({count})");
        var badge = header.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("count-badge"));
        var title = header.GetVisualDescendants().OfType<TextBlock>()
            .Single(text => string.Equals(text.Text, label, StringComparison.Ordinal));
        badge.IsEffectivelyVisible.Should().BeTrue();
        var value = badge.Child.Should().BeOfType<TextBlock>().Which;
        value.Text.Should().Be(count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        value.Bounds.Width.Should().BeGreaterThan(0);
        value.Bounds.Width.Should().BeLessThanOrEqualTo(badge.Bounds.Width - badge.Padding.Left - badge.Padding.Right + 0.5);
        var start = badge.TranslatePoint(default, header)!.Value;
        var titleEnd = title.TranslatePoint(new Point(title.Bounds.Width, 0), header)!.Value;
        (start.X - titleEnd.X).Should().BeInRange(4, 12);
        (start.Y + badge.Bounds.Height / 2).Should().BeApproximately(header.Bounds.Height / 2, 1);
        (start.X + badge.Bounds.Width).Should().BeLessThan(header.Bounds.Width);
    }

    [WindowsFact]
    public async Task CollapsingOrFilteringAReviewedCrossSectionSelectionRetiresTheWholeReview()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await f.GrantAsync("perpetual");
            f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
            await f.AdmitAsync(newSession: false);
            f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1), InteractionStorageFixture.Binding(source: "other",
                target: new(PermissionGrantArtifactKind.Tool, label: "Example tool")), f.Proposal.Effect, f.Proposal.ExpiresAt);
            await f.PublishAsync();
            await f.GrantAsync("perpetual");
            var before = f.Count("security_audit_events");
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            using var model = new ExactGrantsViewModel(f.Store, control, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance, managementView: true);
            var window = new ExactGrantsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                var actions = ListFor(window, "Other actions");
                var tools = ListFor(window, "Tools");
                var section = tools.FindAncestorOfType<Expander>()!;
                async Task ReviewBothAsync()
                {
                    actions.SelectedItems!.Add(actions.Items[0]);
                    tools.SelectedItems!.Add(tools.Items[0]);
                    model.ShowBatchAction.Should().BeTrue();
                    await model.PreviewBatchCommand.ExecuteAsync();
                    model.ConfirmBatchRemovalCommand.CanExecute(null).Should().BeTrue();
                    foreach (var record in model.Records) { model.BatchInspection.Should().Contain(record.Grant.Id.Value.ToString("D")); }
                }
                await ReviewBothAsync();
                section.IsExpanded = false;
                Dispatcher.UIThread.RunJobs();
                model.ConfirmBatchRemovalCommand.CanExecute(null).Should().BeFalse();
                model.HasBatchInspection.Should().BeFalse();
                section.IsExpanded = true;
                window.UpdateLayout();
                actions.SelectedItems!.Count.Should().Be(0);
                tools.SelectedItems!.Count.Should().Be(0);
                await ReviewBothAsync();
                model.PermissionSearch = "Example tool";
                window.UpdateLayout();
                model.ConfirmBatchRemovalCommand.CanExecute(null).Should().BeFalse();
                model.HasBatchInspection.Should().BeFalse();
                actions.IsEffectivelyVisible.Should().BeFalse();
                tools.IsEffectivelyVisible.Should().BeTrue();
                tools.SelectedIndex.Should().Be(-1);
                f.Count("security_audit_events").Should().Be(before);
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task EmptyPermissionTypesAreListedButNotSelectableByPointerOrKeyboard()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            using var model = new ExactGrantsViewModel(f.Store, control, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance, managementView: true);
            var window = new ExactGrantsWindow(model);
            window.Show();
            try
            {
                var picker = window.FindControl<ComboBox>("PermissionTypePicker")!;
                void OpenPicker()
                {
                    picker.Focus().Should().BeTrue();
                    picker.IsDropDownOpen = true;
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }
                await model.RefreshAsync(f.Token);
                OpenPicker();
                picker.Items.Count.Should().Be(12);
                picker.SelectedIndex.Should().Be(0);
                picker.ContainerFromIndex(0)!.IsEnabled.Should().BeTrue();
                var options = Enumerable.Range(0, picker.Items.Count)
                    .Select(index => ControlAutomationPeer.CreatePeerForElement(picker.ContainerFromIndex(index)!)!).ToArray();
                options.Select(option => option.GetName()).Should().Equal(model.PermissionTypes.Select(type => type.Label));
                options.Skip(1).Should().OnlyContain(option => !option.IsEnabled());
                var disabled = picker.ContainerFromIndex(1)!;
                options[1].GetName().Should().Be("File access");
                var popup = TopLevel.GetTopLevel(disabled)!;
                var point = disabled.TranslatePoint(new Point(10, 12), popup)!.Value;
                popup.MouseMove(point);
                popup.MouseDown(point, MouseButton.Left);
                popup.MouseUp(point, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                picker.SelectedIndex.Should().Be(0);
                OpenPicker();
                Press(window, Key.Down);
                Press(window, Key.Enter);
                Dispatcher.UIThread.RunJobs();
                picker.SelectedIndex.Should().Be(0);
                picker.IsDropDownOpen = false;
                await f.GrantAsync("perpetual");
                await model.RefreshAsync(f.Token);
                OpenPicker();
                var other = model.PermissionTypes.Single(type => type.Label is "Other actions");
                var enabled = picker.ContainerFromIndex(model.PermissionTypes.IndexOf(other))!;
                enabled.IsEffectivelyEnabled.Should().BeTrue();
                picker.SelectedItem = other;
                picker.IsDropDownOpen = false;
                model.PermissionRows.Should().ContainSingle();
                window.FindControl<TextBox>("PermissionSearch")!.Text = "no matching item";
                Dispatcher.UIThread.RunJobs();
                picker.SelectedIndex.Should().Be(0);
                model.PermissionRows.Should().BeEmpty();
                OpenPicker();
                picker.ContainerFromIndex(model.PermissionTypes.IndexOf(other))!.IsEnabled.Should().BeFalse();
                picker.ContainerFromIndex(0)!.IsEnabled.Should().BeTrue();
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task PermissionSectionsUseQuietHeadersWithKeyboardFocusInsteadOfHoverFill()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var preferences = new Preferences();
            var uris = new PreapprovedUriConfigurationService(preferences, new Audit());
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            using var model = new ExactGrantsViewModel(f.Store, control, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance, new(f.Store, uris), managementView: true);
            var window = new ExactGrantsWindow(model);
            window.Resources["KoraHeaderBorderBrush"] = Brushes.Gray;
            window.Resources["KoraMutedForegroundBrush"] = Brushes.Silver;
            window.Resources["KoraAccentBrush"] = Brushes.Gold;
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var body = window.FindControl<NamedTextBlock>("PermissionFeedback")!;
                VerifySection("WebsiteRules");
                preferences.Saves.Should().Be(0);

                void VerifySection(string name)
                {
                    var section = window.FindControl<Expander>(name)!;
                    var header = section.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name is "ExpanderHeader");
                    VerifyCount(section, "Websites", 0);
                    const string help = "Website rules match addresses. Reading a page requires separate permission.";
                    ToolTip.GetTip(header).Should().Be(help);
                    AutomationProperties.GetHelpText(header).Should().Be(help);
                    var collapsedHeight = section.Bounds.Height;
                    header.FontSize.Should().Be(11).And.BeLessThan(body.FontSize);
                    header.FontWeight.Should().Be(FontWeight.Medium);
                    header.Foreground.Should().BeSameAs(Brushes.Silver);
                    Toggle(expanded: false);
                    Toggle(expanded: true);

                    void Toggle(bool expanded)
                    {
                        window.MouseMove(header.TranslatePoint(new Point(10, 12), window)!.Value);
                        Dispatcher.UIThread.RunJobs();
                        header.IsPointerOver.Should().BeTrue();
                        ((ISolidColorBrush)header.Background!).Color.A.Should().Be(0);
                        section.IsExpanded.Should().Be(expanded);
                        VerifyCount(section, "Websites", 0);
                        section.Bounds.Height.Should().Be(collapsedHeight);
                        section.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible)
                            .Should().NotContain(text => string.Equals(text.Text, help, StringComparison.Ordinal)
                                || string.Equals(text.Text, "No matches on this page.", StringComparison.Ordinal));
                        header.Focus(NavigationMethod.Tab).Should().BeTrue();
                        ToolTip.GetIsOpen(header).Should().BeTrue();
                        header.BorderBrush.Should().BeSameAs(Brushes.Gold);
                        Press(window, Key.Space);
                        Dispatcher.UIThread.RunJobs();
                        window.UpdateLayout();
                        section.IsExpanded.Should().Be(!expanded);
                    }
                }
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task VerifiedEmptyCountsFollowTheToolbarWithoutAnEmptyStatusRow()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var preferences = new Preferences();
            var uris = new PreapprovedUriConfigurationService(preferences, new Audit());
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            using var model = new ExactGrantsViewModel(f.Store, control, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance, new(f.Store, uris), uriAdmission: () => true, managementView: true);
            var window = new ExactGrantsWindow(model) { Width = 750, Height = 700 };
            window.Styles.Add(new StyleInclude(new Uri("avares://Kora/"))
            {
                Source = new Uri("avares://Kora/Controls/ButtonStyles.axaml"),
            });
            var foreground = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Colors.White);
            window.Resources["KoraForegroundBrush"] = foreground;
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var scope = window.FindControl<TextBlock>("InventoryScope")!;
                var search = window.FindControl<TextBox>("PermissionSearch")!;
                var placeholder = search.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name is "PART_Placeholder");
                placeholder.Foreground.Should().BeSameAs(foreground);
                placeholder.Opacity.Should().BeGreaterThanOrEqualTo(0.8);
                var refresh = window.FindControl<Button>("RefreshInventory")!;
                refresh.Content.Should().BeOfType<Avalonia.Controls.Shapes.Path>();
                AutomationProperties.GetName(refresh).Should().Be("Refresh permissions");
                ToolTip.GetTip(refresh).Should().Be("Refresh permissions");
                window.FindControl<Button>("NextInventoryPage")!.IsEffectivelyVisible.Should().BeFalse();
                var sections = window.FindControl<StackPanel>("PermissionSections")!.GetVisualDescendants()
                    .OfType<Expander>().Where(section => section.IsEffectivelyVisible).ToArray();
                sections.OrderBy(section => Top(section)).Select(section => section.Header)
                    .Should().Equal(model.PermissionTypes.Skip(1));
                foreach (var section in sections) { VerifyCount(section, ((PermissionTypeChoice)section.Header!).Label, 0); }
                sections.Should().OnlyContain(section => !section.IsExpanded);
                var buttons = window.FindControl<StackPanel>("PermissionSections")!.GetVisualDescendants()
                    .OfType<Button>().Where(button => button.IsEffectivelyVisible && button.Classes.Contains("section-add")).ToArray();
                buttons.Should().HaveCount(7);
                buttons.Where(button => button.IsEffectivelyEnabled).Should().ContainSingle().Which.Name.Should().Be("NewWebsiteRule");
                foreach (var button in buttons)
                {
                    var header = button.GetVisualAncestors().OfType<Grid>().First(grid => grid.Children.OfType<Expander>().Any())
                        .Children.OfType<Expander>().Single()
                        .GetVisualDescendants().OfType<ToggleButton>().Single(toggle => toggle.Name is "ExpanderHeader");
                    var plus = button.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single();
                    var mark = plus.TranslatePoint(plus.RenderedGeometry!.Bounds.Center, button)!.Value;
                    var center = new Rect(button.Bounds.Size).Center;
                    mark.X.Should().BeApproximately(center.X, 0.5);
                    mark.Y.Should().BeApproximately(center.Y, 0.5);
                    button.TranslatePoint(center, header)!.Value.Y.Should().BeApproximately(header.Bounds.Height / 2, 0.5);
                }
                foreach (var disabled in buttons.Where(button => !button.IsEffectivelyEnabled))
                {
                    var guidance = AutomationProperties.GetHelpText(disabled);
                    guidance.Should().NotBeNullOrWhiteSpace();
                    disabled.FindAncestorOfType<Grid>()!.Children.OfType<TextBlock>()
                        .Should().Contain(text => text.IsEffectivelyVisible && string.Equals(text.Text, guidance, StringComparison.Ordinal));
                }
                window.FindControl<Expander>("InventoryTroubleshooting").Should().BeNull();
                var feedback = window.FindControl<NamedTextBlock>("PermissionFeedback")!;
                window.FindControl<TextBlock>("ConversationHint").Should().BeNull();
                var websites = window.FindControl<Expander>("WebsiteRules")!;
                double Top(Control control) => control.TranslatePoint(default, window)!.Value.Y;
                double Bottom(Control control) => Top(control) + control.Bounds.Height;
                feedback.IsEffectivelyVisible.Should().BeFalse();
                scope.Text.Should().Be("Across conversations on this device");
                scope.IsEffectivelyVisible.Should().BeTrue();
                websites.IsEffectivelyVisible.Should().BeTrue();
                Bottom(scope).Should().BeLessThan(Top(search));
                Top(refresh).Should().BeApproximately(Top(search), 2);
                (Top(sections[0]) - Bottom(refresh)).Should().BeInRange(4, 12);
                Bottom(websites).Should().BeLessThan(window.ClientSize.Height);
                search.Text = "not present";
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                feedback.IsEffectivelyVisible.Should().BeFalse();
                foreach (var section in sections)
                {
                    section.IsEffectivelyVisible.Should().BeTrue();
                    var collapsedHeight = section.Bounds.Height;
                    section.IsExpanded = true;
                    window.UpdateLayout();
                    section.Bounds.Height.Should().Be(collapsedHeight, "empty sections must not reserve space for an empty body");
                    VerifyCount(section, ((PermissionTypeChoice)section.Header!).Label, 0);
                    section.IsExpanded = false;
                }
                preferences.Saves.Should().Be(0);
                for (var index = 0; index < 12; index++)
                { uris.Add($"https://site{index}.example/*", SecurityAuditInitiator.LocalUser); }
                search.Text = string.Empty;
                await model.RefreshAsync(f.Token);
                window.UpdateLayout();
                websites.IsExpanded.Should().BeTrue();
                VerifyCount(websites, "Websites", 12);
                websites.IsExpanded = false;
                VerifyCount(websites, "Websites", 12);
                search.Text = "site1.";
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                VerifyCount(websites, "Websites", 1);
                preferences.Saves.Should().Be(12, "only the synthetic setup writes rules");
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FileRuleButtonsShareTheFrozenReviewWithTheOtherUserChannel(bool voiceReview)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var rule = new FileAccessRule(new(Guid.NewGuid()), new(1), FileAccessRuleEffect.Allow,
                OperationGrantScope.Perpetual, new("user.scripts", "private-script", new string('a', 64)), FileAccessKind.Read,
                new(new(Guid.Parse("11111111-1111-1111-1111-111111111111"), FileAccessPath.Parse(@"C:\Private")), FileAccessCoverage.Subtree),
                f.Request.SessionId, new(1), null, RequestOrigin.LocalUi, f.Time.Now);
            await f.RunAsync(() => f.Store.TransactAsync(f.Request, FileAccessRuleSelector.ForRule(rule.Id), _ =>
                new([rule], FileAccessAuditAction.Decide, SecurityAuditOutcome.Succeeded, "user-always"),
                () => true, f.Token));
            using var service = new ScriptFileAccessService(f.Store, new NoFileBroker(), new NoFilePicker(), new NoFilePrompt(),
                f.Time, () => false, NullLogger<ScriptFileAccessService>.Instance);
            await using var exact = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            await using var files = new FileAccessControlAdmission(f.Store, f.Store, new(f.Tasks), service);
            using var model = new ExactGrantsViewModel(f.Store, exact, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance, new(f.Store, fileAccess: f.Store),
                fileAccess: new(files, new NoFileBroker(), new NoFilePicker()));
            var window = new ExactGrantsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                var list = ListFor(window, "File access");
                list.SelectedIndex = 0;
                Button ButtonFor(AsyncCommand command) => window.GetVisualDescendants().OfType<Button>()
                    .Single(button => ReferenceEquals(button.Command, command));
                if (voiceReview)
                {
                    using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                        HostActivityLayer.Application, HostOperation.Request);
                    var review = model.PreviewFileAccessRemoval(true);
                    model.CompleteFileAccessVoiceReview(review, () => true);
                }
                else { await ((AsyncCommand)ButtonFor(model.PreviewFileAccessRemovalCommand).Command!).ExecuteAsync(); }
                window.UpdateLayout();
                var readback = window.GetVisualDescendants().OfType<TextBlock>().Single(text =>
                    string.Equals(AutomationProperties.GetName(text), "Complete content-free file-access removal review", StringComparison.Ordinal));
                readback.Text.Should().Contain("1 file-access rules").And.NotContain(@"C:\Private").And.NotContain("private-script");
                if (voiceReview) { await ((AsyncCommand)ButtonFor(model.ConfirmFileAccessRemovalCommand).Command!).ExecuteAsync(); }
                else
                {
                    using var input = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                        HostActivityLayer.Application, HostOperation.Request);
                    await model.AnswerFileAccessRemovalAsync(true, () => true, f.Token);
                }
                model.Message.Should().Contain("Entire file-access selection removed");
                (await f.Store.ReadActivePageAsync(null, f.Token)).Rules.Should().BeEmpty();
                model.CanConfirmFileAccessRemoval.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    private sealed class NoFileBroker : IFileAccessBroker
    {
        public ValueTask<FileAccessResolution> ResolveAsync(string path, FileAccessTargetKind kind, FileAccessKind access,
            CancellationToken cancellationToken) => throw new InvalidOperationException("No file I/O is admitted.");
        public ValueTask<FileAccessLocation?> NearestExistingFolderAsync(FileAccessLocation location, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No file I/O is admitted.");
        public ValueTask<IFileAccessHandle> OpenAsync(FileAccessLocation target, FileAccessTargetKind kind, FileAccessKind access,
            CancellationToken cancellationToken) => throw new InvalidOperationException("No file I/O is admitted.");
        public FileAccessLocations ReadLocations() => throw new InvalidOperationException("No file I/O is admitted.");
    }
    private sealed class NoFilePicker : IFileAccessFolderPicker
    {
        public Task<string?> PickFolderAsync(FileAccessLocation start, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No picker is admitted.");
    }
    private sealed class NoFilePrompt : IFileAccessPrompt
    {
        public Task PresentAsync(FileAccessCardViewModel card, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No script prompt is admitted.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KeyboardReviewReadsCompleteExactMetadataBeforeSeparateRevocation(bool batch)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            for (var index = 0; index < 3; index++)
            {
                if (index > 0)
                {
                    f.Request = InteractionStorageFixture.NewRequest(f.Request.SessionId);
                    await f.AdmitAsync(newSession: false);
                }
                await f.GrantAsync("perpetual");
            }
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            using var model = new ExactGrantsViewModel(f.Store, control, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance);
            var window = new ExactGrantsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                window.UpdateLayout();
                var before = model.Records.Select(record => record.Grant).ToArray();
                var audit = f.Count("security_audit_events");
                var list = ListFor(window, "Other actions");
                list.SelectedIndex = 0;
                list.BringIntoView();
                window.UpdateLayout();
                list.ContainerFromIndex(0)!.Focus().Should().BeTrue();
                Press(window, Key.End);
                if (batch) { Press(window, Key.Up, RawInputModifiers.Shift); }
                var selected = list.SelectedItems!.OfType<PermissionGrantRow>()
                    .Select(row => ((ExactOperationPermissionGrant)row.Grant).Inspection.Grant.Id).ToArray();
                selected.Should().HaveCount(batch ? 2 : 1);
                var review = window.GetVisualDescendants().OfType<Button>().Single(button => batch
                    ? ReferenceEquals(button.Command, model.PreviewBatchCommand)
                    : ReferenceEquals(button.DataContext, model.SelectedPermission) && Equals(button.Content, "Remove…"));
                TabTo(window, review, backwards: true);
                await ActivateAsync(window, model, f.Token);
                window.UpdateLayout();
                var label = batch ? "Complete exact selected batch preview" : "Current exact grant inspection";
                var reader = window.GetVisualDescendants().OfType<Control>()
                    .Single(item => string.Equals(AutomationProperties.GetName(item), label, StringComparison.Ordinal));
                TabTo(window, reader);
                var text = reader.Should().BeOfType<TextBox>().Which;
                var value = ControlAutomationPeer.CreatePeerForElement(text)!.GetProvider<IValueProvider>()!;
                value.IsReadOnly.Should().BeTrue();
                value.Value.Should().Be(batch ? model.BatchInspection : model.Inspection);
                var reviewedText = value.Value;
                foreach (var id in selected) { value.Value.Should().Contain(id.Value.ToString("D")); }
                value.Value.Should().EndWith(ExactGrantsViewModel.Disclosure);
                Press(window, Key.A, RawInputModifiers.Control);
                text.SelectedText.Should().Be(text.Text);
                window.KeyTextInput("must not edit");
                text.Text.Should().Be(reviewedText);
                foreach (var transfer in new[] { TextBox.CopyingToClipboardEvent, TextBox.CuttingToClipboardEvent, TextBox.PastingFromClipboardEvent })
                {
                    var args = new RoutedEventArgs(transfer);
                    text.RaiseEvent(args);
                    args.Handled.Should().BeTrue();
                }
                foreach (var key in new[] { Key.C, Key.X, Key.V, Key.Insert })
                {
                    var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = KeyModifiers.Control };
                    text.RaiseEvent(args);
                    args.Handled.Should().BeTrue();
                }
                var context = new ContextRequestedEventArgs();
                text.RaiseEvent(context);
                context.Handled.Should().BeTrue();
                text.Text.Should().Be(reviewedText);
                Press(window, Key.End, RawInputModifiers.Control);
                window.UpdateLayout();
                text.CaretIndex.Should().Be(text.Text!.Length);
                text.GetVisualDescendants().OfType<ScrollViewer>().First().Offset.Y.Should().BeGreaterThan(0);
                f.Count("security_audit_events").Should().Be(audit);
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEquivalentTo(before);
                model.Reviewed.Should().BeFalse();
                model.BatchReviewed.Should().BeFalse();
                var revokeCommand = batch ? model.ConfirmBatchRemovalCommand : model.RevokeCommand;
                revokeCommand.CanExecute(null).Should().BeTrue();
                var revoke = window.GetVisualDescendants().OfType<Button>().Single(button => ReferenceEquals(button.Command, revokeCommand));
                TabTo(window, revoke);
                await ActivateAsync(window, model, f.Token);
                model.Message.Should().Contain("committed and read back");
                foreach (var grant in before)
                {
                    var current = (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant;
                    current.Should().Be(selected.Contains(grant.Id) ? grant.Revoke("explicit-user-revocation") : grant);
                }
                revokeCommand.CanExecute(null).Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false, "selection")]
    [InlineData(true, "selection")]
    [InlineData(false, "filter")]
    [InlineData(true, "filter")]
    [InlineData(false, "authority")]
    [InlineData(true, "authority")]
    [InlineData(false, "privacy")]
    [InlineData(true, "privacy")]
    [InlineData(false, "hide")]
    [InlineData(true, "hide")]
    [InlineData(false, "dispose")]
    [InlineData(true, "dispose")]
    [InlineData(false, "close")]
    [InlineData(true, "close")]
    [InlineData(false, "refresh")]
    [InlineData(true, "refresh")]
    public async Task RetiringReviewRemovesNativeTextSelectionAndAccessibleValueWithoutRevocation(bool batch, string retirement)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var grant = await f.GrantAsync("perpetual");
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            ExactGrantsWindow? window = null;
            using var model = new ExactGrantsViewModel(f.Store, control, access,
                () => window?.IsVisible == true, NullLogger<ExactGrantsViewModel>.Instance);
            window = new ExactGrantsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                var list = ListFor(window, "Other actions");
                list.SelectedIndex = 0;
                if (batch) { await model.PreviewBatchAsync(f.Token); }
                else { await model.InspectAsync(f.Token); }
                window.UpdateLayout();
                var text = window.FindControl<TextBox>(batch ? "ExactBatchInspection" : "ExactInspection")!;
                var value = ControlAutomationPeer.CreatePeerForElement(text)!.GetProvider<IValueProvider>()!;
                value.Value.Should().Contain(grant.Id.Value.ToString("D"));
                text.Focus();
                Press(window, Key.A, RawInputModifiers.Control);
                text.SelectedText.Should().Be(text.Text);
                var audit = f.Count("security_audit_events");
                if (batch) { model.BatchReviewed = true; model.CanRevokeBatch.Should().BeTrue(); }
                else { model.Reviewed = true; model.CanRevoke.Should().BeTrue(); }
                switch (retirement)
                {
                    case "selection": list.SelectedItem = null; break;
                    case "filter": model.ActionIdFilter = "other.action"; break;
                    case "authority": access.ControlRevision++; model.SynchronizeAuthority(); break;
                    case "privacy": access.CanInspect = false; model.SynchronizeAuthority(); break;
                    case "hide": window.Hide(); model.SynchronizeAuthority(); break;
                    case "dispose": model.Dispose(); break;
                    case "close": window.Close(); break;
                    case "refresh": await model.RefreshAsync(f.Token); break;
                    default: throw new InvalidOperationException("Unknown test retirement.");
                }
                window.UpdateLayout();
                text.Text.Should().NotContain(grant.Id.Value.ToString("D"));
                text.SelectedText.Should().BeEmpty();
                text.CaretIndex.Should().Be(0);
                value.Value.Should().NotContain(grant.Id.Value.ToString("D"));
                model.CanRevoke.Should().BeFalse();
                model.CanRevokeBatch.Should().BeFalse();
                f.Count("security_audit_events").Should().Be(audit);
                (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant);
            }
            finally { window.Close(); }
        });
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
    }

    private static void TabTo(Window window, Control target, bool backwards = false)
    {
        for (var index = 0; index < 100 && !ReferenceEquals(window.FocusManager!.GetFocusedElement(), target); index++)
        {
            Press(window, Key.Tab, backwards ? RawInputModifiers.Shift : RawInputModifiers.None);
        }
        window.FocusManager!.GetFocusedElement().Should().BeSameAs(target);
    }

    private static async Task ActivateAsync(Window window, ExactGrantsViewModel model, CancellationToken token)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (string.Equals(args.PropertyName, nameof(model.Busy), StringComparison.Ordinal) && !model.Busy)
            { completed.TrySetResult(); }
        }
        model.PropertyChanged += Changed;
        try
        {
            Press(window, Key.Space);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            await Dispatcher.UIThread.InvokeAsync(() => { });
        }
        finally { model.PropertyChanged -= Changed; }
    }

    [WindowsFact]
    public async Task NativeWebsiteRuleReviewDoesNotChangeExactAuthority()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var grant = await f.GrantAsync("perpetual");
            var preferences = new Preferences { Settings = PreapprovedUriSettings.Create(["https://example.com/*"]) };
            var policy = new PreapprovedUriConfigurationService(preferences, new Audit());
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            using var model = new ExactGrantsViewModel(f.Store, control, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance, new(f.Store, policy), () => true);
            var window = new ExactGrantsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                var list = ListFor(window, "Websites");
                list.ItemCount.Should().Be(1);
                var uriRow = model.PermissionRows.Single(row => row.Grant is UriPermissionGrant);
                list.SelectedItem = uriRow;
                model.SelectedPermission.Should().BeSameAs(uriRow);
                model.Selected.Should().BeNull();
                model.CanRemoveUriRule.Should().BeTrue();
                model.PreviewBatchCommand.CanExecute(null).Should().BeFalse();
                var events = f.Count("security_audit_events");
                window.UpdateLayout();
                var review = window.GetVisualDescendants().OfType<Button>().Single(button =>
                    ReferenceEquals(button.DataContext, uriRow) && Equals(button.Content, "Remove…"));
                review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.UriRemovalReview.Should().Contain("https://example.com/*");
                f.Count("security_audit_events").Should().Be(events);
                preferences.Saves.Should().Be(0);
                var remove = window.FindControl<Button>("RemoveUriPermission")!;
                remove.IsEnabled.Should().BeTrue();
                await ((AsyncCommand)remove.Command!).ExecuteAsync();
                policy.IsPreapproved(new("https://example.com/page")).Should().BeFalse();
                list.ItemCount.Should().Be(0);
                var websites = window.FindControl<Expander>("WebsiteRules")!;
                var editor = window.FindControl<StackPanel>("WebsiteEditor")!;
                websites.IsExpanded = true;
                window.UpdateLayout();
                VerifyCount(websites, "Websites", 0);
                editor.IsEffectivelyVisible.Should().BeFalse();
                websites.IsExpanded = false;
                var start = window.FindControl<Button>("NewWebsiteRule")!;
                start.Focus(NavigationMethod.Tab).Should().BeTrue();
                Press(window, Key.Space);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                websites.IsExpanded.Should().BeTrue();
                editor.IsEffectivelyVisible.Should().BeTrue();
                editor.GetVisualDescendants().OfType<TextBlock>().Should().Contain(text => text.IsEffectivelyVisible
                    && string.Equals(text.Text, ExactGrantsViewModel.WebsiteRuleHelp, StringComparison.Ordinal));
                VerifyCount(websites, "Websites", 0);
                var input = window.FindControl<TextBox>("UriPermissionPattern")!;
                var add = window.FindControl<Button>("AddUriPermission")!;
                input.IsFocused.Should().BeTrue();
                input.Text = "not an address";
                Dispatcher.UIThread.RunJobs();
                model.WebsiteRuleError.Should().Contain("HTTPS");
                model.AddUriRuleCommand.CanExecute(null).Should().BeFalse();
                add.IsEffectivelyEnabled.Should().BeFalse();
                window.FindControl<Button>("CancelWebsiteRule")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                editor.IsEffectivelyVisible.Should().BeFalse();
                input.Text.Should().BeEmpty();
                preferences.Saves.Should().Be(1);
                start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                input.Text = "https://new.example/*";
                Dispatcher.UIThread.RunJobs();
                add.IsEffectivelyEnabled.Should().BeTrue();
                await ((AsyncCommand)add.Command!).ExecuteAsync();
                editor.IsEffectivelyVisible.Should().BeFalse();
                policy.IsPreapproved(new("https://new.example/page")).Should().BeTrue();
                list.ItemCount.Should().Be(1);
                VerifyCount(websites, "Websites", 1);
                (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant);
            }
            finally { window.Close(); }
        });
    }

    private sealed class Preferences : IPreapprovedUriPreferences
    {
        internal PreapprovedUriSettings Settings { get; set; } = PreapprovedUriSettings.Empty;
        internal int Saves { get; private set; }
        public PreapprovedUriSettings Load() => Settings;
        public void Save(PreapprovedUriSettings settings) { Settings = settings; Saves++; }
    }

    private sealed class Audit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) { }
    }
}
