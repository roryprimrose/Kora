using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Application.Presentation;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task ReadingSizeReflowsBuiltInQuestionsAndRepliesInOpenAndRevisitedChats()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var window = f.Window!;
            var main = f.Native.Main;
            using var typography = HeadlessTestApp.Typography.Bind(main);
            using var settings = new SettingsWindowController(main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            f.Model.ComposerBody = "What can you do?";
            await f.Model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            var entry = f.Model.KoraEntries.Should().ContainSingle().Which;
            var baseline = Measure();
            baseline.Font.Should().Be(13);
            baseline.Lines.Should().BeGreaterThan(1);

            main.ShowSettings();
            var pane = (SettingsView)window.PresentedHostedView!;
            pane.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!.SelectedIndex = 0;
            window.UpdateLayout();
            var field = pane.GetVisualDescendants().OfType<Kora.Controls.SettingsSlider>()
                .Single(control => control.Label is "App text size");
            var slider = field.FindControl<Slider>("SliderInput")!;
            var label = field.FindControl<TextBlock>("ValueLabel")!;
            var labelSize = label.FontSize;
            slider.Focus().Should().BeTrue();
            window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
            window.KeyRelease(Key.End, RawInputModifiers.None, PhysicalKey.End, null);
            Dispatcher.UIThread.RunJobs();
            await main.AppearanceUpdate;
            Dispatcher.UIThread.RunJobs();
            main.ReaderTextScalePercent.Should().Be(200);
            label.FontSize.Should().Be(labelSize * 2);
            window.FindControl<Button>("SessionsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            await window.SessionView.Operation;
            var large = Measure();
            large.Font.Should().Be(26);
            large.Lines.Should().BeGreaterThan(baseline.Lines);
            large.Height.Should().BeGreaterThan(baseline.Height);
            large.QuestionHeight.Should().BeGreaterThan(baseline.QuestionHeight);

            await f.Model.OpenAsync(f.Model.Sessions.First(row => row.Authority.SessionId != entry.Request.SessionId
                && row.Authority.IsActive));
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority.SessionId == entry.Request.SessionId));
            Measure().Should().Be(large);
            await f.Run("collapse conversation");
            window.IsExpanded.Should().BeFalse();
            Measure().Font.Should().Be(26);
            await main.ResetReaderTextScaleCommand.ExecuteAsync();
            await main.AppearanceUpdate;
            Measure().Font.Should().Be(13);
            await f.Run("show sessions");
            Measure().Should().Be(baseline);
            f.Admission.Calls.Should().Be(0);

            (double Font, int Lines, double Height, double QuestionHeight) Measure()
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var text = window.SessionView.GetVisualDescendants().OfType<TextBlock>()
                    .Where(line => line.IsEffectivelyVisible).ToArray();
                var question = text.Single(line => line.Name is "ContentCommandText");
                var title = text.OfType<SelectableTextBlock>().Single(line => line.Name is "ContentTitleText");
                var body = text.OfType<SelectableTextBlock>().Single(line => line.Name is "ContentReplyText");
                ChatMarkdownBlock.GetTextScalePercent(body).Should().Be(main.ReaderTextScalePercent);
                question.Text.Should().Be(entry.Command);
                title.Text.Should().Be(entry.Title);
                title.FontWeight.Should().Be(FontWeight.SemiBold);
                body.Text.Should().Be(entry.Body);
                question.FontSize.Should().Be(body.FontSize);
                title.FontSize.Should().Be(body.FontSize);
                var result = (body.FontSize, body.TextLayout.TextLines.Count, body.Bounds.Height, question.Bounds.Height);
                TestContext.Current.TestOutputHelper?.WriteLine($"Reply font, lines, height and question height: {result}");
                return result;
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RetainedBuiltInCommandsNameOnlyNewAutomaticChatsWithoutAnyModelWork(bool spoken)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.NewChatAsync();
            var target = f.Model.SelectedSessionRecord!;
            const string command = "what version are you running";
            if (spoken)
            {
                var recorder = (IChatReplyRecorder)f.Model;
                var admission = await recorder.AdmitSpokenCommandAsync(command);
                admission.Should().NotBeNull();
                await recorder.RetainAsync(admission!, new ChatCommandResult(true, KoraEntryRetention.Content,
                    KoraEntryOutcome.Information, "Kora version", "A genuine built-in reply"));
            }
            else
            {
                f.Model.ComposerBody = command;
                await f.Model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            }
            Dispatcher.UIThread.RunJobs();
            var named = await f.Native.Interactions.ReadMetadataAsync(target.Authority.SessionId, f.Native.Token);
            named.Metadata!.Name.Value.Should().Be(command);
            named.Metadata.NameSource.Should().Be(Kora.Core.Storage.SessionNameSource.FirstPrompt);
            f.Model.SelectedSessionRecord.Should().Be(named);
            f.Model.Sessions.Should().Contain(named);
            f.Model.KoraEntries.Should().ContainSingle();
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task UnsentModelRefusalNeverNamesANewAutomaticChat()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("disable local models");
            await f.Run("disable hosted models");
            await f.Run("show sessions");
            await f.Model.NewChatAsync();
            var target = f.Model.SelectedSessionRecord!;
            f.Model.ComposerBody = "Please help plan my trip";
            await f.Model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            (await f.Native.Interactions.ReadMetadataAsync(target.Authority.SessionId, f.Native.Token)).Should().Be(target);
            f.Model.ComposerBody.Should().Be("Please help plan my trip");
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Model.KoraEntries.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData("Kora, what version are you running")]
    [InlineData("what version are you running")]
    [InlineData("  WHAT version are you running?! ")]
    public async Task KoraCommandTypedInAChatKeepsKorasReplyInThatChatWithoutAModelTurn(string command)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var view = f.Window!.SessionView;
            f.Model.ComposerBody = command;

            view.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();

            var entry = f.Model.KoraEntries.Should().ContainSingle().Subject;
            entry.Request.SessionId.Should().Be(f.Conversation.Authority.SessionId);
            entry.Command.Should().Be(command);
            entry.Retention.Should().Be(KoraEntryRetention.Content);
            entry.Title.Should().Be(f.Native.Main.ResponseTitle);
            f.Model.ConversationMessages.Should().BeEmpty("a Kora command is not a model message");
            f.Admission.Calls.Should().Be(0);
            f.Model.ComposerBody.Should().BeEmpty();
            view.FindControl<ItemsControl>("LeadingKoraEntryItems")!.ItemCount.Should().Be(1);
            var feedback = view.GetVisualDescendants().OfType<Kora.Controls.FeedbackActionsView>()
                .Single(current => ReferenceEquals(current.Entry, entry));
            feedback.Model.Should().BeSameAs(f.Native.Main);
            feedback.Entry.Should().BeSameAs(entry);
            feedback.FeedbackFactory.Should().NotBeNull();

            await f.Model.OpenAsync(f.Model.Sessions.First(row => row.Authority.SessionId != f.Conversation.Authority.SessionId
                && row.Authority.IsActive));
            f.Model.KoraEntries.Should().BeEmpty("another session shows only its own replies");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority.SessionId == f.Conversation.Authority.SessionId));
            f.Model.KoraEntries.Should().ContainSingle().Which.Should().Be(entry);
        });
    }

    [Theory]
    [InlineData("help me write a story")]
    [InlineData("what version are you")]
    public async Task A_partial_or_extended_phrase_is_an_ordinary_model_message(string text)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            f.Admission.AllowUnavailable = true;
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            f.Model.ComposerBody = text;
            await f.Model.SubmitConversationAsync(PromptSubmissionMode.Queue);
            f.Model.KoraEntries.Should().BeEmpty();
            f.Admission.Calls.Should().BeGreaterThan(0);
            await f.Model.ReadConversationAsync();
            f.Model.ConversationMessages.Should().ContainSingle().Which.Body.Should().Be(text);
        });
    }

    [Theory]
    [InlineData("please answer this", "edit")]
    [InlineData("Kora, please answer this", "session")]
    [InlineData("stop now", "privacy")]
    public async Task Models_off_keep_unmatched_text_and_offer_only_current_guarded_settings_navigation(string text, string retirement)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("disable local models");
            await f.Run("disable hosted models");
            f.Native.Main.LocalModelsEnabled.Should().BeFalse();
            f.Native.Main.HostedModelsEnabled.Should().BeFalse();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var view = f.Window!.SessionView;
            view.FindControl<TextBox>("SessionComposer")!.Text = text;
            // Settle the native edit before Submit captures revision-bound feedback.
            Dispatcher.UIThread.RunJobs();
            var submit = view.FindControl<Button>("SubmitMessage")!;
            submit.IsEnabled.Should().BeTrue();
            submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();
            f.Model.ComposerBody.Should().Be(text);
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Model.KoraEntries.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
            f.Model.ConversationStatus.Should().Be("No AI model is on or available for this session, so I couldn't answer your message. "
                + "Open Settings > Models to turn one on or check its setup. Your message is still here.");
            f.Model.ConversationStatusFeedback.Should().NotBeNull();
            f.Model.IsConversationStatusFailure.Should().BeTrue();
            var errorBrush = Avalonia.Media.Brushes.Red;
            f.Window!.Resources["KoraErrorBrush"] = errorBrush;
            Dispatcher.UIThread.RunJobs();
            var notice = view.FindControl<Border>("ConversationStatusLine")!;
            notice.IsEffectivelyVisible.Should().BeTrue();
            notice.BorderThickness.Should().Be(new Avalonia.Thickness(3, 0, 0, 0));
            notice.BorderBrush.Should().BeSameAs(errorBrush);
            notice.Classes.Should().Contain("failure");
            view.FindControl<Avalonia.Controls.Shapes.Path>("ConversationStatusWarningIcon")!.IsVisible.Should().BeTrue();
            view.FindControl<Avalonia.Controls.Shapes.Path>("ConversationStatusInfoIcon")!.IsVisible.Should().BeFalse();
            var warningText = view.FindControl<TextBlock>("ConversationStatusMessage")!;
            warningText.TextWrapping.Should().Be(Avalonia.Media.TextWrapping.Wrap);
            warningText.TextTrimming.Should().Be(Avalonia.Media.TextTrimming.None);
            var feedback = f.Model.ConversationStatusFeedback!;
            feedback.IsCurrent.Should().BeTrue();
            var action = feedback.Actions.Should().ContainSingle().Subject;
            action.SettingsPath.Should().Be("settings.models");
            action.Label.Should().Be("Open Settings > Models");
            var navigation = new ChatModelRecoveryNavigation();
            f.Native.Main.BindSettingsSectionNavigation(navigation);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => feedback.ExecuteAsync(f.Native.Main, action));
            navigation.Filters.Should().Equal("settings.models");
            if (retirement is "edit") { f.Model.ComposerBody = "new text"; }
            else if (retirement is "session")
            {
                await f.Model.OpenAsync(f.Model.Sessions.First(row => row.Authority.IsActive && row.Authority != f.Conversation.Authority));
                f.Model.IsConversationStatusFailure.Should().BeFalse("a later routine status must not inherit the warning's severity");
                notice.IsEffectivelyVisible.Should().BeFalse();
            }
            else
            {
                f.Native.Main.CloseForObservedPrivacyEvent("Synthetic feedback privacy closure", hidePresentation: true);
                await f.Native.Main.PrivacyClosureTask;
            }
            feedback.IsCurrent.Should().BeFalse();
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => feedback.ExecuteAsync(f.Native.Main, action));
            navigation.Filters.Should().ContainSingle("a retired link cannot navigate").Which.Should().Be("settings.models");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false, "none")]
    [InlineData(true, "none")]
    [InlineData(false, "hide-reshow")]
    [InlineData(true, "source")]
    public async Task Models_recovery_link_opens_the_hosted_settings_from_the_current_chat(bool expanded, string retirement)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("disable local models");
            await f.Run("disable hosted models");
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            if (!expanded) { await f.Run("collapse conversation"); }
            var window = f.Window!;
            var selected = f.Model.SelectedSessionRecord;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view =>
            {
                window.ShowHostedView(WorkbenchActivity.Settings, view);
                if (retirement is "hide-reshow")
                {
                    window.Hide();
                    window.Show();
                    HeadlessSession.SetActivation(window, true);
                }
                else if (retirement is "source") { f.Model.ComposerBody = "replacement unsent"; }
            });
            var chat = window.SessionView;
            chat.FindControl<TextBox>("SessionComposer")!.Text = "keep this unsent";
            Dispatcher.UIThread.RunJobs();
            chat.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await chat.Operation;
            Dispatcher.UIThread.RunJobs();
            HeadlessSession.SetActivation(window, true);
            window.UpdateLayout();
            var feedback = chat.GetVisualDescendants().OfType<Kora.Controls.FeedbackActionsView>()
                .Single(view => ReferenceEquals(view.Feedback, f.Model.ConversationStatusFeedback));
            var link = feedback.Children.OfType<HyperlinkButton>().Single();
            link.IsEnabled.Should().BeTrue();

            link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await feedback.WhenIdleAsync();
            Dispatcher.UIThread.RunJobs();

            window.IsExpanded.Should().BeTrue();
            window.ActiveActivity.Should().Be(WorkbenchActivity.Settings);
            var settingsView = window.PresentedHostedView.Should().BeOfType<SettingsView>().Which;
            settingsView.IsNativePresented.Should().Be(retirement is "none");
            var filter = settingsView.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!.Filter;
            if (retirement is "none") { filter.Should().Be("settings.models"); }
            else { filter.Should().NotBe("settings.models", "a retired source cannot finish navigation"); }
            f.Model.SelectedSessionRecord.Should().Be(selected);
            f.Model.ComposerBody.Should().Be(retirement is "source" ? "replacement unsent" : "keep this unsent");
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
            f.Native.Voice.StartCalls.Should().Be(0);
            f.Native.Main.LocalModelsEnabled.Should().BeFalse();
            f.Native.Main.HostedModelsEnabled.Should().BeFalse();
        });
    }

    private sealed class ChatModelRecoveryNavigation : ISettingsSectionNavigation
    {
        internal List<string> Filters { get; } = [];
        public Func<bool> CaptureLifetime() => static () => true;
        public void Navigate(SettingsSection section, Func<bool> admitted) =>
            throw new InvalidOperationException("The recovery link must use the existing Settings filter route.");
        public void ShowFilter(string query, Func<bool> admitted)
        {
            admitted().Should().BeTrue();
            Filters.Add(query);
        }
    }

    [Fact]
    public async Task SpokenCommandReplyIsKeptInTheCurrentChat()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice: true);
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var kept = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Model.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(SessionsViewModel.KoraEntries), StringComparison.Ordinal)
                    && f.Model.KoraEntries.Count != 0) { kept.TrySetResult(); }
            };
            f.Native.Main.BindVoiceOwnershipGate(static () => true);
            await f.Native.Main.SetVoiceConsentAsync(true);
            await f.Native.Main.BeginPushToTalkAsync();
            await f.Native.Main.EndPushToTalkAsync();

            f.Native.Voice.PublishTranscript(f.Native.Main.AssistantName + ", what version are you running");
            var deadline = Environment.TickCount64 + 30_000;
            while (!kept.Task.IsCompleted && Environment.TickCount64 < deadline)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.WhenAny(kept.Task, Task.Delay(50, f.Native.Token));
            }

            var entry = f.Model.KoraEntries.Should().ContainSingle().Subject;
            entry.Request.Origin.Should().Be(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
            entry.Request.SessionId.Should().Be(f.Conversation.Authority.SessionId);
            entry.Retention.Should().Be(KoraEntryRetention.Content);
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task ArtifactSlashSuggestionsInTheChatExposeCommandNamesWithoutRunningAnything()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var view = f.Window!.SessionView;

            f.Model.ComposerBody = "/";
            f.Window.UpdateLayout();

            var list = view.FindControl<ListBox>("ComposerCommandList")!;
            list.IsEffectivelyVisible.Should().BeTrue();
            var item = list.GetVisualDescendants().OfType<ListBoxItem>().Should().ContainSingle().Subject;
            Avalonia.Automation.AutomationProperties.GetName(item).Should().Be("/inspect-fixture");
            var button = item.GetVisualDescendants().OfType<Button>().Single();
            Avalonia.Automation.AutomationProperties.GetName(button).Should().Be("/inspect-fixture");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            f.Model.ComposerBody.Should().Be("/inspect-fixture ");
            f.Model.KoraEntries.Should().BeEmpty("choosing a suggestion only fills in the message box");
        });
    }

    [Fact]
    public async Task UnrecognizedAssistantNameTextIsSentToThatChatAsAMessage()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            f.Admission.AllowUnavailable = true;
            await f.Run("show sessions");
            await f.Model.OpenAsync(f.Model.Sessions.Single(row => row.Authority == f.Conversation.Authority));
            var view = f.Window!.SessionView;
            f.Model.ComposerBody = "Kora, please draft a short release note";

            view.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();

            f.Model.KoraEntries.Should().BeEmpty();
            f.Model.ComposerBody.Should().BeEmpty("the text was sent to this session as a message");
            await f.Model.ReadConversationAsync();
            f.Model.ConversationMessages.Should().ContainSingle()
                .Which.Body.Should().Be("Kora, please draft a short release note");
        });
    }
}
