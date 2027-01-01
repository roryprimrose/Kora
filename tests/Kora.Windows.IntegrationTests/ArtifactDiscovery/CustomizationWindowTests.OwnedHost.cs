using System.Threading.Channels;

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Hosting;
using Kora.Application.Voice;
using Kora.Core.Artifacts;
using Kora.Core.Commands;
using Kora.Core.Customizations;
using Kora.Definitions.Artifacts;
using Kora.NativeUxFixture;
using Kora.Windows.Artifacts;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed partial class CustomizationWindowTests
{
    internal static NativeUxFixtureSession OwnedSession(bool syntheticVoice = false)
    {
        var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
        Directory.CreateDirectory(parent);
        return new(parent, syntheticVoice: syntheticVoice);
    }

    /// <summary>Clicks an item in the editor's Save or ⋯ menu, which must be shown and enabled.</summary>
    internal static void ChooseItemAction(CustomizationWindow window, string action)
    {
        var item = window.View.ItemAction(action);
        item.IsVisible.Should().BeTrue(action + " must be in the menu");
        item.IsEnabled.Should().BeTrue(action + " must be available");
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    /// <summary>Chooses + on a group header, names the new item in the box that opens, then chooses Create.</summary>
    internal static void AddNew(CustomizationWindow window, string group, string name)
    {
        window.UpdateLayout();
        window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Classes.Contains("content-group-add")
                && string.Equals(AutomationProperties.GetName(button), "Add to " + group, StringComparison.Ordinal))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.View.IsNamePromptVisible.Should().BeTrue("+ asks for the new item's ID first");
        window.NewName.Text = name;
        Click(window, "Create");
    }

    /// <summary>Chooses Save as copy, names the copy in the name box that opens, then confirms it.</summary>
    internal static void SaveCopyAs(CustomizationWindow window, string name)
    {
        ChooseItemAction(window, "Save as copy");
        window.View.IsNamePromptVisible.Should().BeTrue("Save as copy asks for the copy's ID first");
        window.NewName.Text = name;
        Click(window, "Save copy");
    }

    internal static void Click(Window window, string caption) => window.GetVisualDescendants().OfType<Button>()
        .Single(button => Equals(button.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    /// <summary>The Customizations window with Kora-owned instruction and prompt actions, as the app composes it.</summary>
    internal sealed class OwnedHost : IAsyncDisposable
    {
        private readonly Channel<Window> dialogs = Channel.CreateUnbounded<Window>();
        private readonly IDisposable opened;
        private readonly ArtifactCatalogue bundled;
        private readonly bool ownsCatalogue;

        private OwnedHost(NativeUxFixtureSession f, ComposerDictationService? dictation, ArtifactCatalogue? catalogue,
            LocalArtifactDirectoryPreferences? locations, LocationFolderPicker.Pick? locationFolderPicker)
        {
            F = f;
            Admission = new(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var profile = Path.Combine(f.LocalRoot, "owned-profile");
            Store = new(f, profile, Path.Combine(f.LocalRoot, "owned-user"), locations);
            Use = new(f);
            bundled = EmbeddedArtifactCatalogue.Load();
            ownsCatalogue = catalogue is null;
            Catalogue = catalogue ?? new(bundled.SourceCandidates, Use);
            Instructions = new(f);
            Prompts = new(f, ArtifactKind.Prompt);
            InstructionRevisions = new(f);
            PromptRevisions = new(f, ArtifactKind.Prompt);
            var controls = new BuiltInCommandRouter(new BuiltInCommandCatalog());
            InstructionActions = new(Instructions, Admission, InstructionRevisions, Catalogue, f.Audit, controls);
            PromptActions = new(Prompts, Admission, PromptRevisions, Catalogue, f.Audit, controls, ArtifactKind.Prompt);
            Management = new(Store, Admission, Use, Catalogue, f.Audit);
            var directories = locations ?? new LocalArtifactDirectoryPreferences(f);
            Reload = new(Catalogue, f, directories, new ArtifactDirectoryConfigurationService(directories, f.Audit),
                new McpServerConfigurationService(f, directories, profile), NullLogger<ArtifactCatalogueReloadService>.Instance,
                InstructionRevisions, Instructions, profile, PromptRevisions, Prompts, Use);
            Controller = new(f.Main, Management, new Authoring(), Catalogue, Reload, () => OwnsHost, () => 1,
                NullLogger<CustomizationWindowController>.Instance, ownedInstructions: InstructionActions,
                ownedPrompts: PromptActions, dictation: dictation, locationFolderPicker: locationFolderPicker);
            opened = Avalonia.Controls.Window.WindowOpenedEvent.AddClassHandler<Window>((view, _) =>
            {
                if (view is CustomizationWindow selected) { Window = selected; }
                else { dialogs.Writer.TryWrite(view); }
            });
            Controller.Bind();
        }

        internal NativeUxFixtureSession F { get; }
        internal InstructionControlAdmission Admission { get; }
        internal WindowsCustomizationStore Store { get; }
        internal ArtifactUsePreferences Use { get; }
        internal ArtifactCatalogue Catalogue { get; }
        internal WindowsOwnedInstructionStore Instructions { get; }
        internal WindowsOwnedInstructionStore Prompts { get; }
        internal InstructionRevisionCatalogue InstructionRevisions { get; }
        internal InstructionRevisionCatalogue PromptRevisions { get; }
        internal OwnedInstructionEditorActions InstructionActions { get; }
        internal OwnedInstructionEditorActions PromptActions { get; }
        internal CustomizationManagementService Management { get; }
        internal ArtifactCatalogueReloadService Reload { get; }
        internal CustomizationWindowController Controller { get; }
        internal CustomizationWindow? Window { get; private set; }
        internal bool OwnsHost { get; set; } = true;

        internal static OwnedHost Create(NativeUxFixtureSession f, ComposerDictationService? dictation = null,
            ArtifactCatalogue? catalogue = null, LocalArtifactDirectoryPreferences? locations = null,
            LocationFolderPicker.Pick? locationFolderPicker = null) =>
            new(f, dictation, catalogue, locations, locationFolderPicker);

        internal static string PathOf(NativeUxFixtureSession f, CustomizationKind kind, string name)
        {
            var artifact = CustomizationLayout.ArtifactKind(kind);
            return Path.Combine(f.RoamingRoot, OwnedDefinitionKind.DirectoryName(artifact), name + OwnedDefinitionKind.Extension(artifact));
        }

        internal static string Text(CustomizationKind kind, string name, string body) =>
            CustomizationLayout.Template(kind, name).Replace(kind == CustomizationKind.Prompt
                ? "Write the saved user request here." : "Write the guidance here.", body, StringComparison.Ordinal);

        /// <summary>Writes a saved Kora instruction or prompt directly, as if saved earlier, and lets Kora read it.</summary>
        internal async Task<string> Write(CustomizationKind kind, string name, string text)
        {
            var artifact = CustomizationLayout.ArtifactKind(kind);
            var store = kind == CustomizationKind.Prompt ? Prompts : Instructions;
            var result = await store.Write(name, await store.Read(name, F.Token),
                ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(text, true), artifact, "kora-profile", name), () => true, F.Token);
            result.Current.Should().NotBeNull();
            Reload.ReloadNow().Should().BeTrue();
            return PathOf(F, kind, name);
        }

        internal async Task Run(string command)
        {
            F.Main.CommandText = command;
            await F.Main.RunTypedCommand.ExecuteAsync();
            await Controller.WaitForOperation();
        }

        internal async Task<Window> NextDialog()
        {
            try { return await dialogs.Reader.ReadAsync(F.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(20), F.Token); }
            catch (TimeoutException exception)
            { throw new TimeoutException("No dialog opened. Status: " + Window?.Status.Text, exception); }
        }

        /// <summary>Clicks Save and confirms the save review, returning once the save has finished.</summary>
        internal async Task Save()
        {
            Click(Window!, "Save");
            var review = await NextDialog();
            review.Title.Should().Be("Review complete definition changes");
            Click(review, "Save");
            await Controller.WaitForOperation();
        }

        /// <summary>Turns an item's switch in the Customizations list on or off, as the user does.</summary>
        internal async Task SetSwitch(string name, bool on)
        {
            Window!.UpdateLayout();
            var toggle = Window.GetVisualDescendants().OfType<ToggleSwitch>()
                .Single(item => string.Equals(Avalonia.Automation.AutomationProperties.GetName(item), "Use " + name, StringComparison.Ordinal));
            toggle.IsChecked = on;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Controller.WaitForOperation();
        }

        internal bool IsUsable(CustomizationKind kind, string name) => Catalogue.Artifacts.Any(item =>
            item.Kind == CustomizationLayout.ArtifactKind(kind) && string.Equals(item.OwnedInstructionName, name, StringComparison.Ordinal));

        public async ValueTask DisposeAsync()
        {
            opened.Dispose();
            Controller.Dispose();
            Reload.Dispose();
            if (ownsCatalogue) { Catalogue.Dispose(); }
            bundled.Dispose();
            await Admission.DisposeAsync();
        }
    }
}
