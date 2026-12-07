using Avalonia.Controls;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Artifacts;
using Kora.Core.Customizations;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

// Kora-owned instructions and prompts edited in the Customizations window: Save / Save as copy and the item's ⋯ menu.
public sealed partial class CustomizationWindowTests
{
    private static readonly string[] SpokenOwnedMutationAuditActions = ["definition.instruction.rename", "definition.instruction.save"];
    [Fact]
    public Task NativeRenameAndRestoreAcceptExactSpokenAnswersAndAuditTheFinalAnswerChannel() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession(syntheticVoice: true);
            var speech = new SelectedSourceSpeech();
            f.SpeechOverride = speech;
            await f.InitializeAsync();
            f.Main.BindVoiceOwnershipGate(() => true);
            await f.Main.SetVoiceConsentAsync(true);
            await using var host = OwnedHost.Create(f);
            var path = await host.Write(CustomizationKind.Instruction, "example",
                OwnedHost.Text(CustomizationKind.Instruction, "example", "PRIVATE FIRST BODY."));
            await host.Run("instructions edit example");
            var window = host.Window!;
            ChooseItemAction(window, "Rename");
            window.View.RenameInput.Text = "renamed";
            Click(window, "Rename");
            var rename = await host.NextDialog();
            await SayItemDecision(f, "Rename");
            await WaitForSpokenReview(f, speech, 1);
            await host.Controller.WaitForOperation();
            rename.IsVisible.Should().BeFalse();
            File.Exists(path).Should().BeFalse(window.Status.Text);
            path = OwnedHost.PathOf(f, CustomizationKind.Instruction, "renamed");
            File.ReadAllText(path).Should().Contain("PRIVATE FIRST BODY.");
            window.Editor.Text = window.Editor.Text!.Replace("PRIVATE FIRST BODY.", "PRIVATE SECOND BODY.", StringComparison.Ordinal);
            await host.Save();
            var second = File.ReadAllBytes(path);
            window.Editor.Text += "\nPRIVATE UNSENT BODY.";
            ChooseItemAction(window, "Restore previous version");
            var dirty = await host.NextDialog();
            await SayItemDecision(f, "Discard my changes");
            await WaitForSpokenReview(f, speech, 2);
            var preview = await host.NextDialog();
            dirty.IsVisible.Should().BeFalse();
            File.ReadAllBytes(path).Should().Equal(second);
            await SayItemDecision(f, "Continue");
            await WaitForSpokenReview(f, speech, 3);
            var confirm = await host.NextDialog();
            preview.IsVisible.Should().BeFalse();
            File.ReadAllBytes(path).Should().Equal(second, "preview consent is not save permission");
            await SayItemDecision(f, "Confirm save");
            await WaitForSpokenReview(f, speech, 4);
            await host.Controller.WaitForOperation();
            File.ReadAllText(path).Should().Contain("PRIVATE FIRST BODY.").And.NotContain("PRIVATE SECOND BODY.")
                .And.NotContain("PRIVATE UNSENT BODY.");
            speech.Spoken.Should().HaveCount(4).And.OnlyContain(text => !text.Contains("PRIVATE", StringComparison.Ordinal));
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi, async () =>
            {
                foreach (var action in SpokenOwnedMutationAuditActions)
                {
                    var audit = await f.Evidence.QueryAsync(new()
                    { Source = Kora.Core.Diagnostics.EvidenceSource.Audit, ActionId = action }, null, f.Token);
                    audit.Records.Should().HaveCount(2).And.OnlyContain(record => record.Audit!.Initiator
                        == Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);
                }
            });
        });

    private static async Task SayItemDecision(Kora.NativeUxFixture.NativeUxFixtureSession f, string label)
    {
        await f.Main.BeginPushToTalkAsync();
        f.Voice.IsListening.Should().BeTrue(f.Main.ListeningStatus);
        await f.Main.EndPushToTalkAsync();
        f.Voice.PublishTranscript(f.Main.AssistantName + ", " + label);
    }

    [Theory]
    [InlineData(CustomizationKind.Instruction)]
    [InlineData(CustomizationKind.Prompt)]
    public Task OwnedSaveVoiceReviewsSpeakMetadataAndWriteOnlyAfterTheSeparateReply(CustomizationKind kind) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession(syntheticVoice: true);
            var speech = new SelectedSourceSpeech();
            f.SpeechOverride = speech;
            await f.InitializeAsync();
            f.Main.BindVoiceOwnershipGate(() => true);
            await f.Main.SetVoiceConsentAsync(true);
            await using var host = OwnedHost.Create(f);
            var word = kind == CustomizationKind.Prompt ? "prompts" : "instructions";
            await host.Run(word + " create example");
            host.Window!.Editor.Text += "\nPRIVATE PROPOSED CONTENT.";
            var path = OwnedHost.PathOf(f, kind, "example");
            async Task Say(string choice)
            {
                await f.Main.BeginPushToTalkAsync();
                f.Voice.IsListening.Should().BeTrue(f.Main.ListeningStatus);
                await f.Main.EndPushToTalkAsync();
                f.Voice.PublishTranscript(f.Main.AssistantName + ", " + choice);
            }
            var readback = WaitForSpokenReview(f, speech, 1);
            await Say(word + " save");
            var review = await host.NextDialog();
            await readback;
            review.Title.Should().Be("Review complete definition changes");
            speech.Spoken.Should().ContainSingle();
            speech.Spoken.Single().Should().Contain(path).And.Contain("Scope: Kora")
                .And.NotContain("PRIVATE PROPOSED CONTENT");
            File.Exists(path).Should().BeFalse();
            await Say("Save");
            await host.Controller.WaitForOperation();
            File.ReadAllText(path).Should().Contain("PRIVATE PROPOSED CONTENT.");
            host.Window.Status.Text.Should().Be("Saved. Its switch is unchanged. Saving doesn't run anything.");
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(Kora.Core.Hosting.RequestOrigin.LocalUi, async () =>
            {
                var audit = await f.Evidence.QueryAsync(new()
                {
                    Source = Kora.Core.Diagnostics.EvidenceSource.Audit,
                    ActionId = "definition.source.save",
                }, null, f.Token);
                audit.Records.Should().HaveCount(2).And.OnlyContain(record => record.Audit!.Initiator
                    == Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand);
            });
        });

    private static async Task WaitForSpokenReview(Kora.NativeUxFixture.NativeUxFixtureSession fixture,
        SelectedSourceSpeech speech, int count)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Observe(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(Kora.Application.ViewModels.MainViewModel.IsSpeaking)
                && !fixture.Main.IsSpeaking && speech.Spoken.Count >= count) { completed.TrySetResult(); }
        }
        fixture.Main.PropertyChanged += Observe;
        try
        {
            if (!fixture.Main.IsSpeaking && speech.Spoken.Count >= count) { completed.TrySetResult(); }
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(20), fixture.Token);
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException("Readback count=" + speech.Spoken.Count + "; speaking=" + fixture.Main.IsSpeaking
                + "; transcript=" + fixture.Main.Transcript, exception);
        }
        finally { fixture.Main.PropertyChanged -= Observe; }
    }

    private static readonly string[] OwnedMenuActions = ["Rename", "Compare with saved", "Check for problems", "Update from saved file"];

    [Theory]
    [InlineData(CustomizationKind.Instruction)]
    [InlineData(CustomizationKind.Prompt)]
    public Task SaveAndSaveAsCopyWriteAfterTheReviewAndASavedItemIsUsedOnlyWhileItsSwitchIsOn(CustomizationKind kind) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var word = kind == CustomizationKind.Prompt ? "prompts" : "instructions";
            await host.Run(word + " create example");
            var window = host.Window!;
            window.Kind.Should().Be(kind);
            window.Editor.Text += "\nSaved body line.";
            var path = OwnedHost.PathOf(f, kind, "example");

            Click(window, "Save");
            var review = await host.NextDialog();
            Click(review, "Cancel");
            await host.Controller.WaitForOperation();
            File.Exists(path).Should().BeFalse("cancelling the review saves nothing");
            window.Editor.Text.Should().EndWith("Saved body line.", "the draft is kept");

            await host.Save();
            File.ReadAllText(path).Should().Contain("Saved body line.");
            window.Status.Text.Should().Be("Saved. Its switch is unchanged. Saving doesn't run anything.");
            host.IsUsable(kind, "example").Should().BeTrue("a saved item that is switched on is used when asked");

            await host.SetSwitch("example", false);
            host.IsUsable(kind, "example").Should().BeFalse("switched off means never used");
            await host.SetSwitch("example", true);
            host.IsUsable(kind, "example").Should().BeTrue("switching it on again needs no other review");

            window.NewName.Text = "copy";
            ChooseItemAction(window, "Save as copy");
            await host.Controller.WaitForOperation();
            window.View.ShownSource!.Name.Should().Be("copy");
            File.Exists(OwnedHost.PathOf(f, kind, "copy")).Should().BeFalse("a copy is a new draft until it is saved");
            await host.Save();
            File.ReadAllText(OwnedHost.PathOf(f, kind, "copy")).Should().Contain("Saved body line.").And.Contain("name: copy");
            File.ReadAllText(path).Should().Contain("name: example", "the original is unchanged");
        });

    [Theory]
    [InlineData("kora-instruction")]
    [InlineData("kora-prompt")]
    [InlineData("kora-skill")]
    [InlineData("built-in-skill")]
    public Task ItemMenuOffersRenameRestoreCompareCheckAndUpdateOnlyForKoraInstructionsAndPrompts(string item) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            switch (item)
            {
                case "kora-instruction":
                    await host.Write(CustomizationKind.Instruction, "example", OwnedHost.Text(CustomizationKind.Instruction, "example", "Body"));
                    await host.Run("instructions edit example");
                    break;
                case "kora-prompt":
                    await host.Write(CustomizationKind.Prompt, "example", OwnedHost.Text(CustomizationKind.Prompt, "example", "Body"));
                    await host.Run("prompts edit example");
                    break;
                case "kora-skill":
                    await host.Run("add a skill named example");
                    await host.Save();
                    break;
                default:
                    await host.Run("edit " + Kora.Definitions.Skills.EmbeddedSkillCatalogue.Load().Packages.First().Manifest.Name + " skill");
                    break;
            }
            var view = host.Window!.View;
            var owned = item is "kora-instruction" or "kora-prompt";
            foreach (var action in OwnedMenuActions)
            {
                view.ItemAction(action).IsVisible.Should().Be(owned, action);
                view.ItemAction(action).IsEnabled.Should().Be(owned, action);
            }
            view.ItemAction("Restore previous version").IsVisible.Should().Be(item is "kora-instruction");
            view.ItemAction("Restore previous version").IsEnabled.Should().BeFalse("restore follows a save made in this window");
            view.ItemAction("Delete").IsVisible.Should().BeTrue();
            view.ItemAction("Delete").IsEnabled.Should().Be(owned, "only single-file Kora items can be deleted here, as before");
            view.IsFinishRenameVisible.Should().BeFalse();
            view.IsBuiltInSkillRunVisible.Should().Be(false, "Run needs the app's built-in skill runner, which this host doesn't bind");
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RenameChangesTheFileAndNameAfterConfirmingAndKeepsTheItemsSwitch(bool switchedOff) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var original = await host.Write(CustomizationKind.Instruction, "example",
                OwnedHost.Text(CustomizationKind.Instruction, "example", "Keep this body."));
            await host.Run("instructions edit example");
            var window = host.Window!;
            if (switchedOff)
            {
                await host.SetSwitch("example", false);
            }
            ChooseItemAction(window, "Rename");
            window.View.IsRenameVisible.Should().BeTrue();
            window.View.RenameInput.Text.Should().Be("example");
            window.View.RenameInput.Text = "renamed";
            Click(window, "Rename");
            var cancelled = await host.NextDialog();
            cancelled.Title.Should().Be("Rename instruction");
            Click(cancelled, "Cancel");
            await host.Controller.WaitForOperation();
            window.Status.Text.Should().Be("Rename cancelled. Nothing changed.");
            File.Exists(original).Should().BeTrue();

            window.View.RenameInput.Text = "renamed";
            Click(window, "Rename");
            var confirm = await host.NextDialog();
            var texts = confirm.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text).ToArray();
            texts.Should().Contain(text => text != null && text.Contains("name: example", StringComparison.Ordinal));
            texts.Should().Contain(text => text != null && text.Contains("name: renamed", StringComparison.Ordinal));
            Click(confirm, "Rename");
            await host.Controller.WaitForOperation();
            File.Exists(original).Should().BeFalse();
            var renamed = OwnedHost.PathOf(f, CustomizationKind.Instruction, "renamed");
            File.ReadAllText(renamed).Should().Contain("name: renamed").And.Contain("Keep this body.");
            window.View.ShownSource!.Name.Should().Be("renamed");
            window.View.IsRenameVisible.Should().BeFalse();
            window.Status.Text.Should().Be("Renamed example to renamed." + (switchedOff ? " It stays switched off." : string.Empty));
            host.Management.IsDisabled(window.View.ShownSource).Should().Be(switchedOff);
            host.IsUsable(CustomizationKind.Instruction, "renamed").Should().Be(!switchedOff);
            host.IsUsable(CustomizationKind.Instruction, "example").Should().BeFalse();
        });

    [Theory]
    [InlineData("button")]
    [InlineData("typed")]
    public Task InterruptedRenameShowsFinishRenameAndFinishingCompletesIt(string entry) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var original = await host.Write(CustomizationKind.Instruction, "example",
                OwnedHost.Text(CustomizationKind.Instruction, "example", "Keep this body."));
            await host.Run("instructions edit example");
            var window = host.Window!;
            host.Instructions.AfterRenamePhase = phase =>
            {
                if (phase == Kora.Core.Artifacts.OwnedInstructionRenamePhase.OriginalHeld) { throw new IOException("Synthetic interruption"); }
            };
            ChooseItemAction(window, "Rename");
            window.View.RenameInput.Text = "renamed";
            Click(window, "Rename");
            Click(await host.NextDialog(), "Rename");
            await host.Controller.WaitForOperation();
            window.View.IsFinishRenameVisible.Should().BeTrue(window.Status.Text);
            window.Status.Text.Should().Be("The customization operation did not finish. Its result may be uncertain. Inspect the current item and any destination before a fresh review; no completion or undo is confirmed.");
            (await host.Instructions.ReadRenameRecovery(f.Token)).Should().NotBeNull();
            host.IsUsable(CustomizationKind.Instruction, "example").Should().BeFalse("an unfinished rename is never used");

            host.Instructions.AfterRenamePhase = null;
            Task finishing;
            if (entry is "typed") { finishing = host.Run("instructions recover-rename"); }
            else
            {
                Click(window, "Finish rename");
                finishing = host.Controller.WaitForOperation();
            }
            var review = await host.NextDialog();
            review.Title.Should().Be("Finish rename");
            Click(review, "Finish rename");
            await finishing;
            await host.Controller.WaitForOperation();
            window.View.IsFinishRenameVisible.Should().BeFalse();
            (await host.Instructions.ReadRenameRecovery(f.Token)).Should().BeNull();
            File.Exists(original).Should().BeFalse();
            File.ReadAllText(OwnedHost.PathOf(f, CustomizationKind.Instruction, "renamed")).Should().Contain("Keep this body.");
        });

    [Theory]
    [InlineData("clean")]
    [InlineData("discard")]
    [InlineData("save-first")]
    [InlineData("cancel")]
    public Task RestorePreviousVersionGoesBackToTheVersionBeforeTheLastSaveInThisWindow(string state) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var first = OwnedHost.Text(CustomizationKind.Instruction, "example", "First version.");
            var path = await host.Write(CustomizationKind.Instruction, "example", first);
            var firstBytes = File.ReadAllBytes(path);
            await host.Run("instructions edit example");
            var window = host.Window!;
            window.View.ItemAction("Restore previous version").IsEnabled.Should().BeFalse();
            window.Editor.Text = window.Editor.Text!.Replace("First version.", "Second version.", StringComparison.Ordinal);
            await host.Save();
            var secondBytes = File.ReadAllBytes(path);
            window.View.ItemAction("Restore previous version").IsEnabled.Should().BeTrue();
            if (state is "discard" or "save-first") { window.Editor.Text += "\nUnsaved line."; }

            ChooseItemAction(window, "Restore previous version");
            if (state is "discard" or "save-first")
            {
                var dirty = await host.NextDialog();
                dirty.Title.Should().Be("Unsaved changes");
                Click(dirty, state is "discard" ? "Discard my changes" : "Save my changes");
                if (state is "save-first")
                {
                    var save = await host.NextDialog();
                    save.Title.Should().Be("Review complete definition changes");
                    Click(save, "Save");
                    await host.Controller.WaitForOperation();
                    File.ReadAllText(path).Should().Contain("Unsaved line.");
                    window.Status.Text.Should().StartWith("Your changes are saved.");
                    window.View.ItemAction("Restore previous version").IsEnabled.Should().BeTrue("the new save can be undone");
                    return;
                }
            }
            var preview = await host.NextDialog();
            preview.Title.Should().Be("Restore previous version");
            if (state is "cancel")
            {
                Click(preview, "Cancel");
                await host.Controller.WaitForOperation();
                window.Status.Text.Should().Be("Restore cancelled. Nothing changed.");
                File.ReadAllBytes(path).Should().Equal(secondBytes);
                return;
            }
            Click(preview, "Continue");
            var confirm = await host.NextDialog();
            confirm.Title.Should().Be("Save instruction");
            Click(confirm, "Confirm save");
            await host.Controller.WaitForOperation();
            window.Status.Text.Should().Be("Restored the previous version and saved it.");
            File.ReadAllBytes(path).Should().Equal(firstBytes);
            window.Editor.Text.Should().Contain("First version.").And.NotContain("Unsaved line.");
            host.IsUsable(CustomizationKind.Instruction, "example").Should().BeTrue();
        });

    [Theory]
    [InlineData(CustomizationKind.Instruction)]
    [InlineData(CustomizationKind.Prompt)]
    public Task CheckForProblemsAndCompareWithSavedLookAtTheDraftWithoutSaving(CustomizationKind kind) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var path = await host.Write(kind, "example", OwnedHost.Text(kind, "example", "Saved body."));
            var saved = File.ReadAllBytes(path);
            await host.Run((kind == CustomizationKind.Prompt ? "prompts" : "instructions") + " edit example");
            var window = host.Window!;
            var draft = window.Editor.Text!.Replace("Saved body.", "Draft body.", StringComparison.Ordinal);
            window.Editor.Text = draft;

            ChooseItemAction(window, "Check for problems");
            await host.Controller.WaitForOperation();
            window.View.ValidationStatus.Text.Should().Be("No problems found. Nothing was saved.");
            window.Editor.Text += " ";
            window.View.ValidationStatus.Text.Should().BeEmpty("a result is about the text it checked");
            window.Editor.Text = "Not a definition.";
            ChooseItemAction(window, "Check for problems");
            await host.Controller.WaitForOperation();
            window.View.ValidationStatus.Text.Should().StartWith("Problem found: ").And.EndWith(" Nothing was saved.");

            window.Editor.Text = draft;
            ChooseItemAction(window, "Compare with saved");
            var comparison = await host.NextDialog();
            await host.Controller.WaitForOperation();
            comparison.Title.Should().Be("Compare with saved");
            window.View.IsComparisonOpen.Should().BeTrue();
            var panes = comparison.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text).ToArray();
            panes.Should().Contain(text => text != null && text.Contains("Saved body.", StringComparison.Ordinal));
            panes.Should().Contain(text => text != null && text.Contains("Draft body.", StringComparison.Ordinal));
            window.View.ValidationStatus.Text.Should().Be("No problems found. Nothing was saved.");
            window.Editor.Text += "\nAnother change.";
            window.View.IsComparisonOpen.Should().BeFalse("the comparison shows only the text it was opened for");
            File.ReadAllBytes(path).Should().Equal(saved);
        });

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("privacy")]
    [InlineData("spoken")]
    public Task UpdateFromSavedFileKeepsTheDraftAndTheNextSaveBuildsOnTheChangedFile(string choice) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession(syntheticVoice: choice is "spoken");
            var speech = new SelectedSourceSpeech();
            if (choice is "spoken") { f.SpeechOverride = speech; }
            await f.InitializeAsync();
            if (choice is "spoken")
            { f.Main.BindVoiceOwnershipGate(() => true); await f.Main.SetVoiceConsentAsync(true); }
            await using var host = OwnedHost.Create(f);
            var first = OwnedHost.Text(CustomizationKind.Instruction, "example", "Saved body.");
            var path = await host.Write(CustomizationKind.Instruction, "example", first);
            await host.Run("instructions edit example");
            var window = host.Window!;
            var draft = window.Editor.Text!.Replace("Saved body.", "My draft.", StringComparison.Ordinal);
            window.Editor.Text = draft;
            var external = OwnedHost.Text(CustomizationKind.Instruction, "example", "Changed elsewhere.");
            await File.WriteAllBytesAsync(path, ArtifactFileDocument.Encode(external, true), f.Token);

            ChooseItemAction(window, "Update from saved file");
            var review = await host.NextDialog();
            review.Title.Should().Be("Update from saved file");
            var panes = review.GetVisualDescendants().OfType<TextBox>().ToArray();
            panes.Select(box => box.Text).Should().Contain(text => text != null && text.Contains("Saved body.", StringComparison.Ordinal));
            panes.Select(box => box.Text).Should().Contain(text => text != null && text.Contains("Changed elsewhere.", StringComparison.Ordinal));
            panes.Select(box => box.Text).Should().Contain(text => text != null && text.Contains("My draft.", StringComparison.Ordinal));
            if (choice is "privacy")
            {
                f.Main.CloseForObservedPrivacyEvent("Synthetic update review closure", hidePresentation: true);
                await f.Main.PrivacyClosureTask;
                await host.Controller.WaitForOperation();
                review.IsVisible.Should().BeFalse("closing for privacy ends the review");
                panes.Should().OnlyContain(box => string.IsNullOrEmpty(box.Text), "private text is cleared from the review");
                window.Editor.Text.Should().BeEmpty("private text is cleared from the editor");
                File.ReadAllBytes(path).Should().Equal(ArtifactFileDocument.Encode(external, true), "nothing is saved");
                return;
            }
            if (choice is "spoken")
            {
                await SayItemDecision(f, "Update from saved file");
                await WaitForSpokenReview(f, speech, 1);
                speech.Spoken.Should().ContainSingle().Which.Should().NotContain("Saved body.")
                    .And.NotContain("Changed elsewhere.").And.NotContain("My draft.").And.NotContain(path);
            }
            else { Click(review, choice is "confirm" ? "Update from saved file" : "Cancel"); }
            await host.Controller.WaitForOperation();
            window.Editor.Text.Should().Be(draft, "updating never merges or changes your text");
            File.ReadAllBytes(path).Should().Equal(ArtifactFileDocument.Encode(external, true), "updating saves nothing");
            if (choice is "cancel")
            {
                window.Status.Text.Should().Be("Update cancelled. Nothing changed.");
                return;
            }
            window.Status.Text.Should().StartWith("Your changes now build on the saved file.");
            Click(window, "Save");
            var saveReview = await host.NextDialog();
            var reviewed = string.Join("\n", saveReview.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text));
            reviewed.Should().Contain("Changed elsewhere.").And.NotContain("Saved body.", "the save compares with the file it was updated from");
            Click(saveReview, "Save");
            await host.Controller.WaitForOperation();
            File.ReadAllText(path).Should().Contain("My draft.");
        });
    [Fact]
    public Task TypedCommandsOpenCustomizationsOnTheRightTypeWithTheItemSelected() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            await host.Write(CustomizationKind.Instruction, "guide", OwnedHost.Text(CustomizationKind.Instruction, "guide", "Body"));
            await host.Write(CustomizationKind.Prompt, "ask", OwnedHost.Text(CustomizationKind.Prompt, "ask", "Body"));
            await host.Run("prompts edit ask");
            var window = host.Window!;
            window.Kind.Should().Be(CustomizationKind.Prompt);
            window.View.ShownSource.Should().Match<CustomizationSource>(item => item.Name == "ask" && item.Scope == CustomizationScope.Kora);
            await host.Run("instructions edit guide");
            window.Kind.Should().Be(CustomizationKind.Instruction);
            window.View.ShownSource!.Name.Should().Be("guide");
            await host.Run("prompts list");
            window.Kind.Should().Be(CustomizationKind.Prompt);
            host.Window.Should().BeSameAs(window, "commands reuse the one Customizations window");
            using var shared = new SharedSkillSourcesWindowController(f.Main, f.SharedSkills, static () => true,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<SharedSkillSourcesWindowController>.Instance);
            f.Main.BindSkillReviewNavigation(new CustomizationSkillReviewNavigation(host.Controller, shared, static _ => false), static () => 1);
            await host.Run("open skill packages");
            window.Kind.Should().Be(CustomizationKind.Skill);
            f.Main.Transcript.Should().Be("Opened the built-in skills in Customizations. Nothing was switched on or run.");
        });
}
