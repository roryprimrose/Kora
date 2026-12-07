using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application;
using Kora.Application.Voice;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Kora.Windows.Audio;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public async Task UnavailableSendDefaultRefusesWhileTheArrowChoiceStillSubmitsTheUnchangedMessage()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.BindPromptSubmissionDefaults(static () => null);
            model.ComposerBody = "stop and keep this text";
            await model.SubmitConversationAsync();
            model.ConversationStatus.Should().Be("The send preference could not be read. Nothing was sent. Choose Queue or Stop and send from the Send arrow for this message, or check Message submission defaults.");
            model.ComposerBody.Should().Be("stop and keep this text", "typed text is never interpreted as a spoken choice");
            (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages.Should().BeEmpty();
            await model.SubmitConversationAsync(PromptSubmissionMode.StopAndSend);
            model.ComposerBody.Should().BeEmpty();
            (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages
                .Should().ContainSingle().Which.Body.Should().Be("stop and keep this text");
        });
    }

    [Theory]
    [InlineData("Stop and summarise the log", "summarise the log")]
    [InlineData("summarise the log", "summarise the log")]
    public async Task DictatedLeadingStopChoiceIsRemovedBeforeTheSingleSubmit(string spoken, string expected)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var native = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(native);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            await using var dictation = new ComposerDictationService(new NewRequestControllerTests.QualifiedDictationCapture(capture),
                new AvaloniaUiDispatcher(), () => new(new("mic", "Synthetic"), 1, 1, 1, 1, 1),
                NullLogger<ComposerDictationService>.Instance);
            model.BindDictation(dictation);
            var owner = new SessionsPresentationOwner(model);
            var host = new CompactSessionWindow(model, owner);
            host.Show();
            Dispatcher.UIThread.RunJobs();
            var launcher = host.GetVisualDescendants().OfType<SessionDictationButton>().Single();
            launcher.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var window = launcher.DictationWindow!;
            var button = window.GetVisualDescendants().OfType<Button>().Single(control => control.Name is "DictateSession");
            try
            {
                button.Focus().Should().BeTrue();
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                await window.Operation;
                native.Transcript(spoken);
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                await window.Operation;
                Dispatcher.UIThread.RunJobs();
                await dictation.Quiescence;
                await model.DictationSubmission;
                model.ComposerBody.Should().BeEmpty();
                (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token)).Messages
                    .Should().ContainSingle().Which.Body.Should().Be(expected);
                window.Close();
                await window.CloseOperation;
            }
            finally
            {
                window.Close();
                host.Close();
            }
        });
    }
}
