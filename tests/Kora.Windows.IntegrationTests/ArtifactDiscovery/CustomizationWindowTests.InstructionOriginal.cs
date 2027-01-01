using System.Security.AccessControl;
using System.Security.Principal;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Hosting;
using Kora.Core.Artifacts;
using Kora.Core.Communication;
using Kora.Core.Customizations;
using Kora.Definitions.Artifacts;
using Kora.NativeUxFixture;
using Kora.Windows.Artifacts;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed partial class CustomizationWindowTests
{
    [Fact]
    public Task UserInstructionPickerCreatesOnlyInChosenLocationAndRegisteredReviewsEditAndDeleteThatFile() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            var locations = new LocalArtifactDirectoryPreferences(f);
            locations.Save(new([], [], [], [], [], [], false));
            await using var host = OwnedHost.Create(f, locations: locations);
            await host.Run("show instructions");
            var editor = host.Window!;
            async Task Add()
            {
                editor.UpdateLayout();
                editor.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("content-group-add")
                    && string.Equals(Avalonia.Automation.AutomationProperties.GetName(button), "Add to User", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await host.Controller.WaitForOperation();
                editor.View.IsNamePromptVisible.Should().BeTrue();
            }
            await Add();
            editor.View.InstructionFolder.Should().BeNull();
            editor.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "Create")).IsEnabled.Should().BeFalse();
            var profile = Path.Combine(f.LocalRoot, "owned-profile");
            var prompts = Path.Combine(profile, "Code", "User", "prompts");
            var instructions = Path.Combine(profile, "Code - Insiders", "User", "instructions");
            var custom = Path.Combine(profile, "custom-location");
            using var identity = WindowsIdentity.GetCurrent();
            foreach (var folder in new[] { prompts, instructions, custom })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
                RestrictedStorageDirectory.CreateRestrictedDirectory(folder, identity.User!);
            }
            locations.Save(new([], [instructions], [], [], [], [], false));
            await Add();
            editor.View.InstructionFolder!.Path.Should().Be(instructions);
            editor.View.InstructionFolders.IsVisible.Should().BeFalse();
            locations.Save(new([], [prompts, instructions, custom], [], [], [], [], false));
            await Add();
            var picker = editor.View.InstructionFolders;
            picker.IsVisible.Should().BeTrue();
            picker.Items.OfType<InstructionDestination>().Select(item => item.Path).Should().BeEquivalentTo(prompts, instructions, custom);
            editor.View.InstructionFolder.Should().BeNull();
            picker.SelectedItem = picker.Items.OfType<InstructionDestination>().Single(item => string.Equals(item.Path, custom, StringComparison.Ordinal));
            editor.NewName.Text = "shared-notes";
            Click(editor, "Create");
            await host.Controller.WaitForOperation();
            var path = Path.Combine(custom, "shared-notes.instructions.md");
            editor.Details.Text.Should().Contain(path);
            editor.Editor.IsReadOnly.Should().BeFalse();
            editor.View.ItemAction("Delete").IsEnabled.Should().BeFalse();
            var draft = editor.Editor.Text + "\nFirst guidance.";
            editor.Editor.Text = draft;
            Click(editor, "Save");
            var review = await host.NextDialog();
            review.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Contain(path).And.Contain(draft);
            Click(review, "Cancel");
            await host.Controller.WaitForOperation();
            editor.Editor.Text.Should().Be(draft);
            File.Exists(path).Should().BeFalse();
            locations.Save(new([], [prompts, instructions], [], [], [], [], false));
            await host.Save();
            editor.Editor.Text.Should().Be(draft);
            File.Exists(path).Should().BeFalse();
            locations.Save(new([], [prompts, instructions, custom], [], [], [], [], false));
            await host.Save();
            (await File.ReadAllTextAsync(path, f.Token)).Should().Be(draft);
            var source = (await host.Store.List(f.Token)).Single(item => string.Equals(item.Location, path, StringComparison.Ordinal));
            source.Scope.Should().Be(CustomizationScope.User);
            host.Catalogue.SourceCandidates.Should().Contain(item => string.Equals(item.UseControlId, source.Id, StringComparison.Ordinal));
            editor.Editor.IsReadOnly.Should().BeTrue();
            editor.View.ItemAction("Delete").IsEnabled.Should().BeFalse();
            var more = (MenuFlyout)editor.View.DocumentPanel.MoreFlyout!;
            var register = more.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Review original registration"));
            register.IsVisible.Should().BeTrue();
            register.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Click(await host.NextDialog(), "Register exact original");
            await host.Controller.WaitForOperation();
            editor.Editor.IsReadOnly.Should().BeFalse();
            editor.Editor.Text += "\nChanged.";
            await host.Save();
            (await File.ReadAllTextAsync(path, f.Token)).Should().Be(draft + "\nChanged.");
            var unrelated = Path.Combine(custom, "unrelated.txt");
            await File.WriteAllTextAsync(unrelated, "keep", f.Token);
            editor.Editor.Text += "\nUnsaved.";
            async Task Delete(string decision)
            {
                ChooseItemAction(editor, "Delete");
                Click(await host.NextDialog(), "Continue deletion");
                var confirmation = await host.NextDialog();
                confirmation.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Contain(path).And.Contain("Other applications");
                File.Exists(path).Should().BeTrue();
                Click(confirmation, decision);
                await host.Controller.WaitForOperation();
                editor.Editor.Text.Should().EndWith("Unsaved.");
            }
            await Delete("Cancel");
            File.Exists(path).Should().BeTrue();
            await Delete("Delete instruction file");
            File.Exists(path).Should().BeFalse(editor.Status.Text);
            host.Store.IsInstructionRegistered(source).Should().BeFalse();
            (await host.Store.List(f.Token)).Should().NotContain(source);
            host.Catalogue.SourceCandidates.Should().NotContain(item => string.Equals(item.UseControlId, source.Id, StringComparison.Ordinal));
            (await File.ReadAllTextAsync(unrelated, f.Token)).Should().Be("keep");
            Directory.GetFiles(prompts).Should().BeEmpty();
            Directory.GetFiles(instructions).Should().BeEmpty();
        });

    [Theory]
    [InlineData("complete")]
    [InlineData("unavailable")]
    [InlineData("verbatim")]
    [InlineData("changed")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("forbidden")]
    [InlineData("cancel")]
    public Task InstructionOriginalVoiceUsesLocalOverviewAndOneConfirmThenSeparateSaveAndWithdrawal(string state) =>
        HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent, syntheticVoice: true);
            var speech = new SelectedSourceSpeech();
            f.SpeechOverride = speech;
            var calls = new OriginalCallState();
            await f.InitializeAsync(null, callState: calls);
            f.Main.BindVoiceOwnershipGate(() => true);
            await f.Main.SetVoiceConsentAsync(true);
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var profile = Path.Combine(f.LocalRoot, "voice-original-profile");
            var directory = Path.Combine(profile, "Code", "User", "prompts");
            var user = Path.GetDirectoryName(directory)!;
            Directory.CreateDirectory(Path.GetDirectoryName(user)!);
            using var identity = WindowsIdentity.GetCurrent();
            var owner = identity.User ?? throw new InvalidOperationException("Fixture owner unavailable.");
            RestrictedStorageDirectory.CreateRestrictedDirectory(user, owner);
            RestrictedStorageDirectory.CreateRestrictedDirectory(directory, owner);
            var path = Path.Combine(directory, "example.instructions.md");
            var text = CustomizationLayout.Template(CustomizationKind.Instruction, "example") + "\nPRIVATE EXACT GUIDANCE.\n";
            WindowsOwnedInstructionStoreTests.WriteOwnedFile(path, ArtifactFileDocument.Encode(text, true));
            var store = new WindowsCustomizationStore(f, profile, Path.Combine(f.LocalRoot, "voice-original-user"));
            var use = new ArtifactUsePreferences(f);
            using var bundled = EmbeddedArtifactCatalogue.Load();
            using var catalogue = new ArtifactCatalogue(bundled.SourceCandidates, use);
            var audit = new DeletionAudit(f.Audit);
            var management = new CustomizationManagementService(store, admission, use, catalogue, audit);
            var directories = new LocalArtifactDirectoryPreferences(f);
            using var reload = new ArtifactCatalogueReloadService(catalogue, f, directories,
                new ArtifactDirectoryConfigurationService(directories, f.Audit), new McpServerConfigurationService(f, directories, profile),
                NullLogger<ArtifactCatalogueReloadService>.Instance, profileRoamingRoot: profile, use: use);
            var authoring = new OriginalOverviewAuthoring(state);
            var ownership = 1L;
            using var controller = new CustomizationWindowController(f.Main, management, authoring, catalogue, reload,
                () => true, () => ownership, NullLogger<CustomizationWindowController>.Instance);
            CustomizationWindow? editor = null;
            var next = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((view, _) =>
            {
                if (view is CustomizationWindow selected) { editor = selected; }
                else { next.TrySetResult(view); }
            });
            controller.Bind();
            f.Main.CommandText = "edit example instruction";
            await f.Main.RunTypedCommand.ExecuteAsync();
            var source = (await store.List(f.Token)).Single(item => item.Kind == CustomizationKind.Instruction && item.Scope == CustomizationScope.User);
            use.SetDisabled(source.Id, true);
            async Task Say(string command)
            {
                await f.Main.BeginPushToTalkAsync();
                f.Voice.IsListening.Should().BeTrue(f.Main.ListeningStatus);
                await f.Main.EndPushToTalkAsync();
                f.Voice.PublishTranscript(f.Main.AssistantName + ", " + command);
            }
            async Task<Window> Review()
            {
                Window result;
                try { result = await next.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token); }
                catch (TimeoutException exception)
                {
                    throw new TimeoutException("Instruction review did not open. Transcript=" + f.Main.Transcript
                        + "; status=" + editor!.Status.Text + "; authoring calls=" + authoring.Calls, exception);
                }
                next = new(TaskCreationOptions.RunContinuationsAsynchronously);
                return result;
            }
            if (state is "forbidden") { f.Main.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
            var readback = state is "unavailable" or "verbatim" or "forbidden" ? Task.CompletedTask : WaitForSpokenReview(f, speech, 1);
            await Say("register this instruction original");
            if (state is "unavailable" or "verbatim")
            {
                await authoring.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                await controller.WaitForOperation();
                next.Task.IsCompleted.Should().BeFalse();
                editor!.Status.Text.Should().Be("The customization operation did not finish. Its result may be uncertain. Inspect the current item and any destination before a fresh review; no completion or undo is confirmed.");
            }
            else
            {
                var review = await Review();
                await readback;
                store.IsInstructionRegistered(source).Should().BeFalse();
                use.IsDisabled(source.Id).Should().BeTrue();
                speech.Spoken.Should().NotContain(spoken => spoken.Contains("PRIVATE EXACT GUIDANCE", StringComparison.Ordinal));
                if (state is not "forbidden")
                {
                    speech.Spoken.Single().Should().Contain("Guidance for responding to requests")
                        .And.Contain(path).And.Contain("other applications").And.Contain("turns it on");
                }
                if (state is "changed") { await File.AppendAllTextAsync(path, "\nExternal.", f.Token); }
                if (state is "owner") { ownership++; }
                if (state is "call") { calls.Set(CallState.Active); await f.Main.PrivacyClosureTask; }
                if (state is "privacy")
                { f.Main.CloseForObservedPrivacyEvent("Synthetic overview privacy change", hidePresentation: true); await f.Main.PrivacyClosureTask; }
                var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void ObserveReply(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (args.PropertyName is nameof(Kora.Application.ViewModels.MainViewModel.Transcript)
                        && f.Main.Transcript.Contains("reply refused", StringComparison.Ordinal)) { refused.TrySetResult(); }
                }
                f.Main.PropertyChanged += ObserveReply;
                try
                {
                    if (state is "forbidden" or "owner")
                    {
                        await Say("Register and enable exact original");
                        await refused.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                        store.IsInstructionRegistered(source).Should().BeFalse();
                        Choose(review, "Cancel");
                    }
                    else if (state is "cancel") { await Say("Cancel customization review"); }
                    else if (state is not ("call" or "privacy")) { await Say("Register and enable exact original"); }
                }
                finally { f.Main.PropertyChanged -= ObserveReply; }
                await controller.WaitForOperation();
            }
            if (state is not "complete")
            {
                store.IsInstructionRegistered(source).Should().BeFalse();
                use.IsDisabled(source.Id).Should().BeTrue();
                if (state is "changed")
                {
                    (await File.ReadAllBytesAsync(path, f.Token)).Should()
                        .Equal(ArtifactFileDocument.Encode(text + "\nExternal.", true));
                }
                audit.Events.Should().NotContain(entry => entry.ActionId == "definition.instruction.register-original"
                    && entry.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
                return;
            }
            store.IsInstructionRegistered(source).Should().BeTrue();
            use.IsDisabled(source.Id).Should().BeFalse("the same spoken confirmation registers and enables");
            editor!.Editor.Text.Should().Be(text);
            var proposed = text + "\nPRIVATE PROPOSED GUIDANCE.";
            editor.Editor.Text = proposed;
            readback = WaitForSpokenReview(f, speech, 2);
            await Say("save this instruction original");
            await Review();
            await readback;
            (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(text, true));
            await Say("Save");
            await controller.WaitForOperation();
            (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(proposed, true));
            readback = WaitForSpokenReview(f, speech, 3);
            await Say("withdraw this instruction registration");
            await Review();
            await readback;
            store.IsInstructionRegistered(source).Should().BeTrue();
            await Say("Withdraw and clear");
            await controller.WaitForOperation();
            store.IsInstructionRegistered(source).Should().BeFalse();
            editor.Editor.Text.Should().BeEmpty();
            speech.Spoken.Should().NotContain(spoken => spoken.Contains("PRIVATE", StringComparison.Ordinal));
            authoring.Calls.Should().Be(3);
            audit.Events.Where(entry => entry.ActionId is "definition.instruction.register-original"
                or "definition.instruction.withdraw-original" or "definition.use.allow" or "definition.source.save")
                .Should().OnlyContain(entry => entry.Initiator == Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);
        });

    private sealed class OriginalOverviewAuthoring(string state) : ICustomizationAuthoring
    {
        internal int Calls { get; private set; }
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<CustomizationVoiceIntent> Interpret(CustomizationVoiceContext context, string requestText,
            Func<bool> eligible, CancellationToken token) => throw new InvalidOperationException("No intent routing is admitted.");
        public async Task<CustomizationAuthoringResult> Refine(CustomizationSource source, IReadOnlyList<CustomizationFile> files,
            CustomizationAuthoringContext context, string requestText, Func<bool> eligible, CancellationToken token,
            Func<CancellationToken, Task>? validateSource = null)
        {
            Calls++;
            Started.TrySetResult();
            context.Mode.Should().Be(CustomizationAuthoringMode.Discuss);
            validateSource.Should().NotBeNull();
            await validateSource!(token);
            if (state is "unavailable") { throw new InvalidOperationException("The local model is unavailable. Choose an installed local model in Settings or use the native registration review."); }
            return new CustomizationAuthoringResult(state is "verbatim" ? files.Single().Text
                : "Guidance for responding to requests.", files);
        }
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("privacy")]
    [InlineData("withdraw")]
    [InlineData("spoken")]
    [InlineData("owner")]
    [InlineData("call")]
    public Task PersonalOriginalRequiresRegistrationAndSeparateSaveWithDirtyConflictRecovery(string state) => HeadlessSession.RunAsync(async () =>
    {
        var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
        Directory.CreateDirectory(parent);
        using var f = new NativeUxFixtureSession(parent, syntheticVoice: state is "spoken");
        var speech = new SelectedSourceSpeech();
        if (state is "spoken") { f.SpeechOverride = speech; }
        var calls = new OriginalCallState();
        await f.InitializeAsync(null, callState: calls);
        if (state is "spoken")
        { f.Main.BindVoiceOwnershipGate(() => true); await f.Main.SetVoiceConsentAsync(true); }
        await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
        var profile = Path.Combine(f.LocalRoot, "personal-editor-profile");
        var directory = Path.Combine(profile, "Code", "User", "prompts");
        var userDirectory = Path.GetDirectoryName(directory)!;
        Directory.CreateDirectory(Path.GetDirectoryName(userDirectory)!);
        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.User ?? throw new InvalidOperationException("The private fixture owner is unavailable.");
        RestrictedStorageDirectory.CreateRestrictedDirectory(userDirectory, owner);
        RestrictedStorageDirectory.CreateRestrictedDirectory(directory, owner);
        var path = Path.Combine(directory, "example.instructions.md");
        var original = CustomizationLayout.Template(CustomizationKind.Instruction, "example").Replace("\n", "\r\n", StringComparison.Ordinal);
        WindowsOwnedInstructionStoreTests.WriteOwnedFile(path, ArtifactFileDocument.Encode(original, true));
        // Inventory also pins the editor User directory as an MCP root.
        foreach (var inventoryDirectory in new[] { userDirectory, directory })
        {
            var security = new DirectoryInfo(inventoryDirectory).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
            security.GetOwner(typeof(SecurityIdentifier)).Should().Be(owner);
            security.AreAccessRulesProtected.Should().BeTrue();
        }
        new FileInfo(path).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))
            .Should().Be(owner);
        var store = new WindowsCustomizationStore(f, profile, Path.Combine(f.LocalRoot, "personal-user-profile"));
        var use = new ArtifactUsePreferences(f);
        using var catalogue = EmbeddedArtifactCatalogue.Load();
        var management = new CustomizationManagementService(store, admission, use, catalogue, f.Audit);
        var directories = new LocalArtifactDirectoryPreferences(f);
        using var reload = new ArtifactCatalogueReloadService(catalogue, f, directories,
            new ArtifactDirectoryConfigurationService(directories, f.Audit), new McpServerConfigurationService(f, directories, profile),
            NullLogger<ArtifactCatalogueReloadService>.Instance, profileRoamingRoot: profile);
        var authoring = new Authoring();
        var ownsHost = true;
        long ownerRevision = 1;
        using var controller = new CustomizationWindowController(f.Main, management, authoring, catalogue, reload,
            () => ownsHost, () => ownerRevision, NullLogger<CustomizationWindowController>.Instance);
        CustomizationWindow? editor = null;
        var next = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((view, _) =>
        {
            if (view is CustomizationWindow selected) { editor = selected; }
            else { next.TrySetResult(view); }
        });
        void Choose(Window view, string caption) => view.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ToggleSwitch UseSwitch(CustomizationSource item) => editor!.GetLogicalDescendants().OfType<Grid>()
            .Single(row => row.Children.OfType<Button>().Any(button => button.Content is StackPanel panel
                && panel.Children.OfType<TextBlock>().Any(label => string.Equals(label.Text, item.Location, StringComparison.Ordinal))))
            .Children.OfType<ToggleSwitch>().Single();
        async Task SwitchUse(CustomizationSource item, bool enabled)
        {
            var toggle = UseSwitch(item);
            toggle.IsChecked = enabled;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await controller.WaitForOperation();
        }
        async Task<Window> BeginReview(string caption)
        {
            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Choose(editor!, caption);
            return await next.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
        }
        controller.Bind();
        f.Main.CommandText = "edit example instruction";
        await f.Main.RunTypedCommand.ExecuteAsync();
        editor.Should().NotBeNull();
        editor!.Editor.IsReadOnly.Should().BeTrue();
        editor.Editor.Text.Should().BeEmpty();
        editor.Status.Text.Should().Contain("Nothing in the original has been read. Read-only registration is not permission to edit.");
        var selectedSource = (await store.List(f.Token)).Single(source => source.Kind == CustomizationKind.Instruction && source.Scope == CustomizationScope.User);
        var registration = await BeginReview("Review original registration");
        registration.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Contain(path).And.Contain("does NOT approve a write");
        Choose(registration, "Cancel");
        await controller.WaitForOperation();
        store.IsInstructionRegistered(selectedSource).Should().BeFalse();
        editor.Editor.Text.Should().BeEmpty();
        registration = await BeginReview("Review original registration");
        Choose(registration, "Register exact original");
        await controller.WaitForOperation();
        editor.Editor.IsReadOnly.Should().BeFalse();
        editor.Editor.Text.Should().Be(original);
        var proposed = original + "\r\nExact retained draft.";
        editor.Editor.Text = proposed;
        var saveReview = await BeginReview("Save");
        saveReview.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Contain(path).And.Contain(original).And.Contain(proposed);
        if (state is "privacy" or "owner" or "call")
        {
            if (state is "owner")
            {
                ownsHost = false; ownerRevision++;
                Choose(saveReview, "Save");
                await controller.WaitForOperation();
                (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(original, true));
                controller.Dispose();
            }
            else if (state is "call") { calls.Set(CallState.Active); }
            else { f.Main.CloseForObservedPrivacyEvent("Synthetic profile-original privacy closure", hidePresentation: true); }
            await f.Main.PrivacyClosureTask;
            await controller.WaitForOperation();
            editor.Editor.Text.Should().BeEmpty();
            editor.IsVisible.Should().BeFalse();
            store.IsInstructionRegistered(selectedSource).Should().BeFalse();
            (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(original, true));
            return;
        }
        Choose(saveReview, "Cancel");
        await controller.WaitForOperation();
        editor.Editor.Text.Should().Be(proposed);
        (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(original, true));
        if (state is "withdraw")
        {
            var withdrawal = await BeginReview("Withdraw original registration");
            Choose(withdrawal, "Withdraw and clear");
            await controller.WaitForOperation();
            store.IsInstructionRegistered(selectedSource).Should().BeFalse();
            editor.Editor.Text.Should().BeEmpty();
            editor.Editor.IsReadOnly.Should().BeTrue();
            (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(original, true));
        }
        else
        {
            var external = original + "\r\nExternal source.";
            await File.WriteAllBytesAsync(path, ArtifactFileDocument.Encode(external, true), f.Token);
            saveReview = await BeginReview("Save");
            Choose(saveReview, "Save");
            await controller.WaitForOperation();
            editor.Editor.Text.Should().Be(proposed);
            editor.Status.Text.Should().Be("The customization operation did not finish. Its result may be uncertain. Inspect the current item and any destination before a fresh review; no completion or undo is confirmed.");
            (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(external, true));
            var comparison = await BeginReview("Compare external");
            comparison.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Contain(external).And.Contain(proposed);
            if (state is "spoken")
            {
                await SayItemDecision(f, "Keep draft");
                await WaitForSpokenReview(f, speech, 1);
            }
            else { Choose(comparison, "Keep draft"); }
            await controller.WaitForOperation();
            editor.Editor.Text.Should().Be(proposed);
            comparison = await BeginReview("Compare external");
            await File.WriteAllBytesAsync(path, ArtifactFileDocument.Encode(external + "\r\nChanged again.", true), f.Token);
            Choose(comparison, "Rebase complete draft");
            await controller.WaitForOperation();
            editor.Status.Text.Should().Be("The customization operation did not finish. Its result may be uncertain. Inspect the current item and any destination before a fresh review; no completion or undo is confirmed.");
            editor.Editor.Text.Should().Be(proposed);
            comparison = await BeginReview("Compare external");
            if (state is "spoken")
            {
                await SayItemDecision(f, "Rebase complete draft");
                await WaitForSpokenReview(f, speech, 2);
                speech.Spoken.Should().OnlyContain(summary => !summary.Contains(path, StringComparison.Ordinal)
                    && !summary.Contains("Exact retained draft.", StringComparison.Ordinal)
                    && !summary.Contains("External source.", StringComparison.Ordinal));
            }
            else { Choose(comparison, "Rebase complete draft"); }
            await controller.WaitForOperation();
            editor.Status.Text.Should().Contain("Nothing written or enabled");
            saveReview = await BeginReview("Save");
            Choose(saveReview, "Save");
            await controller.WaitForOperation();
            editor.Status.Text.Should().Contain("Saved.");
            (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(proposed, true));
            use.IsDisabled(selectedSource.Id).Should().BeTrue("saving keeps the switch as it was, and this item was off");
            UseSwitch(selectedSource).IsChecked.Should().BeFalse();
            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await SwitchUse(selectedSource, true);
            next.Task.IsCompleted.Should().BeFalse("the switch is the confirmation, so no review opens");
            use.IsDisabled(selectedSource.Id).Should().BeFalse(editor.Status.Text);
            UseSwitch(selectedSource).IsChecked.Should().BeTrue();
            editor.Editor.Text.Should().Be(proposed, "switching use keeps the open draft");
            await SwitchUse(selectedSource, false);
            use.IsDisabled(selectedSource.Id).Should().BeTrue();
            UseSwitch(selectedSource).IsChecked.Should().BeFalse();
            editor.Editor.Text += "\r\nUnsent.";
            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var close = controller.PrepareClose();
            var dirty = await next.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
            Choose(dirty, "Cancel");
            (await close).Should().BeFalse();
            editor.Editor.Text.Should().EndWith("Unsent.");
        }
        authoring.Calls.Should().Be(0);
        authoring.InterpretCalls.Should().Be(0);
    });

    private sealed class OriginalCallState : ICallStateService
    {
        public event EventHandler<CallStateChangedEventArgs>? StateChanged;
        public CallState CurrentState { get; private set; } = CallState.Clear;
        internal void Set(CallState state)
        {
            CurrentState = state;
            StateChanged?.Invoke(this, new(state));
        }
    }
}