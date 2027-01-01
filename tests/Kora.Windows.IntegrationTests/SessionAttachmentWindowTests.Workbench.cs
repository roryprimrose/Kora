using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Controls;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Tools.Files;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionAttachmentWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComposerUsesTheSameReviewedCopyForInspectionAndExplicitQuestions(bool changeSelection)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            var checkpoint = new InspectionCheckpoint();
            storage.Reopen(checkpoint);
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sessions = WindowsSqliteSessionWorkspaceTests.Service(storage, access);
            var capture = new Capture();
            var audit = new Audit();
            using var preview = new LocalFilePreview(capture, audit, storage.Time, NullLogger<LocalFilePreview>.Instance);
            await using var files = new SessionFileAttachmentService(sessions, access,
                new LocalSessionFileAttach(capture, audit, storage.Time, NullLogger<LocalFilePreview>.Instance),
                new LocalFileSearch(preview, new LocalFileLexicalRetrieval(), audit, storage.Time, NullLogger<LocalFileSearch>.Instance),
                storage.Time, audit, NullLogger<SessionFileAttachmentService>.Instance);
            using var controller = new SessionAttachmentWindowController(native.Main.ReportHostInteractionFailure,
                files, sessions, access, new Picker());
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            controller.BindWorkbench(responses.PrepareWorkbenchOwner);
            var conversation = new SessionConversationService(storage.Store, storage.Store, sessions, access,
                new UnavailableModelAdmission(), storage.Time, NullLogger<SessionConversationService>.Instance);
            await using var workspace = new SessionsWindowController(native.Main, sessions, native.Evidence, access,
                NullLogger<SessionsViewModel>.Instance, attachments: controller, conversation: conversation);
            workspace.CreateInteraction = (model, owner) => responses.PrepareSessions(model, owner);
            workspace.Bind();
            await workspace.ShowInteractionAsync(false, static () => true);
            var shell = responses.PrepareWorkbenchOwner();
            var chat = shell.SessionView;
            var model = (SessionsViewModel)chat.DataContext!;
            model.SelectedSessionRecord!.Authority.SessionId.Should().Be(storage.Request.SessionId);
            var toggle = chat.FindControl<ToggleButton>("AttachmentButton")!;
            var attach = chat.FindControl<Button>("AttachFile")!;
            var answer = chat.FindControl<Button>("AnswerAttachment")!;
            var inspect = chat.FindControl<Button>("InspectAttachment")!;
            var browse = chat.FindControl<Button>("BrowseAttachments")!;
            var separator = chat.FindControl<Separator>("AttachmentSeparator")!;
            chat.BindAttachmentCatalogue(() => throw new InvalidOperationException("The catalogue must not open."));

            async Task OpenMenu()
            {
                toggle.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                await chat.Operation;
                toggle.IsChecked.Should().BeTrue();
                browse.IsVisible.Should().BeTrue();
            }

            async Task<LocalFilePreviewView> Choose(Button button)
            {
                button.IsVisible.Should().BeTrue($"{button.Name} should be offered");
                button.IsEffectivelyEnabled.Should().BeTrue($"{button.Name} should be available");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await chat.Operation;
                controller.View.Should().NotBeNull($"{button.Name}: {model.Status} {model.ConversationStatus}");
                return controller.View!;
            }

            static Task PressReview(LocalFilePreviewView view, string caption)
            {
                view.UpdateLayout();
                var button = view.GetVisualDescendants().OfType<Button>().Single(item =>
                    string.Equals(item.Content as string, caption, StringComparison.Ordinal));
                return ((AsyncCommand)button.Command!).ExecuteAsync();
            }

            await OpenMenu();
            answer.IsVisible.Should().BeFalse();
            inspect.IsVisible.Should().BeFalse();
            separator.IsVisible.Should().BeTrue();
            inspect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            controller.View.Should().BeNull();
            toggle.IsChecked.Should().BeTrue();
            var review = await Choose(attach);
            capture.Reads.Should().Be(0);
            storage.Count("session_file").Should().Be(0);
            await PressReview(review, "Confirm: capture and retain this exact file for this Session");
            var copy = await files.Read(storage.Request.SessionId, storage.Token);
            copy.Should().NotBeNull();
            review.ClearAndClose();
            Dispatcher.UIThread.RunJobs();
            if (changeSelection)
            {
                checkpoint.MetadataRead = () => throw new IOException("Metadata unavailable.");
                await OpenMenu();
                inspect.IsVisible.Should().BeFalse();
                answer.IsVisible.Should().BeFalse();
                chat.FindControl<TextBlock>("AttachmentMenuStatus")!.Text.Should().Contain("couldn't check");
                toggle.IsChecked = false;

                var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using var release = new ManualResetEventSlim();
                checkpoint.MetadataRead = () =>
                {
                    reading.TrySetResult();
                    release.Wait(TimeSpan.FromSeconds(30), storage.Token).Should().BeTrue();
                };
                toggle.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                var pending = chat.Operation;
                try
                {
                    await reading.Task.WaitAsync(TimeSpan.FromSeconds(30), storage.Token);
                    await model.SelectAsync(null);
                    toggle.IsChecked.Should().BeFalse();
                }
                finally { release.Set(); }
                await pending;
                await OpenMenu();
                attach.IsVisible.Should().BeFalse();
                inspect.IsVisible.Should().BeFalse();
                answer.IsVisible.Should().BeFalse();
                separator.IsVisible.Should().BeFalse();
                browse.IsFocused.Should().BeTrue();
                controller.View.Should().BeNull();
                return;
            }

            model.ComposerBody = "a different unsent message";
            access.CanControl = false;
            await OpenMenu();
            answer.IsVisible.Should().BeFalse();
            inspect.IsVisible.Should().BeTrue();
            inspect.IsFocused.Should().BeTrue();
            toggle.IsChecked = false;
            access.CanControl = true;
            await OpenMenu();
            answer.IsVisible.Should().BeTrue();
            var inspection = await Choose(inspect);
            inspection.GetVisualDescendants().OfType<Button>().Should().Contain(button =>
                string.Equals(button.Content as string, "Review Remove attachment and Kora copies", StringComparison.Ordinal));
            inspection.ClearAndClose();
            Dispatcher.UIThread.RunJobs();
            await OpenMenu();
            var ask = await Choose(answer);
            ask.GetVisualDescendants().OfType<TextBox>().Single(box =>
                box.PlaceholderText?.StartsWith("Question about", StringComparison.Ordinal) == true).Text.Should().BeNullOrEmpty();
            ask.GetVisualDescendants().OfType<Button>().Single(button =>
                (button.Content as string)?.StartsWith("Consent once:", StringComparison.Ordinal) == true).IsEnabled.Should().BeFalse();
            ask.ClearAndClose();
            capture.Reads.Should().Be(1);
            storage.Count("conversation_messages").Should().Be(0);
            (await files.Read(storage.Request.SessionId, storage.Token))!.File.Reference.Should().Be(copy!.File.Reference);
            model.ComposerBody.Should().Be("a different unsent message");
            await OpenMenu();
            var removal = await Choose(inspect);
            await PressReview(removal, "Review Remove attachment and Kora copies");
            await PressReview(removal, "Confirm: Remove attachment and Kora copies");
            await OpenMenu();
            attach.IsVisible.Should().BeTrue();
            inspect.IsVisible.Should().BeFalse();
            answer.IsVisible.Should().BeFalse();
            capture.Reads.Should().Be(1);
        });
    }

    [Theory]
    [InlineData("hide-pending")]
    [InlineData("hide-source")]
    [InlineData("minimize-source")]
    [InlineData("tab-source")]
    public async Task HostedAttachmentUsesSameShellForSeparateCaptureAndExactRetainedReader(string action)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteSessionWorkspaceTests.FinishAsync(storage, HostTaskState.Succeeded);
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var native = new NativeUxFixtureSession(parent);
            await native.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sessions = WindowsSqliteSessionWorkspaceTests.Service(storage, access);
            var capture = new Capture();
            var audit = new Audit();
            using var preview = new LocalFilePreview(capture, audit, storage.Time, NullLogger<LocalFilePreview>.Instance);
            await using var files = new SessionFileAttachmentService(sessions, access,
                new LocalSessionFileAttach(capture, audit, storage.Time, NullLogger<LocalFilePreview>.Instance),
                new LocalFileSearch(preview, new LocalFileLexicalRetrieval(), audit, storage.Time, NullLogger<LocalFileSearch>.Instance),
                storage.Time, audit, NullLogger<SessionFileAttachmentService>.Instance);
            var failures = new List<string>();
            using var controller = new SessionAttachmentWindowController(failures.Add, files, sessions, access, new Picker());
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            controller.BindWorkbench(responses.PrepareWorkbenchOwner);
            var windows = new List<Window>();
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => windows.Add(window));
            var target = await storage.Store.ReadMetadataAsync(storage.Request.SessionId, storage.Token);
            await controller.Open(target, attach: true, static () => true, storage.Token);
            var view = controller.View!;
            var shell = (ResponseWindow)view.Owner;
            var confirm = view.GetVisualDescendants().OfType<Button>().Single(button =>
                string.Equals(button.Content as string, "Confirm: capture and retain this exact file for this Session", StringComparison.Ordinal));
            capture.Reads.Should().Be(0);
            storage.Count("session_file").Should().Be(0);
            if (action is not "hide-pending")
            {
                await ((AsyncCommand)confirm.Command!).ExecuteAsync();
                capture.Reads.Should().Be(1);
                storage.Count("session_file").Should().Be(1);
                var retained = (await files.Read(target.Authority.SessionId, storage.Token))!;
                view.GetVisualDescendants().OfType<NamedTextBlock>().Should().Contain(block =>
                    string.Equals(block.Text, Capture.Text, StringComparison.Ordinal));
                var query = view.GetVisualDescendants().OfType<TextBox>().Single(box =>
                    box.PlaceholderText?.StartsWith("Untrusted lexical query", StringComparison.Ordinal) == true);
                query.Text = "café";
                var search = view.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(button.Content as string, "Search selected immutable revision locally", StringComparison.Ordinal));
                await ((AsyncCommand)search.Command!).ExecuteAsync();
                var rows = view.GetVisualDescendants().OfType<ListBox>().Single();
                rows.SelectedItem = rows.ItemsSource!.Cast<LocalFileCitation>().Single();
                var navigate = view.GetVisualDescendants().OfType<Button>().Single(button =>
                    string.Equals(button.Content as string, "Show exact cited source span", StringComparison.Ordinal));
                await ((AsyncCommand)navigate.Command!).ExecuteAsync();
                view.GetVisualDescendants().OfType<NamedTextBlock>().Should().Contain(block =>
                    block.IsFocused && string.Equals(block.Text, Capture.Text, StringComparison.Ordinal));
                capture.Reads.Should().Be(1, "search and citations use the retained copy, not a fresh original-path read");
                (await files.Read(target.Authority.SessionId, storage.Token))!.File.Reference.Should().Be(retained.File.Reference);
            }
            if (action is "minimize-source")
            { shell.WindowState = WindowState.Minimized; shell.WindowState = WindowState.Normal; }
            else if (action is "tab-source")
            {
                var other = new TextBlock { Text = "Another exact review" };
                shell.ShowNativeReview(other, "Another exact review", other, static () => true, _ => { });
            }
            else { shell.Hide(); shell.Show(); shell.Activate(); }
            view.Content.Should().BeNull();
            controller.View.Should().BeNull();
            confirm.Command.Should().BeNull();
            capture.Reads.Should().Be(action is "hide-pending" ? 0 : 1);
            storage.Count("session_file").Should().Be(action is "hide-pending" ? 0 : 1);
            storage.Count("conversation_messages").Should().Be(0);
            windows.Distinct().Should().Equal(shell);
            failures.Should().BeEmpty();
        });
    }
}
