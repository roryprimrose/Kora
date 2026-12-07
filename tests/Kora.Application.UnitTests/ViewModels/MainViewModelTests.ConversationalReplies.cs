using AwesomeAssertions;
using Kora.Application.UnitTests.Interaction;
using Kora.Core.Communication;
using Microsoft.Extensions.Logging.Abstractions;
using Kora.Application.Interaction;
using Kora.Application.Hosting;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("missing")]
    [InlineData("corrupt")]
    [InlineData("native")]
    [InlineData("owner")]
    [InlineData("write")]
    [InlineData("denied")]
    [InlineData("rebind")]
    [InlineData("busy")]
    [InlineData("pending")]
    public async Task Preference_requires_current_native_original_input_and_exposes_failure_without_listening(string boundary)
    {
        var f = new Fixture(enableConversationalReplies: boundary is not "missing",
            conversationalReadFailure: boundary is "corrupt" ? new InvalidDataException() : null);
        await using var pendingDetails = new PendingDetailsQuestion(f);
        f.ViewModel.BindConversationalReplyNativeLifetime(() => boundary is not "native");
        if (boundary is "pending")
        {
            f.Probe.Status = new("local.inference", "Local model inference (Ollama)", Kora.Core.Dependencies.DependencyReadiness.Ready, "ready");
            await f.ViewModel.InitializeAsync();
            await pendingDetails.PresentAsync();
            f.ViewModel.IsResponseInteractionPending.Should().BeTrue();
        }
        if (boundary is "missing" or "corrupt") { f.ViewModel.AreConversationalRepliesEnabled.Should().BeFalse(); }
        if (boundary is "owner") { f.ViewModel.BindCallOwnershipGate(static () => false); }
        if (boundary is "missing" or "corrupt" or "native" or "owner" or "pending")
        { f.ViewModel.CanChangeConversationalReplies.Should().BeFalse(); }
        if (boundary is "write") { f.ConversationalPreferences.Failure = new IOException(); }
        if (boundary is "denied")
        {
            f.Audit.BeforeWrite = item =>
            {
                if (item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Requested
                    && string.Equals(item.ActionId, "configuration.automatic-voice-replies", StringComparison.Ordinal))
                { f.ViewModel.BindConversationalReplyNativeLifetime(static () => false); }
            };
        }
        if (boundary is "rebind")
        {
            f.ManualCallStore.AfterOperation = () => f.ViewModel.BindConversationalReplyNativeLifetime(static () => false);
        }
        Task? duplicate = null;
        if (boundary is "busy")
        {
            f.ManualCallStore.BeforeOperation = () =>
            {
                f.ManualCallStore.BeforeOperation = null;
                f.ViewModel.CanChangeConversationalReplies.Should().BeFalse();
                duplicate = f.ViewModel.DisableConversationalRepliesCommand.ExecuteAsync();
            };
        }
        await f.ViewModel.EnableConversationalRepliesCommand.ExecuteAsync();
        if (duplicate is not null) { await duplicate; }
        f.Voice.IsListening.Should().BeFalse();
        if (boundary is "missing" or "corrupt" or "write" or "rebind")
        { f.ViewModel.ConversationalReplyStatus.Should().Contain("be read"); }
        f.ViewModel.Dispose();
    }

    [Fact]
    public async Task Shared_native_preference_starts_off_saves_explicitly_and_does_not_open_a_microphone()
    {
        var f = new Fixture(enableConversationalReplies: true);
        f.ViewModel.BindSpokenSendReplyConfiguration(new(f.ConversationalConfiguration!));
        f.ViewModel.AreConversationalRepliesEnabled.Should().BeFalse();
        f.ViewModel.AreSpokenSendRepliesEnabled.Should().BeFalse();
        f.ViewModel.ConversationalReplyStatus.Should().Be("Off.");
        f.ViewModel.CanChangeConversationalReplies.Should().BeFalse();
        f.ViewModel.BindConversationalReplyNativeLifetime(static () => true);
        f.ViewModel.CanChangeConversationalReplies.Should().BeTrue();
        await f.ViewModel.EnableConversationalRepliesCommand.ExecuteAsync();
        f.ViewModel.AreConversationalRepliesEnabled.Should().BeTrue();
        f.ViewModel.AreSpokenSendRepliesEnabled.Should().BeTrue();
        f.ViewModel.ConversationalReplyStatus.Should().Contain("On.");
        f.Voice.IsListening.Should().BeFalse();
        await f.ViewModel.DisableConversationalRepliesCommand.ExecuteAsync();
        f.ConversationalPreferences.Value.Should().BeFalse();
        f.ViewModel.AreSpokenSendRepliesEnabled.Should().BeFalse();
        f.ViewModel.Dispose();
        f.ConversationalConfiguration!.Observe();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Native_preference_closure_during_confirmation_reports_unconfirmed_without_listening(bool enabled)
    {
        var f = new Fixture(enableConversationalReplies: true);
        try
        {
            f.ViewModel.BindConversationalReplyNativeLifetime(static () => true);
            if (!enabled) { await f.ViewModel.EnableConversationalRepliesCommand.ExecuteAsync(); }
            f.ConversationalPreferences.AfterConfirm = () =>
                f.ViewModel.BindConversationalReplyNativeLifetime(static () => false);

            var command = enabled
                ? f.ViewModel.EnableConversationalRepliesCommand
                : f.ViewModel.DisableConversationalRepliesCommand;
            await command.ExecuteAsync();

            f.ConversationalPreferences.Value.Should().Be(enabled);
            f.ConversationalPreferences.Pending.Should().BeTrue();
            f.ConversationalConfiguration!.Get().Should().BeNull();
            f.ViewModel.AreConversationalRepliesEnabled.Should().BeFalse();
            f.ViewModel.ConversationalReplyStatus.Should().Contain("be read");
            f.ViewModel.ResponseTitle.Should().Be("Automatic voice reply setting not confirmed.");
            f.ViewModel.ResponseBody.Should().Be("Automatic replies remain unavailable. Check the saved setting and its audit result before changing it again.");
            f.ViewModel.CanChangeConversationalReplies.Should().BeFalse();
            f.Voice.IsListening.Should().BeFalse();
            f.TextToSpeech.SpokenText.Should().BeNull();
        }
        finally { f.ViewModel.Dispose(); }
    }

    [Fact]
    public async Task Shared_preference_revocation_closes_the_routing_reply_without_a_late_send()
    {
        var f = new Fixture(enableConversationalReplies: true, enableQuestionReplies: true);
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        await f.ViewModel.InitializeAsync();
        f.ViewModel.BindSessionRoutingCaptureRelease(Kora.Application.Voice.HandsFreeVoiceContinuation.CaptureRelease.Preserved);
        f.ConversationalPreferences.Value = true;
        f.ViewModel.BindSpokenSendReplyConfiguration(new(f.ConversationalConfiguration!));
        var store = BindRequestCommands(f);
        f.ViewModel.PublishForegroundConversationTarget(new(store.Session, static () => true));
        f.ViewModel.BindSpokenSendReview(admitted => (admitted, static () => { }));
        var ready = ObserveSpokenSendCapture(f);
        var operation = f.RaiseActivatedTranscriptAsync("Kora, ask this conversation original", 1);
        await Task.WhenAny(operation, ready).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        ready.IsCompleted.Should().BeTrue(f.ViewModel.ResponseBody);
        f.Voice.IsListening.Should().BeTrue();
        f.ConversationalPreferences.Value = false;
        f.ConversationalConfiguration!.Observe();
        f.Voice.RaiseTranscript("send", 1);
        await operation.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        f.ViewModel.AreConversationalRepliesEnabled.Should().BeFalse();
        f.ViewModel.AreSpokenSendRepliesEnabled.Should().BeFalse();
        store.RequestRetentions.Should().Be(0);
        f.Voice.IsListening.Should().BeFalse();
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task Actual_host_preference_controls_exact_playback_reply_and_replacement_retires_it()
    {
        var f = new Fixture(enableConversationalReplies: true, enableQuestionReplies: true);
        f.VoiceConsent.Consent = true;
        f.Voice.Microphones = [new("mic", "Synthetic")];
        f.Voice.DefaultMicrophoneId = "mic";
        f.ViewModel.BindVoiceOwnershipGate(static () => true);
        f.ViewModel.BindConversationalReplyNativeLifetime(static () => true);
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.EnableConversationalRepliesCommand.ExecuteAsync();
        using var host = new InteractionFixture();
        var question = await host.QuestionAsync();
        await using var replies = f.ViewModel.BindQuestionVoiceReplies(host.Questions, host.Time,
            NullLogger<HostQuestionVoiceReplyService>.Instance)!;
        await replies.OpenConversationalAsync(question, static () => true, _ => { }, TestContext.Current.CancellationToken);
        f.Voice.IsListening.Should().BeTrue();
        f.TextToSpeech.SpokenText.Should().Be("Choose Option 1: First. Option 2: Second. Choose one option.");
        f.ConversationalConfiguration!.Observe();
        f.Voice.IsListening.Should().BeFalse();
        await replies.Quiescence;
        f.ViewModel.Dispose();
    }
}
