using AwesomeAssertions;

using Kora.Application.UnitTests.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Conversation;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task SubmissionDefaultsStartQueuedAndChangeOnlyFromTheOwningSettingsView()
    {
        var f = await ReplyHostAsync();
        await using var setting = new PromptSubmissionConfigurationServiceTests.Fixture();
        f.ViewModel.PromptSubmissionDefaults.Should().Be(PromptSubmissionDefaults.Default, "an uncomposed owner keeps the legacy queue behavior");
        f.ViewModel.CanChangePromptSubmission.Should().BeFalse();
        f.ViewModel.BindPromptSubmissionConfiguration(setting.Service);
        f.ViewModel.PromptSubmissionDefaults.Should().Be(PromptSubmissionDefaults.Default);
        f.ViewModel.PromptSubmissionStatus.Should().Be(
            "Send button: Queue after the running answer. Voice: Queue after the running answer.");
        f.ViewModel.CanChangePromptSubmission.Should().BeFalse();
        await f.ViewModel.StopAndSendByDefaultCommand.ExecuteAsync();
        setting.Store.Writes.Should().Be(0);
        f.ViewModel.ResponseTitle.Should().Be("Submission default unavailable.");
        f.ViewModel.BindPromptSubmissionNativeLifetime(static () => true);
        f.ViewModel.CanChangePromptSubmission.Should().BeTrue();
        await f.ViewModel.StopAndSendByDefaultCommand.ExecuteAsync();
        await f.ViewModel.StopAndSendVoiceByDefaultCommand.ExecuteAsync();
        f.ViewModel.PromptSubmissionDefaults.Should().Be(new PromptSubmissionDefaults(PromptSubmissionMode.StopAndSend, PromptSubmissionMode.StopAndSend));
        await f.ViewModel.QueueSendByDefaultCommand.ExecuteAsync();
        f.ViewModel.PromptSubmissionDefaults.Should().Be(new PromptSubmissionDefaults(PromptSubmissionMode.Queue, PromptSubmissionMode.StopAndSend));
        await f.ViewModel.QueueVoiceByDefaultCommand.ExecuteAsync();
        f.ViewModel.PromptSubmissionDefaults.Should().Be(PromptSubmissionDefaults.Default);
        setting.Store.Value.Should().Be("Send=Queue;Voice=Queue;EnterSubmits=True");
        f.Voice.StartCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task EnterToggleAppliesImmediatelyAndEachResetPreservesTheOtherInputSettings()
    {
        var f = await ReplyHostAsync();
        await using var setting = new PromptSubmissionConfigurationServiceTests.Fixture();
        f.ViewModel.BindPromptSubmissionConfiguration(setting.Service);
        f.ViewModel.BindPromptSubmissionNativeLifetime(static () => true);
        f.ViewModel.EnterSubmitsPrompt.Should().BeTrue();
        await f.ViewModel.EnableEnterSubmitsCommand.ExecuteAsync();
        setting.Store.Writes.Should().Be(0);

        await f.ViewModel.StopAndSendByDefaultCommand.ExecuteAsync();
        await f.ViewModel.DisableEnterSubmitsCommand.ExecuteAsync();
        f.ViewModel.EnterSubmitsPrompt.Should().BeFalse();
        f.ViewModel.PromptSubmissionDefaults!.Send.Should().Be(PromptSubmissionMode.StopAndSend);
        await f.ViewModel.ResetEnterSubmitsCommand.ExecuteAsync();
        f.ViewModel.EnterSubmitsPrompt.Should().BeTrue();
        f.ViewModel.PromptSubmissionDefaults.Send.Should().Be(PromptSubmissionMode.StopAndSend);

        await f.ViewModel.DisableEnterSubmitsCommand.ExecuteAsync();
        await f.ViewModel.ResetPromptSubmissionCommand.ExecuteAsync();
        f.ViewModel.PromptSubmissionDefaults.Should().Be(PromptSubmissionDefaults.Default with { EnterSubmits = false });
        var writes = setting.Store.Writes;
        await f.ViewModel.ResetPromptSubmissionCommand.ExecuteAsync();
        await f.ViewModel.DisableEnterSubmitsCommand.ExecuteAsync();
        setting.Store.Writes.Should().Be(writes);
        await f.ViewModel.EnableEnterSubmitsCommand.ExecuteAsync();
        f.ViewModel.PromptSubmissionDefaults.Should().Be(PromptSubmissionDefaults.Default);
        f.Voice.StartCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("save")]
    [InlineData("native-lost")]
    public async Task SubmissionDefaultFailuresAreReportedAndNeverAppliedSilently(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var setting = new PromptSubmissionConfigurationServiceTests.Fixture();
        if (boundary is "invalid") { setting.Store.Value = "Send=Steer;Voice=Queue"; }
        f.ViewModel.BindPromptSubmissionConfiguration(setting.Service);
        var native = true;
        f.ViewModel.BindPromptSubmissionNativeLifetime(() => native);
        if (boundary is "save") { setting.Store.SaveFailure = new IOException("Synthetic"); }
        setting.Audit.BeforeWrite = item =>
        {
            if (item.Outcome != SecurityAuditOutcome.Requested) { return; }
            f.ViewModel.CanChangePromptSubmission.Should().BeFalse();
            if (boundary is "native-lost") { native = false; }
        };
        if (boundary is "save")
        {
            var failure = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            f.ViewModel.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(f.ViewModel.ResponseTitle), StringComparison.Ordinal)
                    && string.Equals(f.ViewModel.ResponseTitle, "Submission default not confirmed.", StringComparison.Ordinal))
                { failure.TrySetResult(); }
            };
            f.ViewModel.StopAndSendByDefaultCommand.Execute(null);
            await failure.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        }
        else { await f.ViewModel.StopAndSendByDefaultCommand.ExecuteAsync(); }
        f.ViewModel.PromptSubmissionDefaults?.Send.Should().NotBe(PromptSubmissionMode.StopAndSend);
        if (boundary is "invalid") { f.ViewModel.EnterSubmitsPrompt.Should().BeNull(); }
        f.ViewModel.ResponseTitle.Should().Be(boundary switch
        {
            "invalid" => "Submission default unavailable.",
            "save" => "Submission default not confirmed.",
            _ => "Submission default denied.",
        });
        if (boundary is "invalid")
        {
            f.ViewModel.PromptSubmissionDefaults.Should().BeNull("a bound but unreadable preference never falls back to a default");
            f.ViewModel.PromptSubmissionStatus.Should().Contain("unavailable");
        }
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task Submission_dropdowns_apply_a_changed_choice_and_reset_restores_queue()
    {
        var f = await ReplyHostAsync();
        await using var setting = new PromptSubmissionConfigurationServiceTests.Fixture();
        f.ViewModel.BindPromptSubmissionConfiguration(setting.Service);
        f.ViewModel.BindPromptSubmissionNativeLifetime(static () => true);
        var queue = MainViewModel.PromptSubmissionChoices[0];
        var stop = MainViewModel.PromptSubmissionChoices[1];
        stop.ToString().Should().Be("Stop the running answer and send");
        f.ViewModel.SelectedSendSubmission.Should().Be(queue);
        f.ViewModel.SelectedVoiceSubmission.Should().Be(queue);

        await f.ViewModel.ResetPromptSubmissionCommand.ExecuteAsync();
        await f.ViewModel.ResetEnterSubmitsCommand.ExecuteAsync();
        await f.ViewModel.ApplySendSubmissionCommand.ExecuteAsync();
        f.ViewModel.SelectedSendSubmission = queue;
        await f.ViewModel.ApplySendSubmissionCommand.ExecuteAsync();
        setting.Store.Writes.Should().Be(0, "nothing chosen, an unchanged choice and a reset at the default save nothing");

        f.ViewModel.SelectedSendSubmission = stop;
        f.ViewModel.SelectedSendSubmission.Should().Be(stop, "the pick is shown until it is applied");
        await f.ViewModel.ApplySendSubmissionCommand.ExecuteAsync();
        f.ViewModel.SelectedVoiceSubmission = stop;
        f.ViewModel.SelectedVoiceSubmission.Should().Be(stop);
        await f.ViewModel.ApplyVoiceSubmissionCommand.ExecuteAsync();
        f.ViewModel.PromptSubmissionDefaults.Should().Be(new PromptSubmissionDefaults(PromptSubmissionMode.StopAndSend, PromptSubmissionMode.StopAndSend));
        f.ViewModel.SelectedVoiceSubmission.Should().Be(stop);

        await f.ViewModel.ResetPromptSubmissionCommand.ExecuteAsync();
        f.ViewModel.PromptSubmissionDefaults.Should().Be(PromptSubmissionDefaults.Default);
        f.ViewModel.SelectedSendSubmission.Should().Be(queue);
        f.ViewModel.SelectedSendSubmission = null;
        f.ViewModel.SelectedVoiceSubmission = null;
        f.ViewModel.SelectedSendSubmission.Should().Be(queue, "a cleared pick shows the saved default");
        f.ViewModel.SelectedVoiceSubmission.Should().Be(queue);
        f.Voice.StartCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task Submission_dropdowns_show_no_choice_and_apply_nothing_when_the_saved_default_is_unreadable()
    {
        var f = await ReplyHostAsync();
        await using var setting = new PromptSubmissionConfigurationServiceTests.Fixture();
        setting.Store.Value = "Send=Steer;Voice=Queue";
        f.ViewModel.BindPromptSubmissionConfiguration(setting.Service);
        f.ViewModel.BindPromptSubmissionNativeLifetime(static () => true);
        f.ViewModel.SelectedSendSubmission.Should().BeNull();
        f.ViewModel.SelectedVoiceSubmission = MainViewModel.PromptSubmissionChoices[1];
        await f.ViewModel.ApplyVoiceSubmissionCommand.ExecuteAsync();
        f.ViewModel.SelectedVoiceSubmission.Should().BeNull();
        setting.Store.Writes.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task Prompt_submission_reset_changes_nothing_while_unbound()
    {
        var f = await Fixture.CreateInitializedAsync();

        await f.ViewModel.ResetPromptSubmissionCommand.ExecuteAsync();
        await f.ViewModel.ResetEnterSubmitsCommand.ExecuteAsync();

        f.ViewModel.PromptSubmissionDefaults.Should().Be(PromptSubmissionDefaults.Default);
    }
}
