using System.Text.Json;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public Task MessageReplacementUsesOnlyTheReviewedActivePrefixAcrossRestart() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            const string draft = "  unsent e\u0301\r\nkeep this  ";
            const string replacement = "  changed question  ";
            var adapter = new NativeRetryAdapter { TimeoutSecond = false };
            await using (var composition = new Composition(f, adapter: adapter))
            {
                var model = composition.Model;
                var window = new ChatTestWindow(model);
                window.Show();
                try
                {
                    await model.RefreshAsync();
                    await model.SelectAsync(model.Sessions.Single());
                    string[] prompts = ["active prefix", "original question", "later question"];
                    foreach (var prompt in prompts)
                    {
                        model.ComposerBody = prompt;
                        await model.SubmitConversationAsync();
                    }
                    await model.ReadConversationAsync();
                    model.ComposerBody = draft;
                    var original = model.ConversationMessages[1];
                    var later = model.ConversationMessages[2];
                    var chat = window.Chat;
                    await ClickMessageAction(chat, "EditConversationMessage", original);
                    var editor = chat.FindControl<TextBox>("EditedMessage")!;
                    editor.IsEffectivelyVisible.Should().BeTrue();
                    editor.Text.Should().Be(original.Body);
                    editor.Text = replacement;
                    var review = chat.FindControl<Button>("ReviewMessageEdit")!;
                    review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await chat.Operation;
                    model.NativeRetryReviewText.Should().Contain(replacement).And.Contain("Later messages: 1.");
                    var stale = model.CaptureNativeRetryDecision();
                    editor.Text = "different text";
                    model.HasNativeRetryReview.Should().BeFalse();
                    await stale();
                    chat.FindControl<Button>("CancelMessageEdit")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    model.HasMessageEdit.Should().BeFalse();
                    model.ComposerBody.Should().Be(draft);
                    model.ConversationMessages.Should().HaveCount(3);
                    f.Count("conversation_retry_links").Should().Be(0);
                    adapter.Calls.Should().Be(3);

                    await ClickMessageAction(chat, "EditConversationMessage", original);
                    editor.Text = replacement;
                    review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await chat.Operation;
                    var confirm = chat.FindControl<Button>("ConfirmNativeRetry")!;
                    confirm.Content.Should().Be("Send edited message");
                    var once = model.CaptureNativeRetryDecision();
                    Press(confirm);
                    await chat.Operation.WaitAsync(f.Token);
                    await once();
                    adapter.Calls.Should().Be(4, model.ConversationStatus);
                    model.ComposerBody.Should().Be(draft);
                    model.ObservedConversationMessages.Select(item => item.Body).Should().Equal("active prefix", replacement);
                    AssertRequest(adapter.Inputs[3], replacement, "active prefix", "answer for active prefix");
                    foreach (var item in new[] { original, later })
                    {
                        (await f.Store.ReadConversationMessageAsync(f.Request.SessionId, item.Request.RequestId, f.Token)).Should().Be(item);
                    }

                    var edited = model.ObservedConversationMessages.Last();
                    window.UpdateLayout();
                    var retry = chat.GetVisualDescendants().OfType<Button>().Single(button =>
                        button.Name is "RetryConversationMessage" && ReferenceEquals(button.DataContext, edited));
                    Press(retry);
                    await chat.Operation.WaitAsync(f.Token);
                    model.NativeRetryReviewText.Should().Contain(replacement);
                    confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await chat.Operation.WaitAsync(f.Token);
                    model.ComposerBody.Should().Be(draft);
                    adapter.Calls.Should().Be(5, model.ConversationStatus);
                    AssertRequest(adapter.Inputs[4], replacement, "active prefix", "answer for active prefix");
                    model.ObservedConversationMessages.Select(item => item.Body).Should().Equal("active prefix", replacement);
                    f.Count("conversation_messages").Should().Be(5);
                    f.Count("conversation_retry_links").Should().Be(2);

                    void Press(Button button)
                    {
                        window.UpdateLayout();
                        Dispatcher.UIThread.RunJobs();
                        button.Focus().Should().BeTrue();
                        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                    }
                }
                finally { window.Close(); model.Close(); await model.JoinStoreWorkAsync(); }
            }

            f.Reopen();
            await f.Store.InitializeAsync(f.Token);
            var next = new NativeRetryAdapter { TimeoutSecond = false };
            await using var reopened = new Composition(f, adapter: next);
            var restored = reopened.Model;
            await restored.RefreshAsync();
            await restored.SelectAsync(restored.Sessions.Single());
            await restored.ReadConversationAsync();
            restored.ConversationMessages.Select(item => item.Body).Should().Equal("active prefix", replacement);
            next.Calls.Should().Be(0);
            restored.ComposerBody = "next turn";
            await restored.SubmitConversationAsync();
            AssertRequest(next.Inputs.Should().ContainSingle().Which, "next turn",
                "active prefix", "answer for active prefix", replacement, "answer for " + replacement);
            restored.Close();

            static void AssertRequest(string input, string prompt, params string[] history)
            {
                using var wire = JsonDocument.Parse(input);
                wire.RootElement.GetProperty("UserRequest").GetString().Should().Be(prompt);
                var evidence = wire.RootElement.GetProperty("Evidence").EnumerateArray().Select(item =>
                {
                    using var content = JsonDocument.Parse(item.GetProperty("Content").GetString()!);
                    return content.RootElement.GetProperty("Body").GetString();
                });
                evidence.Should().Equal(history);
            }
        });

    [Fact]
    public Task MessageReplacementRejectsCommandsAndStaleReviewButKeepsAnAcceptedFailure() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new NativeRetryAdapter { UnavailableSecond = true };
            await using var composition = new Composition(f, adapter: adapter);
            var model = composition.Model;
            var window = new ChatTestWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync();
                var target = model.Sessions.Single();
                await model.SelectAsync(target);
                model.ComposerBody = "original question";
                await model.SubmitConversationAsync();
                await model.ReadConversationAsync();
                var original = model.ConversationMessages.Single();
                model.ComposerBody = "do not send this";
                await ClickMessageAction(window.Chat, "EditConversationMessage", original);
                string[] invalid = ["   ", "  /delete session", "ask about AI service settings: which model?"];
                foreach (var blocked in invalid)
                {
                    model.EditedMessageBody = blocked;
                    await model.ReviewMessageEditAsync(static () => true);
                    model.HasNativeRetryReview.Should().BeFalse();
                    adapter.Calls.Should().Be(1);
                }
                model.EditedMessageBody = "new question";
                await model.ReviewMessageEditAsync(static () => true);
                model.HasNativeRetryReview.Should().BeTrue(model.ConversationStatus);
                await RetainContentCommand(composition.Workspace, target, "show time", "time", "later reply", f.Token);
                await model.ConfirmNativeRetryAsync();
                model.ConversationStatus.Should().Contain("Not sent");
                model.EditedMessageBody.Should().Be("new question");
                f.Count("conversation_retry_links").Should().Be(0);
                model.ConversationMessages.Should().ContainSingle().Which.Should().Be(original);
                adapter.Calls.Should().Be(1);
                await model.ReviewMessageEditAsync(static () => true);
                model.NativeRetryReviewText.Should().Contain("Command replies: 1.");
                await model.ConfirmNativeRetryAsync();
                adapter.Calls.Should().Be(2, model.ConversationStatus);
                var failed = model.ObservedConversationMessages.Single();
                failed.Body.Should().Be("new question");
                failed.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
                failed.AssistantResponse.Should().BeNull();
                model.KoraEntries.Should().BeEmpty();
                model.ComposerBody.Should().Be("do not send this");
                var path = await f.Store.ReadConversationPathAsync(f.Request.SessionId, f.Token);
                path.Active.Should().ContainSingle().Which.Request.Should().Be(failed.Request);
                path.IsActive(original).Should().BeFalse();
            }
            finally { window.Close(); model.Close(); }
        });
}
