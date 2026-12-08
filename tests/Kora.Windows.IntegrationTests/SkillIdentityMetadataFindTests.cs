using System.Text;

using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Controls;
using Kora.Core.Skills;
using Kora.Definitions.Skills;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SkillIdentityMetadataFindTests
{
    private static readonly string[] SharedAbsentQueries = ["BodyOnlySecret", "HiddenOnlySecret", "missing"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ActivatedFindUsesOnlyTheFocusedSharedSkillIdentityAndRetiresWithItsCatalogue(bool hosted) =>
        HeadlessSession.RunAsync(async () =>
        {
            var speech = new ExternalBrowserTests.BrowserSpeech();
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true)
            { SpeechOverride = speech };
            await native.InitializeAsync();
            await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
            using var controller = new SharedSkillSourcesWindowController(native.Main, native.SharedSkills, static () => true,
                NullLogger<SharedSkillSourcesWindowController>.Instance);
            var shell = new Window { Width = 1000, Height = 1000 };
            if (hosted) { controller.BindWorkbench(() => shell, view => { shell.Content = view; shell.Show(); }); }
            controller.TryOpen(static () => true, refresh: false).Should().BeTrue();
            var view = controller.View!;
            try
            {
                HeadlessSession.SetActivation(view.Owner, true);
                var source = new SharedSkillSource(Guid.NewGuid(), ".copilot\\skills", new string('A', 48));
                var bytes = Encoding.UTF8.GetBytes("---\nname: example\nversion: 1.0.0\ndescription: Example\n---\nBodyOnlySecret");
                var snapshot = SharedSkillSnapshot.Parse(source.Id, "example\\SKILL.md", bytes, true, ["HiddenOnlySecret.ps1"]);
                view.SetSources([source]);
                view.SelectSource(1);
                view.SetCatalogue(new(source, [snapshot]));
                var pane = view.FindControl<IdentityMetadataFindPane>("IdentityFind")!;
                Query(pane).Focus().Should().BeTrue();
                await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find text example");
                var first = Status(pane).Text;
                Match(pane).IsFocused.Should().BeTrue();
                await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find next match");
                Status(pane).Text.Should().NotBe(first);
                await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find previous match");
                Status(pane).Text.Should().Be(first);
                await ClipboardLiteralFindWindowTests.SendFindVoice(native, "clear find");
                Query(pane).Text.Should().BeEmpty();
                view.FindControl<TextBox>("SharedQuery")!.Focus().Should().BeTrue();
                await ExternalBrowserTests.SendBrowserVoice(native, native.Main.AssistantName + ", find text private-not-a-query");
                native.Main.Transcript.Should().StartWith("Literal Find refused");
                Query(pane).Text.Should().BeEmpty();
                Query(pane).Focus().Should().BeTrue();
                foreach (var literal in SharedAbsentQueries)
                {
                    await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find text " + literal);
                    Status(pane).Text.Should().StartWith("No literal match");
                }
                view.SelectedSource.Should().BeSameAs(source);
                view.SelectedPackage.Should().BeSameAs(snapshot);
                speech.Text.Should().NotContain("BodyOnlySecret").And.NotContain("HiddenOnlySecret").And.NotContain("example");
                view.SetBusy(true);
                await ExternalBrowserTests.SendBrowserVoice(native, native.Main.AssistantName + ", find next match");
                native.Main.Transcript.Should().StartWith("Literal Find refused");
                AssertRetired(pane);
                view.Close();
                Query(pane).IsEnabled.Should().BeFalse();
            }
            finally { view.Close(); shell.Close(); }
        });

    [WindowsFact]
    public async Task SharedFindExcludesBodyAndUninspectedEntriesAndRetiresAtEveryOperationBoundary()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var calls = 0;
            Task Callback() { calls++; return Task.CompletedTask; }
            var window = new SharedSkillSourcesWindow(Callback, Callback, Callback, Callback, Callback, () => true);
            window.Show();
            try
            {
                var source = new SharedSkillSource(Guid.NewGuid(), ".copilot\\skills", new string('A', 48));
                var bytes = Encoding.UTF8.GetBytes("---\nname: example\nversion: 1.0.0\ndescription: Example\n---\nBodyOnlySecret");
                var snapshot = SharedSkillSnapshot.Parse(source.Id, "example\\SKILL.md", bytes, true, ["HiddenOnlySecret.ps1"]);
                var catalogue = new SharedSkillCatalogue(source, [snapshot]);
                window.SetSources([source]);
                window.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                window.SetCatalogue(catalogue);
                var pane = window.FindControl<IdentityMetadataFindPane>("IdentityFind")!;
                var identity = window.FindControl<TextBlock>("SharedIdentity")!.Text!;
                foreach (var query in SharedAbsentQueries)
                {
                    Find(pane, query);
                    Status(pane).Text.Should().StartWith("No literal match");
                }
                Find(pane, "SKILL.md");
                Match(pane).Text.Should().Be("SKILL.md");
                identity.Should().Contain("SKILL.md");
                AssertPrivateInteraction(pane);
                foreach (var retire in new Action[]
                {
                    () => window.SetBusy(true),
                    () => window.SetWithdrawalBusy(true),
                    () => window.ClearCatalogue(),
                    () => window.SetCatalogue(catalogue),
                    () => window.SetSources([source]),
                    () => window.FindControl<TextBox>("SharedQuery")!.Text = "edit",
                    () => window.FindControl<ComboBox>("SharedOrder")!.SelectedIndex = 1,
                    () => window.FindControl<ComboBox>("SharedFilter")!.SelectedIndex = 1,
                    () => Click(window, "SearchSharedPackages"),
                    () => window.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = -1,
                })
                {
                    window.SetBusy(false);
                    window.SetSources([source]);
                    window.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                    window.SetCatalogue(catalogue);
                    Find(pane, "SKILL.md");
                    retire();
                    // Replacement catalogues may select a new snapshot; old query/match never survives.
                    Query(pane).Text.Should().BeEmpty();
                    Match(pane).Text.Should().BeEmpty();
                    Status(pane).Text.Should().BeEmpty();
                    window.SetBusy(false);
                    window.SetWithdrawalBusy(false);
                }
                window.SetSources([source]);
                window.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                window.SetBusy(true);
                window.SetCatalogue(catalogue);
                window.SetBusy(false);
                window.FindControl<ComboBox>("SharedPackageSelector")!.SelectedIndex.Should().Be(-1);
                AssertRetired(pane);
                window.FindControl<ComboBox>("SharedPackageSelector")!.SelectedIndex = 0;
                Find(pane, "SKILL.md");
                Match(pane).Text.Should().Be("SKILL.md");
                window.ClearPrivateContent();
                AssertRetired(pane);
                window.Close();
                AssertRetired(pane);
                calls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    private static void AssertPrivateInteraction(IdentityMetadataFindPane pane)
    {
        foreach (var name in new[] { "IdentityFindQuery", "IdentityFindFirst", "IdentityFindNext",
            "IdentityFindPrevious", "IdentityFindClear", "IdentityFindStatus", "IdentityFindLocation", "IdentityFindMatch" })
        {
            ControlAutomationPeer.CreatePeerForElement(pane.FindControl<Control>(name)!)!.GetName().Should().NotBeNullOrEmpty();
        }
        Query(pane).IsUndoEnabled.Should().BeFalse();
        foreach (var transfer in new[] { TextBox.CopyingToClipboardEvent, TextBox.CuttingToClipboardEvent, TextBox.PastingFromClipboardEvent })
        {
            var args = new RoutedEventArgs(transfer);
            Query(pane).RaiseEvent(args);
            args.Handled.Should().BeTrue();
        }
        foreach (var invalid in new[] { "", "\n", "\u200b", new string('x', 257), new string('界', 171), new string('\ud800', 1) })
        {
            Find(pane, invalid);
            Status(pane).Text.Should().StartWith("Enter a nonempty, single-line Find query")
                .And.Contain("Nothing was shortened.");
            Match(pane).IsVisible.Should().BeFalse();
        }
        Query(pane).Text = " ";
        Query(pane).Focus();
        Query(pane).RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Match(pane).Text.Should().Be(" ");
        var first = Status(pane).Text;
        pane.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F3 });
        Status(pane).Text.Should().NotBe(first);
        pane.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F3, KeyModifiers = KeyModifiers.Shift });
        Status(pane).Text.Should().Be(first);
        pane.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
        Query(pane).Text.Should().BeEmpty();
        Match(pane).Text.Should().BeEmpty();
        Status(pane).Text.Should().BeEmpty();
        pane.FindControl<TextBlock>("IdentityFindLocation")!.Text.Should().BeEmpty();
        Query(pane).Text = " ";
        Click(pane, "IdentityFindFirst");
        Click(pane, "IdentityFindClear");
        Query(pane).Text.Should().BeEmpty();
    }

    private static void AssertRetired(IdentityMetadataFindPane pane)
    {
        Query(pane).Text = "stale private query";
        Click(pane, "IdentityFindFirst");
        Click(pane, "IdentityFindNext");
        Click(pane, "IdentityFindPrevious");
        Click(pane, "IdentityFindClear");
        Query(pane).Text.Should().BeEmpty();
        Query(pane).IsEnabled.Should().BeFalse();
        Match(pane).Text.Should().BeEmpty();
        Status(pane).Text.Should().BeEmpty();
    }

    private static void Find(IdentityMetadataFindPane pane, string query)
    {
        Query(pane).Text = query;
        Click(pane, "IdentityFindFirst");
    }

    private static TextBox Query(IdentityMetadataFindPane pane) => pane.FindControl<TextBox>("IdentityFindQuery")!;
    private static TextBlock Match(IdentityMetadataFindPane pane) => pane.FindControl<TextBlock>("IdentityFindMatch")!;
    private static TextBlock Status(IdentityMetadataFindPane pane) => pane.FindControl<TextBlock>("IdentityFindStatus")!;
    private static void Click(Control owner, string name) =>
        (owner switch
        {
            SharedSkillSourcesWindow adapter => adapter.FindControl<Button>(name),
            _ => owner.FindControl<Button>(name),
        })!
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
