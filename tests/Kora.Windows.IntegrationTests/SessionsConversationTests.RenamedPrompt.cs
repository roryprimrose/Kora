using System.Text.Json;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Application.Voice;
using Kora.Core.Artifacts;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Kora.NativeUxFixture;
using Kora.Windows.Artifacts;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData("complete")]
    [InlineData("recover")]
    [InlineData("voice")]
    [InlineData("consent")]
    [InlineData("v1")]
    [InlineData("cancel")]
    [InlineData("dirty")]
    [InlineData("privacy")]
    [InlineData("occupied")]
    [InlineData("stale-use")]
    [InlineData("stale-target")]
    public async Task OriginalUserRenamesInCustomizationsAndTheRenamedPromptIsUsedForAnIndependentlySubmittedAnswer(string scenario)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent, syntheticVoice: scenario is "voice" or "consent");
            await f.InitializeAsync();
            if (scenario is "voice" or "consent")
            {
                f.Main.BindVoiceOwnershipGate(() => true);
                await f.Main.SetVoiceConsentAsync(true);
            }
            var catalogue = f.ArtifactCatalogue;
            await using var host = Kora.Windows.IntegrationTests.ArtifactDiscovery.CustomizationWindowTests.OwnedHost.Create(f, catalogue: catalogue);
            var prompts = host.Prompts;
            var promptActions = host.PromptActions;
            var body = scenario is "v1" ? "  Exact literal saved request.\r\n"
                : "  Exact ${input:second}\r\nThen ${input:first}; again ${input:second}.\r\n";
            var text = $"---\r\nkora-format: {(scenario is "v1" ? "1" : "2")}\r\nname :  'example'  \r\ndescription: Exact saved request\r\nattribution: Original author.\r\n---\r\n" + body;
            var document = ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(text, true), ArtifactKind.Prompt, "kora-profile", "example");
            await host.Write(Kora.Core.Customizations.CustomizationKind.Prompt, "example", text);
            var source = (await prompts.Read("example", f.Token))!;
            PromptParameterWindow? parameterWindow = null;
            using var observed = Window.WindowOpenedEvent.AddClassHandler<PromptParameterWindow>((view, _) => parameterWindow = view);
            async Task Run(string command) { f.Main.CommandText = command; await f.Main.RunTypedCommand.ExecuteAsync(); }
            static void Choose(Window view, string caption) => view.GetVisualDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await host.Run("prompts edit example");
            var editor = host.Window!;
            editor.Editor.Text.Should().Be(document.Text);
            host.PromptRevisions.IsEnabled(source).Should().BeTrue("a saved prompt is used while its switch is on");
            if (scenario is "dirty") { editor.Editor.Text += "Unsent edit"; }
            Task rename;
            if (scenario is "voice" or "consent")
            {
                await f.Main.BeginPushToTalkCommand.ExecuteAsync();
                await f.Main.EndPushToTalkCommand.ExecuteAsync();
                f.Voice.PublishTranscript("Kora, prompts rename renamed");
                rename = host.Controller.WaitForOperation();
            }
            else { rename = Run("prompts rename renamed"); }
            if (scenario is "dirty")
            {
                await rename;
                await host.Controller.WaitForOperation();
                editor.Status.Text.Should().Be("The customization operation did not finish. Its result may be uncertain. Inspect the current item and any destination before a fresh review; no completion or undo is confirmed.");
                editor.Editor.Text.Should().EndWith("Unsent edit");
                (await prompts.Read("example", f.Token))!.Revision.Should().Be(source.Revision);
                return;
            }
            var confirm = await host.NextDialog();
            confirm.Title.Should().Be("Rename prompt");
            confirm.GetVisualDescendants().OfType<TextBox>().Select(box => box.Text)
                .Should().Equal(document.Text, new OwnedPromptRename(source, "renamed").Proposed.Text);
            (await prompts.Read("example", f.Token))!.Revision.Should().Be(source.Revision, "nothing changes before confirming");
            if (scenario is "consent") { await f.Main.SetVoiceConsentAsync(false); }
            if (scenario is "occupied") { File.WriteAllBytes(Path.Combine(f.RoamingRoot, "Prompts", "renamed.prompt.md"), [1, 0, 3]); }
            if (scenario is "recover")
            {
                prompts.AfterRenamePhase = phase =>
                { if (phase == OwnedInstructionRenamePhase.OriginalHeld) { throw new IOException("Injected interruption"); } };
            }
            if (scenario is "privacy")
            {
                f.Main.CloseForObservedPrivacyEvent("Synthetic prompt rename revocation", hidePresentation: true);
                await f.Main.PrivacyClosureTask;
            }
            else { Choose(confirm, scenario is "cancel" ? "Cancel" : "Rename"); }
            await rename;
            await host.Controller.WaitForOperation();
            if (scenario is "cancel" or "privacy" or "occupied" or "consent")
            {
                (await prompts.Read("example", f.Token))!.Revision.Should().Be(source.Revision);
                (await prompts.ReadRenameRecovery(f.Token)).Should().BeNull();
                if (scenario is not "occupied") { (await prompts.Read("renamed", f.Token)).Should().BeNull(); }
                else { File.ReadAllBytes(Path.Combine(f.RoamingRoot, "Prompts", "renamed.prompt.md")).Should().Equal([1, 0, 3]); }
                return;
            }
            if (scenario is "recover")
            {
                (await prompts.ReadRenameRecovery(f.Token))!.Phase.Should().Be(OwnedInstructionRenamePhase.OriginalHeld);
                editor.View.IsFinishRenameVisible.Should().BeTrue();
                prompts.AfterRenamePhase = null;
                var recovering = Run("prompts recover-rename");
                Choose(await host.NextDialog(), "Finish rename");
                await recovering;
                await host.Controller.WaitForOperation();
            }
            (await prompts.Read("example", f.Token)).Should().BeNull();
            var saved = (await prompts.Read("renamed", f.Token))!;
            saved.Document.CopyBytes().Should().Equal(new OwnedPromptRename(source, "renamed").Proposed.CopyBytes());
            saved.Document.Body.Should().Be(body);
            catalogue.Candidates.Should().NotContain(item => item.OwnedInstructionName == "example");
            catalogue.Candidates.Single(item => item.Kind == ArtifactKind.Prompt && item.OwnedInstructionName is "renamed")
                .IsUseEnabled.Should().BeTrue("a renamed prompt keeps its switch, which is on");
            host.PromptRevisions.IsEnabled(source).Should().BeFalse();
            host.PromptRevisions.IsEnabled(saved).Should().BeTrue();
            editor.View.ShownSource!.Name.Should().Be("renamed");
            editor.Editor.Text.Should().Be(saved.Document.Text);            if (scenario is "v1") { return; }
            f.Main.BindOwnedInstructionFreshnessWithCancellation((candidate, token) => promptActions.IsCurrent(candidate, () => true, token));
            using var bootstrapper = new DependencyBootstrapper([], NullLogger<DependencyBootstrapper>.Instance);
            var runtime = new Kora.Tools.Runtime.RecordedRuntimeObservation(bootstrapper);
            var registry = new ReadOnlyCapabilityRegistry(f.Access, new(), new(), new(new Kora.Application.AssemblyApplicationInfo()),
                new(bootstrapper), new(runtime), new(runtime), NullLogger<ReadOnlyCapabilityRegistry>.Instance);
            await using var modes = new AudioControlAdmission(f.Interactions, f.Interactions, new(f.Tasks));
            var policy = new ProviderModeConfigurationService(new LocalModelProviderModePreferences(f), modes, f.Audit);
            var adapter = new RenamedPromptAnswerAdapter();
            await using var models = new ModelTurnHost(f.Interactions, f.Access, f.Access, registry, f.Audit,
                NullLogger<ModelTurnHost>.Instance, TimeProvider.System,
                [new(ModelProviderSelection.OllamaCandidate, ModelQualificationGate.LocalCandidateSelection | ModelQualificationGate.IntegratedHost,
                    DateTimeOffset.UtcNow.AddMinutes(5), adapter)], policy);
            await using var conversation = new SessionConversationService(f.Interactions, f.Interactions, f.Sessions, f.Access, models,
                TimeProvider.System, NullLogger<SessionConversationService>.Instance, execution: models,
                cancellationAudit: f.Audit, interactions: f.Interactions);
            var target = await f.Sessions.CreateAsync(new("Exact renamed prompt target"), RequestOrigin.LocalUi, f.Token);
            var unrelated = await f.Sessions.CreateAsync(new("Unrelated target"), RequestOrigin.LocalUi, f.Token);
            await using var parametersController = new PromptParameterController(f.Main, catalogue,
                new(f.Sessions, conversation),
                () => true, () => 1, NullLogger<PromptParameterController>.Instance);
            parametersController.Bind();
            await Run("/prompt example");
            parameterWindow.Should().BeNull();
            adapter.Calls.Should().Be(0);
            await Run("/prompt renamed");
            var inputs = parameterWindow!;
            inputs.Inputs.Keys.Should().Equal("second", "first");
            inputs.Inputs["second"].Text = "${input:first}";
            inputs.Inputs["first"].Text = "Engineers";
            async Task Click(Button button)
            { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await parametersController.ActiveOperation; }
            await Click(inputs.Preview);
            const string expanded = "  Exact ${input:first}\r\nThen Engineers; again ${input:first}.\r\n";
            inputs.Expanded.Text.Should().Be(expanded);
            await Click(inputs.RefreshTargets);
            inputs.Targets.SelectedItem = inputs.Targets.Items.Cast<PromptConversationTarget>().Single(item => item.Entry == target);
            await Click(inputs.ReviewSubmit);
            inputs.RetentionReview.Text.Should().Contain(expanded).And.Contain(saved.Document.Definition.Id).And.Contain(saved.Document.Definition.Digest);
            adapter.Calls.Should().Be(0);
            if (scenario is "stale-use") { inputs.Inputs["first"].Text = "Changed"; }
            if (scenario is "stale-target")
            { await f.Sessions.RenameAsync(target.Authority.SessionId, target.Authority.Generation, target.Metadata!.Revision.Value, new("Changed target"), RequestOrigin.LocalUi, f.Token); }
            await Click(inputs.ConfirmSubmit);
            using (var read = HostActivity.BeginOperation(HostActivityLayer.Desktop, HostOperation.Storage, RequestOrigin.LocalUi))
            {
                var page = await conversation.ReadPageAsync(target.Authority.SessionId, null, 25, f.Token);
                if (scenario is "stale-use" or "stale-target")
                {
                    page.Messages.Should().BeEmpty();
                    adapter.Calls.Should().Be(0);
                }
                else
                {
                    var message = page.Messages.Should().ContainSingle().Subject;
                    message.Body.Should().Be(expanded);
                    message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                    message.AssistantResponse!.Body.Should().Be(RenamedPromptAnswerAdapter.Answer);
                    message.Request.SessionId.Should().Be(target.Authority.SessionId);
                    (await f.Interactions.ReadConversationMessageAsync(target.Authority.SessionId, message.Request.RequestId, f.Token)).Should().Be(message);
                    adapter.Calls.Should().Be(1);
                    adapter.UserRequest.Should().Be(expanded);
                    inputs.Status.Text.Should().Contain("Genuine ASSISTANT answer retained");
                }
                (await conversation.ReadPageAsync(unrelated.Authority.SessionId, null, 25, f.Token)).Messages.Should().BeEmpty();
            }
            File.ReadAllBytes(Path.Combine(f.RoamingRoot, "Prompts", "renamed.prompt.md")).Should().Equal(saved.Document.CopyBytes());
            inputs.Close();
            await parametersController.CloseAndWait();
        });
    }

    private sealed class RenamedPromptAnswerAdapter : IModelTurnAdapter
    {
        internal const string Answer = "Canonical answer to the separately reviewed renamed prompt.";
        internal int Calls;
        internal string? UserRequest;
        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var wire = JsonDocument.Parse(context);
            UserRequest = wire.RootElement.GetProperty("UserRequest").GetString();
            Calls++;
            return Task.FromResult(new ModelProviderReply(ModelTurnOutcome.Succeeded, provenance.Selection, new(Answer, null)));
        }
    }
}
