using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Core.Conversation;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChatEnterUsesTheSendButtonOnceAndKeepsShiftNewlinesAndLivePreferences(bool expanded)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            if (!expanded) { await f.Run("collapse conversation"); }
            var window = f.Window!;
            var view = window.SessionView;
            var editor = view.FindControl<TextBox>("SessionComposer")!;
            var defaults = PromptSubmissionDefaults.Default;
            f.Model.BindPromptSubmissionDefaults(() => defaults);
            var clicks = 0;
            view.FindControl<Button>("SubmitMessage")!.Click += (_, _) => clicks++;
            editor.Focus().Should().BeTrue();
            window.KeyTextInput("pasted\r\nmessage");
            editor.Text.Should().Be("pasted\r\nmessage");
            window.KeyPress(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, "\r");
            window.KeyRelease(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, "\r");
            editor.Text.Should().Be("pasted\r\nmessage" + Environment.NewLine);
            clicks.Should().Be(0);
            f.Model.KoraEntries.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);

            defaults = defaults with { EnterSubmits = false };
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            editor.Text.Should().Be("pasted\r\nmessage" + Environment.NewLine + Environment.NewLine);
            clicks.Should().Be(0);
            f.Model.ComposerBody.Should().Be(editor.Text);

            defaults = defaults with { EnterSubmits = true };
            const string command = "what version are you running";
            editor.Text = command;
            Dispatcher.UIThread.RunJobs();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await view.Operation;
            Dispatcher.UIThread.RunJobs();
            clicks.Should().Be(1);
            f.Model.KoraEntries.Should().ContainSingle().Which.Command.Should().Be(command);
            f.Model.ComposerBody.Should().BeEmpty();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            clicks.Should().Be(1, "an empty composer must not dispatch another send");
            f.Admission.Calls.Should().Be(0, "the native route uses the existing Kora command path, not a model");
            f.Native.Voice.StartCalls.Should().Be(0);
        });
    }

    [Fact]
    public async Task ChatEnterPreservesTheExistingModelsOffGuardAndUnsentText()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("disable local models");
            await f.Run("disable hosted models");
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var view = f.Window!.SessionView;
            var editor = view.FindControl<TextBox>("SessionComposer")!;
            editor.Text = "keep this unsent";
            Dispatcher.UIThread.RunJobs();
            editor.Focus().Should().BeTrue();
            f.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            f.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            await view.Operation;
            Dispatcher.UIThread.RunJobs();

            f.Model.ComposerBody.Should().Be("keep this unsent");
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Model.KoraEntries.Should().BeEmpty();
            f.Model.ConversationStatusFeedback.Should().NotBeNull();
            f.Model.IsConversationStatusFailure.Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
        });
    }
}
