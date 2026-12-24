using System.ComponentModel;
using System.Diagnostics;

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

using AwesomeAssertions;

using Kora.Application.Mcp;
using Kora.Application.Hosting;
using Kora.Core.Customizations;
using Kora.Core.Hosting;
using Kora.Core.Mcp;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Avalonia.VisualTree;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class McpCapabilityManagerTests
{
    [Fact]
    public Task NumberedVoiceChangesAreAtomicVisibleDraftsAndOnlyTheCurrentReadbackCanConfirm() =>
        HeadlessSession.RunAsync(async () =>
        {
            var speech = new ExternalBrowserTests.BrowserSpeech();
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true)
                { SpeechOverride = speech };
            await native.InitializeAsync();
            native.Main.BindVoiceOwnershipGate(static () => true);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => native.Main.SetVoiceConsentAsync(true));
            var owner = new ResponseWindow(native.Main);
            var inventory = McpCapabilityManagerView.FromInventory(Inventory());
            inventory = inventory with
            {
                Items = inventory.Items.Add(new(McpCapabilityKind.Tool, "private-second", "PRIVATE TOOL NAME", """{"description":"PRIVATE DESCRIPTION"}""")),
            };
            try
            {
                owner.ShowSessions(expanded: true);
                var pending = McpCapabilityManagerEditorView.ShowAsync(owner, native.Main, inventory,
                    static () => true, TestContext.Current.CancellationToken);
                var editor = owner.GetVisualDescendants().OfType<McpCapabilityManagerEditorView>().Single();
                var checks = editor.GetLogicalDescendants().OfType<CheckBox>().Where(check =>
                    check.Content is string text && text.StartsWith("Tool:", StringComparison.Ordinal)).ToArray();
                editor.GetLogicalDescendants().OfType<TextBlock>().Where(block => block.Text is "1" or "2")
                    .Select(block => block.Text).Should().Equal("1", "2");
                await ExternalBrowserTests.SendBrowserVoice(native, "Kora, confirm mcp capabilities");
                pending.IsCompleted.Should().BeFalse();
                editor.FilterCapabilities("private-second", McpCapabilityCategory.Tools);
                await ExternalBrowserTests.SendBrowserVoice(native, "Kora, mcp exclude 1,2");
                checks.Should().OnlyContain(check => check.IsChecked == true, "one hidden row refuses the whole edit");
                editor.ClearCapabilityFilter();
                await ExternalBrowserTests.SendBrowserVoice(native, "Kora, mcp exclude 99");
                checks.Should().OnlyContain(check => check.IsChecked == true);
                await ExternalBrowserTests.SendBrowserVoice(native, "Kora, mcp exclude 1,2");
                checks.Should().OnlyContain(check => check.IsChecked == false);
                pending.IsCompleted.Should().BeFalse();
                inventory.Selection.Categories.Should().BeEmpty();
                speech.Text.Should().Contain("Reference server").And.Contain("0 tools included and 2 excluded")
                    .And.Contain("approvals and connections are unchanged")
                    .And.NotContain("PRIVATE").And.NotContain("Search").And.NotContain("private-second");
                Click(editor, "Back to editing");
                checks[0].IsChecked = true;
                await ExternalBrowserTests.SendBrowserVoice(native, "Kora, confirm mcp capabilities");
                pending.IsCompleted.Should().BeFalse();
                await ExternalBrowserTests.SendBrowserVoice(native, "Kora, mcp include 2");
                speech.Text.Should().Contain("2 tools included and 0 excluded");
                await ExternalBrowserTests.SendBrowserVoice(native, "Kora, confirm mcp capabilities");
                var change = await pending;
                change.Should().NotBeNull();
                change!.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Tool, "search").Should().BeTrue();
                change.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Tool, "private-second").Should().BeTrue();
                change.Answer!.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                change.Answer.IsCurrent().Should().BeTrue();
                editor.Content.Should().BeNull();
                inventory.Selection.Categories.Should().BeEmpty();
            }
            finally { owner.Close(); }
        });

    [Theory]
    [InlineData("confirm")]
    [InlineData("hide")]
    [InlineData("minimize")]
    [InlineData("tab")]
    [InlineData("private")]
    [InlineData("cancel")]
    public async Task HostedCapabilityManagerRequiresFreshSeparateSaveAndCannotReviveLostPreferenceReview(string action)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent());
            await native.InitializeAsync();
            var owner = new ResponseWindow(native.Main);
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            var changes = new Changes();
            var inventory = Inventory();
            try
            {
                owner.ShowSessions(expanded: true);
                var pending = McpCapabilityManagerWindow.ShowAsync(owner, changes, inventory, () => changes.Current, cancellation.Token);
                var editor = owner.GetVisualDescendants().OfType<McpCapabilityManagerEditorView>().Single();
                Click(editor, "Disable all Resources");
                Click(editor, "Review changes");
                var source = editor.GetLogicalDescendants().OfType<TextBox>().Single();
                source.Text.Should().Contain("Complete discovered item selections");
                pending.IsCompleted.Should().BeFalse();
                inventory.Selection.Categories.Should().BeEmpty();
                switch (action)
                {
                    case "confirm": Click(editor, "Confirm Save of these preferences"); break;
                    case "hide": owner.Hide(); owner.Show(); owner.Activate(); break;
                    case "minimize": owner.WindowState = WindowState.Minimized; owner.WindowState = WindowState.Normal; break;
                    case "tab":
                        var other = new TextBlock { Text = "Another exact review" };
                        owner.ShowNativeReview(other, "Another exact review", other, static () => true, _ => { });
                        break;
                    case "private": changes.Current = false; changes.Notify(); break;
                    case "cancel": await cancellation.CancelAsync(); break;
                }
                if (action is "cancel")
                { await FluentActions.Awaiting(() => pending).Should().ThrowAsync<OperationCanceledException>(); }
                else
                {
                    var result = await pending;
                    if (action is "confirm")
                    {
                        result.Should().NotBeNull();
                        result!.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Resource, "data://item").Should().BeFalse();
                        result.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Tool, "search").Should().BeTrue();
                    }
                    else { result.Should().BeNull(); }
                }
                source.Text.Should().BeEmpty();
                editor.Content.Should().BeNull();
                inventory.Selection.Categories.Should().BeEmpty();
                changes.Subscribers.Should().Be(0);
                windows.Distinct().Should().Equal(owner);
            }
            finally { owner.Close(); }
        });
    }

    [Fact]
    public Task ChangingTheDefaultKeepsHiddenToolsAndDoesNotChangeOtherGroupsOrSaveWithoutReview() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            var owner = new Window();
            owner.Show();
            try
            {
                var inventory = McpCapabilityManagerView.FromInventory(Inventory());
                inventory = inventory with
                {
                    Items = inventory.Items.Add(new(McpCapabilityKind.Tool, "post", "Post", "{}", "Unsupported definition.")),
                };
                var pending = McpCapabilityManagerWindow.ShowAsync(owner, new Changes(), inventory, static () => true,
                    TestContext.Current.CancellationToken, "Search", McpCapabilityCategory.Tools);
                var dialog = owner.OwnedWindows.Single();
                var automatic = dialog.GetLogicalDescendants().OfType<ToggleSwitch>().Single(toggle =>
                    string.Equals(AutomationProperties.GetName(toggle), "Automatically enable new tools", StringComparison.Ordinal));
                automatic.IsChecked.Should().BeTrue();
                automatic.IsChecked = false;
                var summary = dialog.GetLogicalDescendants().OfType<TextBlock>().Single(block =>
                    block.Text?.StartsWith("Tools:", StringComparison.Ordinal) == true);
                summary.Text.Should().Contain("All (2 of 2)").And.Contain("1 unavailable");
                var first = dialog.GetLogicalDescendants().OfType<CheckBox>().Single(check => Equals(check.Content, "Tool: Search"));
                first.IsChecked = false;
                summary.Text.Should().Contain("Some (1 of 2)");
                Click(dialog, "Disable all Tools");
                summary.Text.Should().Contain("None (0 of 2)");
                first.IsChecked = true;
                automatic.IsChecked = true;
                summary.Text.Should().Contain("Some (1 of 2)");
                inventory.Selection.Categories.Should().BeEmpty();
                Click(dialog, "Review changes");
                pending.IsCompleted.Should().BeFalse();
                Click(dialog, "Confirm Save of these preferences");
                var saved = await pending;
                saved!.ServerIncluded.Should().BeTrue();
                saved.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Tool, "search").Should().BeTrue();
                saved.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Tool, "post").Should().BeFalse();
                saved.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Tool, "future").Should().BeTrue();
                saved.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Resource, "data://item").Should().BeTrue();
            }
            finally { owner.Close(); }
        });

    [Fact]
    public async Task ActiveFilterDoesNotNarrowCategoryBulkChangesOrDiscardIndividualDraftChoices()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            var owner = new Window();
            owner.Show();
            try
            {
                var changes = new Changes();
                var inventory = Inventory();
                var pending = McpCapabilityManagerWindow.ShowAsync(owner, changes, inventory,
                    () => changes.Current, TestContext.Current.CancellationToken);
                var dialog = owner.OwnedWindows.Should().ContainSingle().Subject.Should().BeOfType<McpCapabilityManagerWindow>().Subject;
                var checks = dialog.GetLogicalDescendants().OfType<CheckBox>().ToArray();
                var resource = checks.Single(check => Equals(check.Content, "Resource: Reference"));
                var template = checks.Single(check => Equals(check.Content, "ResourceTemplate: Files"));
                dialog.FilterCapabilities("data://item", McpCapabilityCategory.Resources);
                dialog.CapabilityFilterSummary.Text.Should().Be("1 of 2 capabilities");
                resource.IsVisible.Should().BeTrue();
                template.IsVisible.Should().BeFalse();
                Click(dialog, "Disable all Resources");
                resource.IsChecked.Should().BeFalse();
                template.IsChecked.Should().BeFalse();
                resource.IsChecked = true;
                dialog.FilterCapabilities("no matches", McpCapabilityCategory.Resources);
                dialog.CapabilityFilterSummary.Text.Should().Be("0 of 2 capabilities");
                dialog.ClearCapabilityFilter();
                dialog.CapabilityFilterSummary.Text.Should().Be("2 of 2 capabilities");
                resource.IsChecked.Should().BeTrue();
                template.IsChecked.Should().BeFalse();
                pending.IsCompleted.Should().BeFalse();
                Click(dialog, "Review changes");
                Click(dialog, "Confirm Save of these preferences");
                var saved = await pending;
                saved!.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Resource, "data://item").Should().BeTrue();
                saved.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.ResourceTemplate, "data://files/{value}").Should().BeFalse();
                saved.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Resource, "data://future").Should().BeFalse();
                inventory.Selection.Categories.Should().BeEmpty();
            }
            finally { owner.Close(); }
        });
    }

    [Fact]
    public async Task NativeCategoryAndItemChangesAreDraftsUntilSeparateConfirmationAndServerDisablePreservesThem()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Listen();
            var owner = new Window();
            owner.Show();
            try
            {
                var changes = new Changes();
                var inventory = Inventory();
                var pending = McpCapabilityManagerWindow.ShowAsync(owner, changes, inventory, () => changes.Current, TestContext.Current.CancellationToken);
                var dialog = owner.OwnedWindows.Single();
                var checkboxes = dialog.GetLogicalDescendants().OfType<CheckBox>().ToArray();
                checkboxes.Should().HaveCount(5);
                checkboxes.Should().OnlyContain(check => check.IsChecked == true);
                Click(dialog, "Disable all Resources");
                checkboxes.Single(check => Equals(check.Content, "Resource: Reference")).IsChecked.Should().BeFalse();
                checkboxes.Single(check => Equals(check.Content, "ResourceTemplate: Files")).IsChecked.Should().BeFalse();
                checkboxes.Single(check => Equals(check.Content, "Resource: Reference")).IsChecked = true;
                dialog.GetLogicalDescendants().OfType<TextBlock>().Should().Contain(block =>
                    block.Text == "Resources: Some (1 of 2)");
                checkboxes.Single(check => Equals(check.Content, "Server enabled in Kora")).IsChecked = false;
                pending.IsCompleted.Should().BeFalse();
                Click(dialog, "Review changes");
                pending.IsCompleted.Should().BeFalse();
                dialog.GetLogicalDescendants().OfType<TextBox>().Single().Text.Should().Contain("Complete discovered item selections");
                Click(dialog, "Confirm Save of these preferences");
                var result = await pending;
                result!.ServerIncluded.Should().BeFalse();
                result.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Resource, "data://item").Should().BeTrue();
                result.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.ResourceTemplate, "data://files/{value}").Should().BeFalse();
                result.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Resource, "data://new").Should().BeFalse();
                result.Selection.IsEnabled(inventory.ServerId, McpCapabilityKind.Tool, "search").Should().BeTrue();
                inventory.Selection.Categories.Should().BeEmpty();
                changes.Subscribers.Should().Be(0);
            }
            finally { owner.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PrivacyWithdrawalOrCancellationClosesAndReleasesThePrivateManagerWithoutAChange(bool cancel)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var owner = new Window();
            owner.Show();
            try
            {
                var changes = new Changes();
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
                var pending = McpCapabilityManagerWindow.ShowAsync(owner, changes, Inventory(), () => changes.Current, cancellation.Token);
                owner.OwnedWindows.Should().ContainSingle();
                if (cancel)
                {
                    await cancellation.CancelAsync();
                    await FluentActions.Awaiting(() => pending).Should().ThrowAsync<OperationCanceledException>();
                }
                else
                {
                    changes.Current = false;
                    changes.Notify();
                    (await pending).Should().BeNull();
                }
                owner.OwnedWindows.Should().BeEmpty();
                changes.Subscribers.Should().Be(0);
            }
            finally { owner.Close(); }
        });
    }

    private static void Click(Control dialog, string text) => dialog.GetLogicalDescendants().OfType<Button>()
        .Single(button => Equals(button.Content, text)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static McpCapabilityInventory Inventory()
    {
        var serverId = new string('a', 64);
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var account = new McpAccountReference(Guid.NewGuid(), new(1), Guid.NewGuid(), new(new("https://example.com/mcp")));
        var source = new McpConnectionDescriptor(serverId, "Reference server", Path.GetFullPath("fixture.json"),
            new string('b', 64), account.Destination, account, 0, CustomizationScope.Kora, 1);
        return new(null!, request, new SessionWorkspaceEntry(new(request.SessionId, new(1), true), null), source,
            [
                new(McpCapabilityKind.Tool, "search", "Search", "{}"),
                new(McpCapabilityKind.Resource, "data://item", "Reference", "{}"),
                new(McpCapabilityKind.ResourceTemplate, "data://files/{value}", "Files", "{}"),
                new(McpCapabilityKind.Prompt, "review", "Review", "{}"),
            ], McpCapabilitySelection.Default, 0, DateTimeOffset.UtcNow.AddMinutes(2), new(true, true, true));
    }

    private sealed class Changes : INotifyPropertyChanged
    {
        private PropertyChangedEventHandler? changed;
        internal bool Current { get; set; } = true;
        internal int Subscribers { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { changed += value; Subscribers++; }
            remove { changed -= value; Subscribers--; }
        }
        internal void Notify() => changed?.Invoke(this, new(nameof(Current)));
    }
}