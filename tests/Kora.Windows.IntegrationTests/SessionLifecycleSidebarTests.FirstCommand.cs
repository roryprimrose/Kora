using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Voice;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionLifecycleSidebarTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task New_chat_keeps_the_first_builtin_answer_without_a_model_turn(bool chooseHosted) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(reopenedAccess: true);
            var store = f.Native.Interactions;
            var token = f.Native.Token;
            await using var admission = new AudioControlAdmission(store, store, new(f.Native.Tasks));
            var prefs = new LocalProviderProfilePreferences(f.Native);
            prefs.Save(new(ProviderService.Copilot, []));
            var catalogue = new SessionsProviderProfileTests.CopilotChatCatalogue(f.Native.Time);
            var app = new ProviderProfileConfigurationService(prefs, catalogue, admission, f.Native.Audit, f.Native.Time);
            await f.Initialize(profiles: native => new(native.Sessions, store, prefs, catalogue, native.Time,
                NullLogger<SessionProviderProfileConfigurationService>.Instance, app));
            await f.View.ModelPreparationOperation.WaitAsync(token);
            ClickNewChat(f);
            await f.View.Operation.WaitAsync(token);
            var chat = f.Model.SelectedSessionRecord!;
            chat.Metadata!.NameSource.Should().Be(SessionNameSource.AutomaticPlaceholder);
            var session = chat.Authority.SessionId;
            const string question = "What can you do?";
            f.Window.KeyTextInput(question);
            f.Model.ComposerBody.Should().Be(question);
            await f.View.ModelPreparationOperation.WaitAsync(token);
            f.Model.ModelChipLabel.Should().Be("Choose a model", f.Model.Status);
            if (chooseHosted)
            {
                await f.Model.OpenChatModelsAsync();
                var group = f.Model.ChatModelGroups.Single(item => item.Service == ProviderService.Copilot);
                await f.Model.ApplyChatModelAsync(group.Rows.Single(row => row.Model is not null));
                f.Model.ModelChipLabel.Should().Contain("Synthetic Copilot model", f.Model.ChatModelStatus);
            }
            var profile = await store.ReadProviderProfile(session, token);
            profile.Session.Should().Be(chat.Authority);
            f.Model.PermissionChipLabel.Should().Be("Review all");
            ClickSend(f);
            await f.View.Operation.WaitAsync(token);
            await f.Settle();
            f.Model.ConversationStatus.Should().BeEmpty();
            f.Model.ComposerBody.Should().BeEmpty();
            var entry = (await store.ReadKoraEntriesAsync(session, token)).Should().ContainSingle().Which;
            entry.Command.Should().Be(question);
            entry.Retention.Should().Be(KoraEntryRetention.Content);
            entry.Outcome.Should().Be(KoraEntryOutcome.Information);
            entry.Title.Should().Be("Built-in commands are ready.");
            entry.Body.Should().Contain("I can help with settings, conversations and queued work.");
            (await store.ReadTaskAsync(session, entry.Request.TaskId, token))!.Task.State.Should().Be(HostTaskState.Succeeded);
            VerifyVisible();
            (await store.ReadMetadataAsync(session, token)).Metadata!.NameSource.Should().Be(SessionNameSource.FirstPrompt);
            await f.Select(f.Other);
            f.Model.KoraEntries.Should().BeEmpty();
            await f.Select(chat);
            VerifyVisible();
            (await store.ReadKoraEntriesAsync(session, token)).Should().Equal(entry);
            (await store.ReadConversationPageAsync(session, null, 1, token)).Messages.Should().BeEmpty();
            (await store.ReadProviderProfile(session, token)).Revision.Should().Be(profile.Revision);
            (await store.ReadSessionPermissionAsync(session, token)).Level.Should().Be(SessionPermissionLevel.ReviewAll);
            f.Admission.Calls.Should().Be(0);

            void VerifyVisible()
            {
                Dispatcher.UIThread.RunJobs();
                f.Window.UpdateLayout();
                var text = f.View.GetVisualDescendants().OfType<TextBlock>().Where(line => line.IsEffectivelyVisible).ToArray();
                text.Single(line => line.Name is "ContentCommandText").Text.Should().Be(question);
                var answer = text.Single(line => line.Name is "ContentReplyText");
                answer.Text.Should().Be(entry.Body);
                answer.Bounds.Height.Should().BeGreaterThan(0);
            }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task First_command_revalidates_the_chat_not_the_work_refresh_object(bool changeSession) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture(reopenedAccess: true);
            await f.Initialize();
            ClickNewChat(f);
            await f.View.Operation.WaitAsync(f.Native.Token);
            const string question = "What can you do?";
            f.Window.KeyTextInput(question);
            await f.Settle();
            var original = f.Model.SelectedSessionRecord!;
            var session = original.Authority.SessionId;
            var main = f.Native.Main;
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Model.BindChatCommands(main.IsChatCommand, main.RunChatCommandAsync, main.FindChatCommandOptions, main,
                (text, current, dictated) =>
                {
                    var run = main.CaptureComposerCommand(text, current, dictated);
                    return async () =>
                    {
                        entered.SetResult();
                        await resume.Task.WaitAsync(f.Native.Token);
                        return await run();
                    };
                });
            ClickSend(f);
            var submission = f.View.Operation;
            try
            {
                await entered.Task.WaitAsync(f.Native.Token);
                if (changeSession) { await f.Select(f.Other); }
                else { await f.Model.RefreshWorkAsync(); }
            }
            finally { resume.SetResult(); }
            await submission.WaitAsync(f.Native.Token);
            var entries = await f.Native.Interactions.ReadKoraEntriesAsync(session, f.Native.Token);
            if (changeSession)
            {
                f.Model.SelectedSessionRecord.Should().Be(f.Other);
                f.Model.KoraEntries.Should().BeEmpty();
                entries.Should().BeEmpty();
                await f.Select(original);
                f.Model.ComposerBody.Should().Be(question);
            }
            else
            {
                f.Model.ConversationStatus.Should().BeEmpty();
                entries.Should().ContainSingle().Which.Title.Should().Be("Built-in commands are ready.");
                f.Model.ComposerBody.Should().BeEmpty();
            }
            f.Admission.Calls.Should().Be(0);
        });

    [Fact]
    public Task A_stale_session_before_command_admission_keeps_the_question_and_reports_no_execution() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            ClickNewChat(f);
            await f.View.Operation.WaitAsync(f.Native.Token);
            f.Window.KeyTextInput("Help");
            await f.Settle();
            var original = f.Model.SelectedSessionRecord!;
            var session = original.Authority.SessionId;
            var before = (f.Native.Main.ResponseTitle, f.Native.Main.ResponseBody);
            await f.Model.HoldPassiveObservationAsync();
            try
            {
                // A separate writer commits before this view observes the metadata change.
                var writer = new SessionWorkspaceService(f.Native.Interactions, new(f.Native.Tasks),
                    f.Native.Access, NullLogger<SessionWorkspaceService>.Instance);
                await writer.RenameAsync(session, original.Authority.Generation,
                    original.Metadata!.Revision.Value, new("Changed elsewhere"), RequestOrigin.LocalUi, f.Native.Token);
                ClickSend(f);
                await f.View.Operation.WaitAsync(f.Native.Token);
                f.Model.IsConversationStatusFailure.Should().BeTrue();
                f.Model.ConversationStatus.Should().Contain("command didn't run").And.NotContain("affected item");
                f.Model.ComposerBody.Should().Be("Help");
                (f.Native.Main.ResponseTitle, f.Native.Main.ResponseBody).Should().Be(before);
                (await f.Native.Interactions.ReadKoraEntriesAsync(session, f.Native.Token)).Should().BeEmpty();
                f.Admission.Calls.Should().Be(0);
            }
            finally { f.Model.ReleasePassiveObservation(); }
        });

    [Theory]
    [InlineData("show supported commands")]
    [InlineData("open settings")]
    public Task Failed_command_commit_keeps_text_without_claiming_success_or_replaying(string command) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            ClickNewChat(f);
            await f.View.Operation.WaitAsync(f.Native.Token);
            var session = f.Model.SelectedSessionRecord!.Authority.SessionId;
            f.Window.KeyTextInput(command);
            f.Gate.RejectCommandCommit = true;
            ClickSend(f);
            await f.View.Operation.WaitAsync(f.Native.Token);
            await f.Settle();
            f.Gate.RejectedCommands.Should().Be(1);
            f.Model.IsConversationStatusFailure.Should().BeTrue();
            if (command is "open settings")
            { f.Model.ConversationStatus.Should().Contain("affected item").And.NotContain("didn't run"); }
            else
            { f.Model.ConversationStatus.Should().Contain("help reply").And.Contain("No model is needed").And.NotContain("affected item"); }
            f.Model.ComposerBody.Should().Be(command);
            f.Model.KoraEntries.Should().BeEmpty();
            (await f.Native.Interactions.ReadKoraEntriesAsync(session, f.Native.Token)).Should().BeEmpty();
            (await f.Native.Interactions.ReadMetadataAsync(session, f.Native.Token)).Metadata!.NameSource
                .Should().Be(SessionNameSource.AutomaticPlaceholder);
            f.Admission.Calls.Should().Be(0);
        });

    private static void ClickSend(Fixture f)
    {
        f.Window.UpdateLayout();
        var button = f.View.FindControl<Button>("SubmitMessage")!;
        button.IsEffectivelyEnabled.Should().BeTrue(f.Model.Status);
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), f.Window)!.Value;
        f.Window.MouseMove(point);
        f.Window.MouseDown(point, MouseButton.Left);
        f.Window.MouseUp(point, MouseButton.Left);
    }
}
