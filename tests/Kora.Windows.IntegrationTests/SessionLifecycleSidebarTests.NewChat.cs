using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionLifecycleSidebarTests
{
    [Fact]
    public Task Creation_failure_keeps_the_original_draft_and_never_retries_automatically() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            f.Model.ComposerBody = "not a request";
            var before = await f.ReadMetadata();
            using var release = new ManualResetEventSlim();
            f.Native.Interactions.BindSessionPermissionDefault(() =>
            {
                if (!release.Wait(TimeSpan.FromSeconds(30), f.Native.Token)) { throw new TimeoutException(); }
                return (SessionPermissionLevel)99;
            });
            f.Window.UpdateLayout();
            f.View.FindControl<Button>("NewConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            try { f.Window.KeyTextInput("recover me"); }
            finally { release.Set(); }
            await f.View.Operation.WaitAsync(f.Native.Token);
            await f.Settle();
            f.Model.Status.Should().Contain("couldn't confirm");
            f.Model.SelectedSessionRecord.Should().Be(f.Target);
            f.Model.ComposerBody.Should().Be("not a request");
            (await f.ReadMetadata()).Records.Should().Equal(before.Records);
            var unbound = PendingNewChatEditor(f);
            unbound.Text.Should().Be("recover me");
            unbound.IsReadOnly.Should().BeTrue();
            f.Window.KeyPress(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, "\r");
            f.View.FindControl<Button>("DiscardNewChatInput")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            unbound.Text.Should().BeNullOrEmpty();
            f.Model.ComposerBody.Should().Be("not a request");
            f.Admission.Calls.Should().Be(0);
        });

    private static TextBox PendingNewChatEditor(Fixture f) =>
        f.View.FindControl<Grid>("NewChatTextHost")!.Children.OfType<TextBox>().Single();

    private static void ClickNewChat(Fixture f)
    {
        var button = f.View.FindControl<Button>("NewConversation")!;
        f.Window.UpdateLayout();
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), f.Window)!.Value;
        f.Window.MouseMove(point);
        f.Window.MouseDown(point, MouseButton.Left);
        f.Window.MouseUp(point, MouseButton.Left);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public Task Sidebar_accepts_text_during_commit_and_hands_off_only_to_the_exact_new_session(bool supersede, bool moveFocus) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            f.Model.ComposerBody = "prior draft";
            f.Model.BindPromptSubmissionDefaults(static () => PromptSubmissionDefaults.Default with { EnterSubmits = true });
            var before = await f.ReadMetadata();
            var clicks = 0;
            f.View.FindControl<Button>("SubmitMessage")!.Click += (_, _) => clicks++;
            f.Gate.Arm();
            ClickNewChat(f);
            var operation = f.View.Operation;
            var editor = PendingNewChatEditor(f);
            try
            {
                f.Window.KeyTextInput("abc");
                editor.IsFocused.Should().BeTrue();
                editor.Text.Should().Be("abc");
                await f.Gate.Entered.Task.WaitAsync(f.Native.Token);
                using (f.Window.CaptureRenderedFrame()) { }
                editor.Bounds.Height.Should().BeGreaterThan(0);
                var composer = f.View.FindControl<TextBox>("SessionComposer")!;
                editor.FontSize.Should().Be(composer.FontSize);
                editor.MinHeight.Should().Be(composer.MinHeight);
                editor.Padding.Should().Be(composer.Padding);
                f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                f.Window.KeyPress(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, "\r");
                f.Window.KeyRelease(Key.Enter, RawInputModifiers.Control, PhysicalKey.Enter, "\r");
                f.View.FindControl<Button>("NewConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                f.View.Operation.Should().BeSameAs(operation);
                editor.CaretIndex = 1;
                f.Window.KeyTextInput("X");
                editor.Text.Should().Be("aXbc");
                f.Model.SelectedSessionRecord.Should().Be(f.Target);
                f.Model.ComposerBody.Should().Be("prior draft");
                f.Model.CanSubmitConversation.Should().BeFalse();
                if (supersede) { f.View.FindControl<TabControl>("ConversationTabs")!.SelectedIndex = 1; }
                if (moveFocus) { f.View.FindControl<Button>("NewConversation")!.Focus().Should().BeTrue(); }
            }
            finally { f.Gate.Release(); }
            await operation.WaitAsync(f.Native.Token);
            if (supersede)
            {
                editor.Text.Should().Be("aXbc");
                editor.IsReadOnly.Should().BeTrue();
                f.Model.SelectedSessionRecord.Should().Be(f.Target);
                f.Model.ComposerBody.Should().Be("prior draft");
                f.Window.Hide();
                editor.Text.Should().BeNullOrEmpty();
            }
            else
            {
                if (moveFocus) { f.View.FindControl<Button>("NewConversation")!.IsFocused.Should().BeTrue(); }
                else
                {
                    f.View.FindControl<TextBox>("SessionComposer")!.IsFocused.Should().BeTrue();
                    f.Window.KeyTextInput("Y");
                }
                var expected = moveFocus ? "aXbc" : "aXYbc";
                f.Model.ComposerBody.Should().Be(expected);
                editor.Text.Should().BeNullOrEmpty();
                var current = f.Model.SelectedSessionRecord!;
                f.Model.CanSubmitConversation.Should().BeTrue();
                f.View.FindControl<ListBox>("ActiveSessionList")!.SelectedItem.Should().Be(current);
                await f.Settle();
                f.Model.ComposerBody.Should().Be(expected);
                before.Records.Should().NotContain(current);
                await f.Select(f.Target);
                f.Model.ComposerBody.Should().Be("prior draft");
            }
            (await f.ReadMetadata()).Records.Should().HaveCount(before.Records.Length + 1);
            clicks.Should().Be(0);
            f.Admission.Calls.Should().Be(0);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Uncommitted_or_retired_creation_never_retargets_input(bool revoke) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var f = new Fixture();
            await f.Initialize();
            await f.Select(f.Target);
            f.Model.ComposerBody = "prior text";
            var before = await f.ReadMetadata();
            f.Gate.Arm();
            ClickNewChat(f);
            var operation = f.View.Operation;
            var editor = PendingNewChatEditor(f);
            try
            {
                f.Window.KeyTextInput("early");
                editor.Text.Should().Be("early");
                f.Model.ComposerBody.Should().Be("prior text");
                await f.Gate.Entered.Task.WaitAsync(f.Native.Token);
                f.Model.SelectedSessionRecord.Should().Be(f.Target);
                f.Model.CanSubmitConversation.Should().BeFalse();
                f.Model.Sessions.Should().NotContain(row => !before.Records.Contains(row));
                if (revoke) { f.Native.Access.SetOpen(false); }
                else { f.Window.Hide(); }
            }
            finally { f.Gate.Release(); }
            await operation.WaitAsync(f.Native.Token);
            editor.Text.Should().BeNullOrEmpty();
            f.Admission.Calls.Should().Be(0);
            if (revoke)
            {
                f.Model.CanCompose.Should().BeFalse();
                f.Model.ComposerBody.Should().BeEmpty();
                f.Native.Access.SetOpen(true);
                (await f.ReadMetadata()).Records.Should().Equal(before.Records);
            }
            else
            {
                f.Model.SelectedSessionRecord.Should().Be(f.Target);
                f.Model.ComposerBody.Should().Be("prior text");
                (await f.ReadMetadata()).Records.Should().HaveCount(before.Records.Length + 1);
            }
        });
}
