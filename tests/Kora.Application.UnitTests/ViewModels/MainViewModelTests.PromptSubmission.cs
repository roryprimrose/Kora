using AwesomeAssertions;

using Kora.Application.UnitTests.Configuration;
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
        setting.Store.Value.Should().Be("Send=Queue;Voice=Queue");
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
}
