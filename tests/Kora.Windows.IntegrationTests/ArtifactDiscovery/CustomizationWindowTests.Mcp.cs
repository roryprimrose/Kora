using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Hosting;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Customizations;
using Kora.Definitions.Artifacts;
using Kora.NativeUxFixture;
using Kora.Windows.Artifacts;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed partial class CustomizationWindowTests
{
    [Theory]
    [InlineData("complete")]
    [InlineData("existing")]
    [InlineData("cancel-review")]
    [InlineData("cancel-confirm")]
    [InlineData("edited-review")]
    [InlineData("edited-confirm")]
    [InlineData("stale")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("call")]
    [InlineData("forbidden")]
    [InlineData("generic-yes")]
    public Task McpVoiceSaveReadsOnlyNameAndHostAndRequiresTwoCurrentExactReplies(string state) =>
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
            var profile = Path.Combine(f.LocalRoot, "mcp-voice-profile");
            var store = new WindowsCustomizationStore(f, profile, Path.Combine(f.LocalRoot, "mcp-voice-user"));
            var use = new ArtifactUsePreferences(f);
            using var embedded = EmbeddedArtifactCatalogue.Load();
            using var catalogue = new ArtifactCatalogue(embedded.Artifacts, use);
            var preferences = new LocalArtifactDirectoryPreferences(f);
            var configuration = new ArtifactDirectoryConfigurationService(preferences, f.Audit);
            var mcp = new McpServerConfigurationService(f, preferences, profile, use);
            using var reload = new ArtifactCatalogueReloadService(catalogue, f, preferences, configuration, mcp,
                NullLogger<ArtifactCatalogueReloadService>.Instance, profileRoamingRoot: profile, use: use);
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var audit = new DeletionAudit(f.Audit);
            var management = new CustomizationManagementService(store, admission, use, catalogue, audit, configuration);
            var authoring = new Authoring();
            var ownership = 1L;
            using var controller = new CustomizationWindowController(f.Main, management, authoring, catalogue, reload,
                () => true, () => ownership, NullLogger<CustomizationWindowController>.Instance);
            CustomizationWindow? editor = null;
            var next = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var observer = Window.WindowOpenedEvent.AddClassHandler<Window>((view, _) =>
            {
                if (view is CustomizationWindow customizations) { editor = customizations; }
                else { next.TrySetResult(view); }
            });
            static void Choose(Window view, string caption) => view.GetVisualDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            async Task<Window> Review()
            {
                var result = await next.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                next = new(TaskCreationOptions.RunContinuationsAsynchronously);
                return result;
            }
            async Task Say(string command)
            {
                await f.Main.BeginPushToTalkAsync();
                f.Voice.IsListening.Should().BeTrue(f.Main.ListeningStatus);
                await f.Main.EndPushToTalkAsync();
                f.Voice.PublishTranscript(f.Main.AssistantName + ", " + command);
            }
            async Task Run(string command)
            {
                f.Main.CommandText = command;
                await f.Main.RunTypedCommand.ExecuteAsync().WaitAsync(TimeSpan.FromSeconds(20), f.Token);
            }
            var path = Path.Combine(f.RoamingRoot, "Mcp", "mcp.json");
            var existing = state is "existing" or "stale";
            var consentReadbacks = state is "existing" ? 1 : 0;
            byte[]? original = null;
            if (existing)
            {
                var entry = await store.Create(CustomizationKind.McpServer, CustomizationScope.Kora, "example", f.Token);
                await store.Save(entry, null, [new(entry.PrimaryFile, System.Text.Encoding.UTF8.GetBytes(
                    "{ /* keep this */ \"url\":\"https://original.invalid/PRIVATE-ORIGINAL-PATH\", }"))],
                    () => true, operation => Task.FromResult(operation()), f.Token);
                original = await File.ReadAllBytesAsync(path, f.Token);
            }
            controller.Bind();
            if (existing)
            {
                var editing = Run("edit example MCP server");
                var consent = await Review();
                if (state is "existing")
                {
                    await Say("Show selected HTTPS entry");
                    await WaitForSpokenReview(f, speech, 1);
                    speech.Spoken.Should().ContainSingle().Which.Should().Contain("example")
                        .And.NotContain("original.invalid").And.NotContain(path).And.NotContain("PRIVATE");
                }
                else { Choose(consent, "Show selected HTTPS entry"); }
                await editing;
            }
            else { await Run("add an MCP server named example"); }
            editor!.McpUrl.Text = "https://endpoint.invalid/PRIVATE-ENDPOINT-PATH";
            controller.VoiceTarget.Should().BeNull("endpoint entry must never reach model interpretation");
            var useRevision = use.Revision;
            var inclusion = preferences.Load();
            if (state is "forbidden") { f.Main.DefaultResponseMode = Kora.Core.Voice.ResponseOutputMode.VisualOnly; }
            var readback = state is "forbidden" ? Task.CompletedTask : WaitForSpokenReview(f, speech, 1 + consentReadbacks);
            await Say("save this MCP server");
            var review = await Review();
            await readback;
            review.GetVisualDescendants().OfType<TextBox>().Single().Text.Should()
                .Contain("https://endpoint.invalid/PRIVATE-ENDPOINT-PATH").And.Contain(path);
            if (state is "edited-review") { editor.McpUrl.Text = "https://changed.invalid/PRIVATE-CHANGE"; }
            else if (state is "privacy")
            {
                f.Main.CloseForObservedPrivacyEvent("Synthetic MCP voice privacy closure", hidePresentation: true);
                await f.Main.PrivacyClosureTask;
            }
            else if (state is "call") { calls.Set(CallState.Active); await f.Main.PrivacyClosureTask; }
            else if (state is "cancel-review") { await Say("Cancel customization review"); }
            else if (state is "generic-yes")
            {
                await Say("yes");
                File.Exists(path).Should().BeFalse();
                review.IsVisible.Should().BeTrue("generic yes must not advance either save stage");
                Choose(review, "Cancel");
            }
            else if (state is "forbidden" or "owner")
            {
                if (state is "owner") { ownership++; }
                var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void Observe(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (args.PropertyName is nameof(Kora.Application.ViewModels.MainViewModel.Transcript)
                        && f.Main.Transcript.Contains("reply refused", StringComparison.Ordinal)) { refused.TrySetResult(); }
                }
                f.Main.PropertyChanged += Observe;
                try
                {
                    await Say("Continue to separate Save confirmation");
                    await refused.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                }
                finally { f.Main.PropertyChanged -= Observe; }
                Choose(review, "Cancel");
            }
            else
            {
                if (state is "stale") { await File.AppendAllTextAsync(path, "\n ", f.Token); }
                readback = state is "stale" ? Task.CompletedTask : WaitForSpokenReview(f, speech, 2 + consentReadbacks);
                await Say("Continue to separate Save confirmation");
                if (state is not "stale")
                {
                    var confirmation = await Review();
                    await readback;
                    if (existing) { (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(original!); }
                    else { File.Exists(path).Should().BeFalse("the first reply cannot publish"); }
                    if (state is "edited-confirm") { editor.McpUrl.Text = "https://changed.invalid/PRIVATE-CHANGE"; }
                    else { await Say(state is "cancel-confirm" ? "Cancel customization review" : "Save disabled and excluded"); }
                }
            }
            await controller.WaitForOperation().WaitAsync(TimeSpan.FromSeconds(20), f.Token);
            authoring.Calls.Should().Be(0);
            authoring.InterpretCalls.Should().Be(0);
            speech.Spoken.Should().OnlyContain(text => !text.Contains("PRIVATE", StringComparison.Ordinal)
                && !text.Contains(path, StringComparison.Ordinal) && !text.Contains("https://", StringComparison.Ordinal)
                && !text.Contains("mcp.json", StringComparison.Ordinal));
            if (state is not "forbidden")
            {
                speech.Spoken[consentReadbacks].Should().Contain("example").And.Contain("endpoint.invalid")
                    .And.Contain("disabled").And.Contain("excluded").And.Contain("No connection, account or tool is approved");
            }
            if (state is "complete" or "existing")
            {
                speech.Spoken.Should().HaveCount(2 + consentReadbacks);
                var saved = await File.ReadAllTextAsync(path, f.Token);
                saved.Should().Contain("https://endpoint.invalid/PRIVATE-ENDPOINT-PATH");
                if (existing)
                {
                    saved.Should().Be(System.Text.Encoding.UTF8.GetString(original!).Replace(
                        "https://original.invalid/PRIVATE-ORIGINAL-PATH", "https://endpoint.invalid/PRIVATE-ENDPOINT-PATH", StringComparison.Ordinal));
                }
                management.IsDisabled((await store.List(f.Token)).Single()).Should().BeTrue();
                mcp.Load().Single().IsIncluded.Should().BeFalse();
                audit.Events.Where(entry => entry.ActionId is "definition.source.save").Should().HaveCount(2)
                    .And.OnlyContain(entry => entry.Initiator == SecurityAuditInitiator.VoiceCommand);
                audit.Events.Should().Contain(entry => entry.ActionId == "definition.source.save"
                    && entry.Outcome == SecurityAuditOutcome.Succeeded);
            }
            else
            {
                if (existing) { (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(
                    state is "stale" ? [.. original!, (byte)'\n', (byte)' '] : original!); }
                else { File.Exists(path).Should().BeFalse(); }
                use.Revision.Should().Be(useRevision);
                preferences.Load().Should().BeEquivalentTo(inclusion);
                audit.Events.Should().NotContain(entry => entry.ActionId == "definition.source.save");
            }
        });

    [Theory]
    [InlineData("native")]
    [InlineData("typed")]
    [InlineData("cancel-read")]
    [InlineData("cancel-review")]
    [InlineData("cancel-confirm")]
    [InlineData("changed-review")]
    [InlineData("privacy")]
    public Task McpNativeWorkflowCompletesOnlyAfterSeparateExactReviewConfirmationAndReadback(string route) =>
        HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            var profile = Path.Combine(f.LocalRoot, "mcp-editor-profile");
            var store = new WindowsCustomizationStore(f, profile, Path.Combine(f.LocalRoot, "mcp-user"));
            var use = new ArtifactUsePreferences(f);
            using var embedded = EmbeddedArtifactCatalogue.Load();
            using var catalogue = new ArtifactCatalogue(embedded.Artifacts, use);
            var preferences = new LocalArtifactDirectoryPreferences(f);
            var configuration = new ArtifactDirectoryConfigurationService(preferences, f.Audit);
            var mcp = new McpServerConfigurationService(f, preferences, profile, use);
            using var reload = new ArtifactCatalogueReloadService(catalogue, f, preferences, configuration, mcp,
                NullLogger<ArtifactCatalogueReloadService>.Instance, profileRoamingRoot: profile, use: use);
            await using var admission = new InstructionControlAdmission(f.Interactions, f.Interactions, new HostTaskCoordinator(f.Tasks));
            var management = new CustomizationManagementService(store, admission, use, catalogue, f.Audit, configuration);
            var authoring = new Authoring();
            using var controller = new CustomizationWindowController(f.Main, management, authoring, catalogue, reload,
                () => true, () => 1, NullLogger<CustomizationWindowController>.Instance);
            CustomizationWindow? editor = null;
            var next = new TaskCompletionSource<Window>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var observer = Window.WindowOpenedEvent.AddClassHandler<Window>((view, _) =>
            {
                if (view is CustomizationWindow customizations) { editor = customizations; }
                else { next.TrySetResult(view); }
            });
            static void Choose(Window view, string caption) => view.GetVisualDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            async Task<Window> NextReview()
            {
                try { return await next.Task.WaitAsync(TimeSpan.FromSeconds(20), f.Token); }
                catch (TimeoutException exception)
                { throw new InvalidOperationException("MCP native review did not appear: " + editor?.Status.Text, exception); }
            }
            async Task Run(string text)
            {
                f.Main.CommandText = text;
                await f.Main.RunTypedCommand.ExecuteAsync().WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                await controller.WaitForOperation().WaitAsync(TimeSpan.FromSeconds(20), f.Token);
            }
            controller.Bind();
            if (route is "native")
            {
                controller.Open();
                await controller.WaitForOperation().WaitAsync(TimeSpan.FromSeconds(20), f.Token);
                editor!.Kind = CustomizationKind.McpServer;
                editor.NewName.Text = "example";
                Choose(editor, "Add");
                await controller.WaitForOperation().WaitAsync(TimeSpan.FromSeconds(20), f.Token);
            }
            else { await Run("add an MCP server named example"); }
            editor.Should().NotBeNull();
            editor!.McpUrl.Text = "https://first.invalid/mcp";
            var path = Path.Combine(f.RoamingRoot, "Mcp", "mcp.json");
            File.Exists(path).Should().BeFalse();
            editor.Editor.IsVisible.Should().BeFalse();
            editor.Request.IsEnabled.Should().BeFalse();
            controller.VoiceTarget.Should().BeNull("endpoints cannot be sent to model authoring");
            Choose(editor, "Save");
            var review = await NextReview();
            var reviewText = review.GetVisualDescendants().OfType<TextBox>().Single().Text!;
            reviewText.Should().Contain("COMPLETE PROPOSED ENTRY").And.Contain("EXACT ENTRY REPLACEMENT DIFF")
                .And.Contain(path).And.Contain("https://first.invalid/mcp").And.Contain("Saving disables this server and separately removes it from MCP use.");
            File.Exists(path).Should().BeFalse();
            if (route is "cancel-review") { Choose(review, "Cancel"); }
            else if (route is "changed-review") { editor.McpUrl.Text = "https://changed.invalid/mcp"; }
            else if (route is "privacy")
            {
                f.Main.CloseForObservedPrivacyEvent("Synthetic MCP privacy closure", hidePresentation: true);
                await f.Main.PrivacyClosureTask;
            }
            else
            {
                next = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Choose(review, "Continue to separate Save confirmation");
                var confirmation = await NextReview();
                File.Exists(path).Should().BeFalse("the first review is not save consent");
                Choose(confirmation, route is "cancel-confirm" ? "Cancel" : "Save disabled and excluded");
            }
            await controller.WaitForOperation().WaitAsync(TimeSpan.FromSeconds(20), f.Token);
            authoring.Calls.Should().Be(0);
            authoring.InterpretCalls.Should().Be(0);
            if (route is not ("native" or "typed" or "cancel-read"))
            {
                File.Exists(path).Should().BeFalse();
                File.Exists(Path.Combine(f.LocalRoot, "Preferences", "artifact-use.json")).Should().BeFalse();
                use.Revision.Should().Be(0);
                if (route is "privacy") { editor.McpUrl.Text.Should().BeEmpty(); }
                return;
            }
            var source = (await store.List(f.Token)).Single();
            management.IsDisabled(source).Should().BeTrue();
            var discovered = mcp.Load().Single();
            discovered.IsIncluded.Should().BeFalse();
            discovered.Name.Should().Be("example");
            discovered.ToString().Should().NotContain("first.invalid");
            editor.Status.Text.Should().Contain("Saved atomically").And.Contain("disabled and independently excluded");
            var before = File.ReadAllBytes(path);
            configuration.SetMcpServerIncluded(discovered.Id, true);
            use.SetDisabled(source.Id, false);
            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var editing = Run("edit " + source.Id + " MCP server");
            var consent = await NextReview();
            consent.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().NotContain("first.invalid");
            if (route is "cancel-read")
            {
                Choose(consent, "Cancel");
                await editing;
                editor.McpUrl.Text.Should().BeEmpty();
                editor.Status.Text.Should().Contain("No endpoint was disclosed");
                File.ReadAllBytes(path).Should().Equal(before);
                mcp.Load().Single().IsIncluded.Should().BeTrue("cancelling source consent must not change independent inclusion");
                return;
            }
            Choose(consent, "Show selected HTTPS entry");
            await editing;
            editor.McpUrl.Text.Should().Be("https://first.invalid/mcp");
            editor.McpUrl.Text = "https://second.invalid/mcp";
            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Choose(editor, "Save");
            review = await NextReview();
            review.GetVisualDescendants().OfType<TextBox>().Single().Text.Should().Contain("https://first.invalid/mcp").And.Contain("https://second.invalid/mcp");
            next = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Choose(review, "Continue to separate Save confirmation");
            var final = await NextReview();
            File.ReadAllBytes(path).Should().Equal(before);
            Choose(final, "Save disabled and excluded");
            await controller.WaitForOperation().WaitAsync(TimeSpan.FromSeconds(20), f.Token);
            mcp.Load().Single().IsIncluded.Should().BeFalse();
            management.IsDisabled(source).Should().BeTrue();
            File.ReadAllText(path).Should().Contain("\"type\": \"http\"").And.Be(
                System.Text.Encoding.UTF8.GetString(before).Replace("https://first.invalid/mcp", "https://second.invalid/mcp", StringComparison.Ordinal));
            preferences.Load().IncludedMcpServerIds.Should().BeEmpty();
            authoring.Calls.Should().Be(0);
        });
}
