using AwesomeAssertions;

using Kora.Application.UnitTests.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Conversation;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Chat_command_runs_a_built_in_command_and_keeps_its_reply_without_touching_the_compact_input()
    {
        var fixture = new Fixture();
        fixture.ViewModel.CommandText = "compact draft";

        var result = await fixture.ViewModel.RunChatCommandAsync("Kora, stop speaking");

        result.Should().Be(new ChatCommandResult(true, KoraEntryRetention.Content, KoraEntryOutcome.Information,
            "Speech is stopped.", "No speech playback is active."));
        fixture.TextToSpeech.StopCalls.Should().Be(1);
        fixture.ViewModel.CommandText.Should().Be("compact draft");
        fixture.ViewModel.IsResponseInChat.Should().BeTrue("the reply is kept in the chat, so the status line need not repeat it");

        await fixture.RunAsync("Kora, stop speaking");
        fixture.ViewModel.IsResponseInChat.Should().BeFalse("a reply outside a chat belongs on the status line");
    }

    [Fact]
    public async Task Chat_command_failure_is_kept_as_a_failure_reply()
    {
        var fixture = new Fixture();
        fixture.TextToSpeech.StopException = new IOException("playback cannot stop");

        var result = await fixture.ViewModel.RunChatCommandAsync("  Kora, stop speaking");

        result.IsCommand.Should().BeTrue();
        result.Outcome.Should().Be(KoraEntryOutcome.Failure);
        result.Title.Should().Be("Speech output could not be stopped.");
        result.Actions.Should().ContainSingle().Which.Should().Be(
            new ResponseAction(ResponseActionKind.OpenSettings, "Review audio output", "settings.speech-audio.output.device"));
    }

    [Fact]
    public async Task Ordinary_chat_text_is_not_a_command_and_runs_nothing()
    {
        var fixture = new Fixture();
        var title = fixture.ViewModel.ResponseTitle;

        fixture.ViewModel.IsChatCommand("stop speaking").Should().BeFalse();
        (await fixture.ViewModel.RunChatCommandAsync("stop speaking")).Should().BeSameAs(ChatCommandResult.NotACommand);

        fixture.TextToSpeech.StopCalls.Should().Be(0);
        fixture.ViewModel.ResponseTitle.Should().Be(title);
    }

    [Fact]
    public async Task Unrecognized_assistant_name_text_returns_to_the_chat_as_a_message_without_routing()
    {
        var fixture = new Fixture();
        var title = fixture.ViewModel.ResponseTitle;

        var result = await fixture.ViewModel.RunChatCommandAsync("Kora, summarise the release notes for me");

        result.Should().BeSameAs(ChatCommandResult.NotACommand);
        fixture.ViewModel.ResponseTitle.Should().Be(title, "no destination review or unavailable-model reply is shown");
    }

    [Fact]
    public async Task Unknown_slash_command_reply_keeps_only_a_marker()
    {
        var fixture = new Fixture();

        var result = await fixture.ViewModel.RunChatCommandAsync("/no-such-artifact");

        result.IsCommand.Should().BeTrue();
        result.Retention.Should().Be(KoraEntryRetention.Marker);
        result.Title.Should().Be("Artifact command not found.");
    }

    [Fact]
    public async Task Busy_chat_command_is_refused_before_it_runs()
    {
        var fixture = new Fixture();
        fixture.Probe.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshing = fixture.ViewModel.DetectMicrophonesAsync();

        await FluentActions.Awaiting(() => fixture.ViewModel.RunChatCommandAsync("Kora, stop speaking"))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*busy*");
        fixture.TextToSpeech.StopCalls.Should().Be(0);

        fixture.Probe.Gate.SetResult();
        await refreshing;
    }

    [Fact]
    public void Chat_command_detection_requires_text() =>
        FluentActions.Invoking(() => new Fixture().ViewModel.IsChatCommand(null!)).Should().Throw<ArgumentNullException>();

    [Fact]
    public void Chat_command_suggestions_use_the_artifact_slash_filter()
    {
        var fixture = new Fixture();
        fixture.ViewModel.FindChatCommandOptions("plain message").Should().BeEmpty();
        fixture.ViewModel.FindChatCommandOptions("/").Should().BeEquivalentTo(
            MainViewModel.FilterArtifactCommandOptions("/", fixture.ArtifactCatalogue.Artifacts));
        FluentActions.Invoking(() => fixture.ViewModel.FindChatCommandOptions(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Spoken_built_in_command_reply_is_kept_in_the_current_chat()
    {
        var fixture = new Fixture();
        var replies = new RecordingReplies(admit: true);
        fixture.ViewModel.BindChatReplyRecorder(replies);

        await fixture.RaiseActivatedTranscriptAsync("Kora, stop speaking", 1);

        replies.Admitted.Should().Equal("Kora, stop speaking");
        replies.Retained.Should().ContainSingle().Which.Should().Be(new ChatCommandResult(true, KoraEntryRetention.Content,
            KoraEntryOutcome.Information, "Speech is stopped.", "No speech playback is active."));
    }

    [Theory]
    [InlineData("no-chat")]
    [InlineData("routed")]
    [InlineData("no-reply")]
    public async Task Spoken_command_keeps_nothing_without_a_chat_a_reply_or_when_routed_elsewhere(string scenario)
    {
        await using var settings = new MarkdownDisplayConfigurationServiceTests.Fixture();
        var fixture = new Fixture(markdownDisplayConfiguration: settings.Service);
        await fixture.ViewModel.InitializeAsync();
        var replies = new RecordingReplies(admit: scenario is not "no-chat");
        fixture.ViewModel.BindChatReplyRecorder(replies);

        await fixture.RaiseActivatedTranscriptAsync(scenario switch
        {
            "routed" => "Kora, summarise the release notes for me",
            "no-reply" => "set settings.responses.presentation.markdown-display to Source",
            _ => "Kora, stop speaking",
        }, 1);

        replies.Admitted.Should().ContainSingle();
        replies.Retained.Should().BeEmpty();
    }

    private sealed class RecordingReplies(bool admit) : IChatReplyRecorder
    {
        internal List<string> Admitted { get; } = [];
        internal List<ChatCommandResult> Retained { get; } = [];

        public Task<KoraEntryAdmission?> AdmitSpokenCommandAsync(string command)
        {
            Admitted.Add(command);
            return Task.FromResult(admit
                ? new KoraEntryAdmission(new(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
                    Kora.Core.Hosting.RequestOrigin.ActivatedVoice), new(1), 0, 0, DateTimeOffset.UtcNow, command)
                : null);
        }

        public Task RetainAsync(KoraEntryAdmission admission, ChatCommandResult reply)
        {
            Retained.Add(reply);
            return Task.CompletedTask;
        }
    }
}
