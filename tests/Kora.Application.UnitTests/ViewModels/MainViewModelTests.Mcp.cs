using AwesomeAssertions;
using Kora.Application.Definitions;
using Kora.Application.ViewModels;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task McpNumberedDraftNeedsItsOwnReadbackThenAnExactSeparateConfirmation(bool voice)
    {
        var f = await ReplyHostAsync();
        var edits = new List<bool>();
        Func<bool>? readback = null;
        IInstructionMutationReview.Answer? answer = null;
        IInstructionMutationReview.Review? binding = null;
        var reviewOrigin = voice ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice;
        await Kora.Application.Hosting.HostRequestRunner.RunAsync(reviewOrigin, () =>
        {
            binding = new();
            return Task.CompletedTask;
        });
        var target = new MainViewModel.McpCapabilityVoiceTarget(() => true,
            (numbers, include) => { numbers.Should().Equal(2, 1); edits.Add(include); readback = null; },
            () => "Server reference. 1 tools included and 1 excluded. Approvals and connections are unchanged.",
            current => readback = current, () => readback?.Invoke() == true,
            result => answer = result) { ReviewBinding = () => binding! };
        f.ViewModel.BindMcpCapabilityVoice(target);
        try
        {
            async Task Run(string text)
            {
                if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + text, 1); }
                else { await f.RunAsync(text); }
            }
            await Run("confirm mcp capabilities");
            answer.Should().BeNull();
            await Run("mcp exclude 2,1");
            edits.Should().Equal(false);
            answer.Should().BeNull();
            f.TextToSpeech.SpokenText.Should().StartWith("Server reference.").And.Contain("Approvals and connections are unchanged.");
            await Run("confirm mcp capabilities");
            answer.Should().NotBeNull();
            answer!.Accepted.Should().BeTrue();
            answer.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            answer.Decision.ReviewOrigin.Should().Be(reviewOrigin);
            answer.Decision.DecisionId.Should().Be(binding!.Id);
            answer.IsCurrent().Should().BeTrue();
            f.ViewModel.ReleaseMcpCapabilityVoice(target);
            answer.IsCurrent().Should().BeTrue("the admitted answer must outlive the closed editor until the save");
            await Run("confirm mcp capabilities");
            f.ViewModel.Transcript.Should().Contain("weren't saved");
        }
        finally { f.ViewModel.ReleaseMcpCapabilityVoice(target); await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("stale")]
    [InlineData("speech")]
    [InlineData("protected-call")]
    [InlineData("no-name")]
    [InlineData("late-stale")]
    [InlineData("after-playback")]
    [InlineData("exception")]
    public async Task McpDraftRefusesUnavailableOrRetiredSpokenReviewWithoutConfirmation(string boundary)
    {
        var f = await ReplyHostAsync();
        var live = boundary is not "stale";
        var edits = 0;
        var readbacks = 0;
        var target = new MainViewModel.McpCapabilityVoiceTarget(() => live,
            (_, _) =>
            {
                if (boundary is "exception") { throw new InvalidOperationException("The selected number is hidden."); }
                edits++;
            }, () => "Server reference. One included, one excluded. Approvals are unchanged.",
            _ => readbacks++, () => true, _ => throw new InvalidOperationException("No save is admitted."));
        if (boundary is not "missing") { f.ViewModel.BindMcpCapabilityVoice(target); }
        try
        {
            if (boundary is "speech") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
            if (boundary is "protected-call") { f.CallState.SetState(CallState.Active); }
            if (boundary is "late-stale") { f.TextToSpeech.BeforeSpeak = () => live = false; }
            if (boundary is "after-playback")
            {
                f.ViewModel.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(MainViewModel.IsSpeaking) && !f.ViewModel.IsSpeaking) { live = false; }
                };
            }
            await f.RaiseActivatedTranscriptAsync((boundary is "no-name" ? "" : "Kora, ") + "mcp include 1", 1);
            readbacks.Should().Be(0);
            edits.Should().Be(boundary is "late-stale" or "after-playback" ? 1 : 0);
            f.ViewModel.Transcript.Should().Contain("weren't saved");
        }

        finally { f.ViewModel.ReleaseMcpCapabilityVoice(target); await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task McpConfirmationRevalidatesTheEditorAndDraftImmediatelyBeforeClosing(bool retireEditor)
    {
        var f = await ReplyHostAsync();
        var live = true;
        var checkedDraft = false;
        var commits = 0;
        var target = new MainViewModel.McpCapabilityVoiceTarget(() => live, (_, _) => { },
            () => "Server reference. Tool choices only.", _ => { }, () =>
            {
                if (checkedDraft) { return false; }
                checkedDraft = true;
                if (retireEditor) { live = false; }
                return true;
            }, _ => commits++);
        f.ViewModel.BindMcpCapabilityVoice(target);
        try
        {
            await f.RaiseActivatedTranscriptAsync("Kora, confirm mcp capabilities", 1);
            commits.Should().Be(0);
            f.ViewModel.Transcript.Should().Contain("weren't saved");
        }
        finally { f.ViewModel.ReleaseMcpCapabilityVoice(target); await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("owner")]
    [InlineData("name")]
    [InlineData("speech")]
    [InlineData("privacy")]
    public async Task McpConfirmationCannotReuseReadbackAfterDraftOrChannelChanges(string boundary)
    {
        var f = await ReplyHostAsync();
        Func<bool>? readback = null;
        var currentDraft = true;
        var commits = 0;
        var target = new MainViewModel.McpCapabilityVoiceTarget(() => true, (_, _) => { },
            () => "Server reference. All tools excluded. Approvals are unchanged.",
            current => readback = current, () => currentDraft && readback?.Invoke() == true, _ => commits++);
        f.ViewModel.BindMcpCapabilityVoice(target);
        try
        {
            await f.RaiseActivatedTranscriptAsync("Kora, mcp exclude 1", 1);
            readback.Should().NotBeNull();
            if (boundary is "draft") { currentDraft = false; }
            if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(() => true); }
            if (boundary is "name") { await f.ViewModel.SetAssistantNameAsync("Nova", Kora.Core.Auditing.SecurityAuditInitiator.LocalUser); }
            if (boundary is "speech") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
            if (boundary is "privacy") { f.Session.IsUnlocked = false; }
            await f.RunAsync("confirm mcp capabilities");
            commits.Should().Be(0);
        }
        finally { f.ViewModel.ReleaseMcpCapabilityVoice(target); await f.ViewModel.DisposeAsync(); }
    }

    [Fact]
    public async Task McpOnlyOneEditorOwnsTheSpokenTargetAndRetiredBindingsCannotReleaseIt()
    {
        var f = await ReplyHostAsync();
        var edits = 0;
        var target = new MainViewModel.McpCapabilityVoiceTarget(() => true, (_, _) => edits++,
            () => "Server reference. Approvals are unchanged.", _ => { }, () => false, _ => { });
        var other = target with { IsCurrent = () => false };
        f.ViewModel.BindMcpCapabilityVoice(target);
        try
        {
            FluentActions.Invoking(() => f.ViewModel.BindMcpCapabilityVoice(other)).Should().Throw<InvalidOperationException>();
            f.ViewModel.ReleaseMcpCapabilityVoice(other);
            await f.RunAsync("mcp include 1");
            edits.Should().Be(1);
        }
        finally { f.ViewModel.ReleaseMcpCapabilityVoice(target); await f.ViewModel.DisposeAsync(); }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Mcp_original_typed_and_activated_voice_commands_preserve_channel_and_require_native_selected_target(bool voice)
    {
        var f = new Fixture();
        var calls = 0;
        f.ViewModel.BindMcpCommands((command, origin, token) =>
        {
            calls++;
            command.Body.Should().Be("find the reviewed reference");
            command.Stop.Should().BeFalse();
            origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            return Task.FromResult("Actual MCP task result.");
        });
        try
        {
            if (voice) { await f.RaiseActivatedTranscriptAsync("Kora use selected mcp tool find the reviewed reference", 0.95f); }
            else { await f.RunAsync("use selected mcp tool find the reviewed reference"); }
            calls.Should().Be(1);
            f.ViewModel.ResponseBody.Should().Be("Actual MCP task result.");
        }
        finally { f.ViewModel.Dispose(); }
    }

    [Fact]
    public async Task Mcp_stop_is_routed_to_its_owner_and_missing_composition_and_invalid_tasks_are_explicit()
    {
        var f = new Fixture();
        var stops = 0;
        f.ViewModel.BindMcpCommands((command, _, _) =>
        {
            command.Stop.Should().BeTrue();
            stops++;
            return Task.FromResult("Cancellation requested; owned resources remain held.");
        });
        try
        {
            await f.RunAsync("stop mcp");
            stops.Should().Be(1);
            f.ViewModel.ResponseBody.Should().Contain("owned resources");
            await f.RunAsync("use selected mcp tool");
            stops.Should().Be(1);
            f.ViewModel.ResponseBody.Should().Contain("<task>");
            f.ViewModel.BindMcpCommands(null);
            await f.RunAsync("stop mcp");
            stops.Should().Be(1);
            f.ViewModel.ResponseBody.Should().Contain("foreground session");
        }
        finally { f.ViewModel.Dispose(); }
    }

    [Fact]
    public async Task Mcp_result_is_suppressed_when_private_host_eligibility_changes_while_awaiting_its_owner()
    {
        var f = new Fixture();
        f.ViewModel.BindMcpCommands((_, _, _) =>
        {
            f.Session.IsUnlocked = false;
            return Task.FromResult("private result must not be displayed");
        });
        try
        {
            await f.RunAsync("use selected mcp tool find reference");
            f.ViewModel.ResponseBody.Should().NotContain("private result must not be displayed");
        }
        finally { f.ViewModel.Dispose(); }
    }

    [Fact]
    public async Task Mcp_does_not_recover_a_disabled_assistant_prefix_by_running_the_command()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Supported Commands";
        await f.ViewModel.InitializeAsync();
        var calls = 0;
        f.ViewModel.BindMcpCommands((_, _, _) => { calls++; return Task.FromResult("should not run"); });
        try
        {
            await f.RunAsync("Kora, stop mcp");
            calls.Should().Be(0);
            f.ViewModel.ResponseBody.Should().Be("The assistant's name cannot be used for commands right now, so nothing was sent to the tool. Type the command without the name, or review the assistant name.");
        }
        finally { f.ViewModel.Dispose(); }
    }
}
