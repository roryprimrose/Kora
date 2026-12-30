using AwesomeAssertions;

using Kora.Application.UnitTests.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Artifacts;
using Kora.Core.Commands;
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

        fixture.ViewModel.IsChatCommand("please stop speaking for a moment").Should().BeFalse();
        (await fixture.ViewModel.RunChatCommandAsync("please stop speaking for a moment")).Should().BeSameAs(ChatCommandResult.NotACommand);

        fixture.TextToSpeech.StopCalls.Should().Be(0);
        fixture.ViewModel.ResponseTitle.Should().Be(title);
    }

    [Fact]
    public async Task Retired_draft_command_in_locked_chat_does_not_publish_guidance_or_become_a_message()
    {
        var fixture = new Fixture();
        await using var model = fixture.ViewModel;
        fixture.Session.IsUnlocked = false;
        var transcript = model.Transcript;
        var response = (model.ResponseTitle, model.ResponseBody);

        var result = await model.RunChatCommandAsync("open new request with private text");

        result.Should().Be(new ChatCommandResult(true, KoraEntryRetention.Marker, KoraEntryOutcome.Information, "", ""));
        model.Transcript.Should().Be(transcript);
        (model.ResponseTitle, model.ResponseBody).Should().Be(response);
        fixture.HostStore.Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("open activity history", WorkspaceSurfaceTarget.ActivityHistory)]
    [InlineData("show today's denied actions", WorkspaceSurfaceTarget.TodaysDeniedActions)]
    [InlineData("show recent diagnostics", WorkspaceSurfaceTarget.RecentDiagnostics)]
    [InlineData("show audit history", WorkspaceSurfaceTarget.AuditHistory)]
    public async Task Activity_chat_commands_keep_only_a_marker_and_lose_admission_with_the_original_input(
        string phrase, WorkspaceSurfaceTarget target)
    {
        var fixture = new Fixture();
        var live = true;
        var opened = false;
        fixture.ViewModel.WorkspaceSurfaceRequested += navigation =>
        {
            navigation.Target.Should().Be(target);
            navigation.IsAdmitted().Should().BeTrue();
            opened = true;
            live = false;
            navigation.IsAdmitted().Should().BeFalse();
            return Task.CompletedTask;
        };
        var result = await fixture.ViewModel.RunChatCommandAsync(phrase, () => live);
        opened.Should().BeTrue();
        result.IsCommand.Should().BeTrue();
        result.Retention.Should().Be(KoraEntryRetention.Marker);
        fixture.ViewModel.IsChatCommand(phrase + " in a story").Should().BeFalse();
    }

    public static TheoryData<string, bool> UnprefixedBuiltInCommands
    {
        get
        {
            var data = new TheoryData<string, bool>();
            foreach (var phrase in new BuiltInCommandCatalog().GetCommands().SelectMany(command => command.AllPhrases))
            {
                data.Add(phrase, false);
                data.Add(phrase, true);
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(UnprefixedBuiltInCommands))]
    public async Task Every_exact_builtin_phrase_uses_the_same_execution_and_audit_as_its_prefixed_route(string phrase, bool modelsEnabled)
    {
        var plain = new Fixture();
        var prefixed = new Fixture();
        await plain.RunAsync(modelsEnabled ? "enable hosted models" : "disable local models");
        await prefixed.RunAsync(modelsEnabled ? "enable hosted models" : "disable local models");

        var result = await plain.ViewModel.RunChatCommandAsync(phrase);
        var expected = await prefixed.ViewModel.RunChatCommandAsync("Kora, " + phrase);

        result.IsCommand.Should().BeTrue();
        result.Retention.Should().Be(KoraEntryRetention.Content);
        result.Title.Should().Be(expected.Title);
        result.Body.Should().Be(expected.Body);
        result.Outcome.Should().Be(expected.Outcome);
        plain.Session.LockCalls.Should().Be(prefixed.Session.LockCalls);
        plain.TextToSpeech.StopCalls.Should().Be(prefixed.TextToSpeech.StopCalls);
        plain.ViewModel.LocalModelsEnabled.Should().Be(prefixed.ViewModel.LocalModelsEnabled);
        plain.ViewModel.HostedModelsEnabled.Should().Be(prefixed.ViewModel.HostedModelsEnabled);
        plain.WindowActions.Should().Equal(prefixed.WindowActions);
        plain.Audit.Events.Select(item => (item.Category, item.ActionId, item.Outcome, item.Initiator))
            .Should().Equal(prefixed.Audit.Events.Select(item => (item.Category, item.ActionId, item.Outcome, item.Initiator)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("stop speak")]
    [InlineData("help me write a story")]
    [InlineData("please lock the machine")]
    [InlineData("enable local model")]
    public async Task Near_misses_and_empty_input_never_execute_a_builtin(string text)
    {
        var f = new Fixture();
        (await f.ViewModel.RunChatCommandAsync(text)).Should().BeSameAs(ChatCommandResult.NotACommand);
        f.Session.LockCalls.Should().Be(0);
        f.TextToSpeech.StopCalls.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public void Help_recovery_applies_only_to_exact_built_in_help_commands()
    {
        var model = new Fixture().ViewModel;
        model.IsBuiltInHelp("Kora, show supported commands!").Should().BeTrue();
        model.IsBuiltInHelp("What can you do?").Should().BeTrue();
        model.IsBuiltInHelp("help me change settings").Should().BeFalse();
        model.IsBuiltInHelp("open settings").Should().BeFalse();
    }

    [Fact]
    public async Task Retired_chat_input_cannot_dispatch_a_command()
    {
        var f = new Fixture();
        await FluentActions.Awaiting(() => f.ViewModel.RunChatCommandAsync("lock the machine", static () => false))
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => f.ViewModel.RunChatCommandAsync("help", null!))
            .Should().ThrowAsync<ArgumentNullException>();
        f.Session.LockCalls.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task Unconfirmed_model_preferences_are_not_reported_as_models_turned_off()
    {
        var f = new Fixture();
        f.ModelExecutionPreferences.BeforeSave = () =>
        {
            f.ViewModel.CanObserveChatModelExecution.Should().BeFalse();
            FluentActions.Invoking(() => f.ViewModel.ObserveChatModelExecution()).Should().Throw<InvalidOperationException>();
        };
        await f.RunAsync("disable local models");
        f.ViewModel.CanObserveChatModelExecution.Should().BeTrue();
        f.ViewModel.ObserveChatModelExecution().LocalModelsEnabled.Should().BeFalse();
        f.ModelExecutionPreferences.SaveFailure = new IOException("Synthetic preference failure");
        await f.RunAsync("enable local models");
        f.ViewModel.CanObserveChatModelExecution.Should().BeFalse();
        FluentActions.Invoking(() => f.ViewModel.ObserveChatModelExecution()).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Dictated_chat_keeps_the_existing_prefix_rule()
    {
        var f = new Fixture();
        f.ViewModel.IsPrefixedChatCommand("stop").Should().BeFalse();
        f.ViewModel.IsPrefixedChatCommand("Kora, stop").Should().BeTrue();
        f.ViewModel.IsPrefixedChatCommand("/lock").Should().BeTrue();
        f.ViewModel.IsPrefixedChatCommand(" ").Should().BeFalse();
        FluentActions.Invoking(() => f.ViewModel.IsPrefixedChatCommand(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Chat_source_is_revalidated_at_command_dispatch()
    {
        var f = new Fixture();
        var observations = 0;
        await FluentActions.Awaiting(() => f.ViewModel.RunChatCommandAsync("lock the machine", () => ++observations == 1))
            .Should().ThrowAsync<OperationCanceledException>();
        f.Session.LockCalls.Should().Be(0);
    }

    [Theory]
    [InlineData("run Example", true)]
    [InlineData("USE THE EXAMPLE PROMPT!", true)]
    [InlineData("run Example with secret text", false)]
    [InlineData("Example", false)]
    [InlineData("run other", false)]
    public async Task Only_registered_bundled_prompt_selection_opens_the_form_without_a_prefix(string text, bool opens)
    {
        var f = await Fixture.CreateInitializedAsync();
        var registered = new BundledPromptSource("kora.prompt.example", "Kora.Prompts.Example",
            ArtifactFileDocument.Encode("---\nkora-format: 2\nname: Example\ndescription: Test\n---\nRewrite ${input:text}", false));
        f.ArtifactCatalogue.Publish([registered.Definition]);
        f.ViewModel.BindBundledPromptSources([registered]);
        Kora.Application.Definitions.PromptParameterDraft? draft = null;
        f.ViewModel.PromptPreparationRequested += proposed => { draft = proposed; return Task.CompletedTask; };

        var result = await f.ViewModel.RunChatCommandAsync(text);

        result.IsCommand.Should().Be(opens);
        if (opens) { draft.Should().NotBeNull(); draft!.Source.Should().BeSameAs(registered.Definition); draft.Dispose(); }
        else { draft.Should().BeNull(); }
    }

    [Fact]
    public async Task An_owned_prompt_still_requires_a_prefix_and_a_bundled_selection_rechecks_its_source()
    {
        var f = await Fixture.CreateInitializedAsync();
        var source = ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(
            "---\nkora-format: 2\nname: example\ndescription: Test\n---\nRequest ${input:topic}", false),
            ArtifactKind.Prompt, "kora-profile", "example").Definition;
        f.ArtifactCatalogue.Publish([source]);
        f.ViewModel.IsChatCommand("run example").Should().BeFalse();

        var registered = new BundledPromptSource("kora.prompt.example", "Kora.Prompts.Example",
            ArtifactFileDocument.Encode("---\nkora-format: 2\nname: Example\ndescription: Test\n---\nRewrite ${input:text}", false));
        f.ArtifactCatalogue.Publish([registered.Definition]);
        f.ViewModel.BindBundledPromptSources([registered]);
        f.ViewModel.PromptPreparationRequested += _ => throw new InvalidOperationException("Retired input must not open a form.");
        var observations = 0;
        await FluentActions.Awaiting(() => f.ViewModel.RunChatCommandAsync("run example", () => ++observations == 1))
            .Should().ThrowAsync<OperationCanceledException>();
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
            .Should().ThrowAsync<MainViewModel.ChatCommandBusyException>().WithMessage("*busy*");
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
