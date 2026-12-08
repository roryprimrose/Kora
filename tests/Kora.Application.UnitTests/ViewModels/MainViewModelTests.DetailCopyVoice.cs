using AwesomeAssertions;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Context;
using Kora.Core.Voice;
using static Kora.Application.Presentation.IDetailCopyVoiceTarget;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private sealed class CopyVoiceTarget : IDetailCopyVoiceTarget
    {
        public bool IsCurrent { get; set; } = true;
        public bool CaptureAvailable { get; set; } = true;
        public bool Formatting { get; set; } = true;
        public int Copies { get; private set; }
        public Func<Func<bool>, Task<DetailCopyResult>>? Execute { get; set; }

        public DetailCopyVoiceReview? Capture(DetailCopyVoiceCommand.Operation operation) => !CaptureAvailable ? null
            : new(operation, new(23, Formatting), () => IsCurrent, async admitted =>
            {
                admitted().Should().BeTrue();
                Copies++;
                return Execute is null ? new(DetailCopyOutcome.Copied) : await Execute(admitted);
            });
    }

    private sealed class DetailCopyClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Theory]
    [InlineData("all", "complete active Details view", true)]
    [InlineData("source", "exact Details source", false)]
    [InlineData("selection", "current Details selection", true)]
    public async Task DetailCopyRequiresContentFreeReadbackAndSeparateExactConfirmation(string operation, string description, bool formatting)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var target = new CopyVoiceTarget { Formatting = formatting };
        var recorder = new RecordingReplies(admit: true);
        model.BindChatReplyRecorder(recorder);
        model.BindDetailCopyVoice(this, target);
        f.Audit.BeforeWrite = item =>
        {
            if (item.ActionId is "details-copy" && item.Outcome == SecurityAuditOutcome.Succeeded)
            { model.Transcript.Should().NotContain("Details copied", "success is presented only after the terminal audit commits"); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, copy details " + operation, 1);
        target.Copies.Should().Be(0);
        f.TextToSpeech.SpokenText.Should().Contain(description).And.Contain("23 characters")
            .And.Contain("Other applications can read the clipboard").And.Contain("60 seconds");
        f.TextToSpeech.SpokenText.Should().Contain(formatting ? "Sanitized formatting is included" : "no formatting is included");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm details copy", 1);
        target.Copies.Should().Be(1);
        model.Transcript.Should().Contain("Details copied");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm details copy", 1);
        target.Copies.Should().Be(1, "one review grants one write only");
        recorder.Admitted.Should().BeEmpty();
        recorder.Retained.Should().BeEmpty();
        f.Audit.Events.Where(item => item.ActionId is "details-copy").Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Where(item => item.ActionId is "details-copy")
            .Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("ambiguous")]
    [InlineData("capture")]
    [InlineData("invalid")]
    [InlineData("unprefixed")]
    [InlineData("typed")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("owner")]
    [InlineData("readback")]
    [InlineData("speech-completion")]
    [InlineData("binding")]
    [InlineData("cancel")]
    [InlineData("yes")]
    [InlineData("selection")]
    [InlineData("expiry")]
    [InlineData("clock-back")]
    [InlineData("audit")]
    [InlineData("refused")]
    [InlineData("failed")]
    [InlineData("exception")]
    public async Task DetailCopyRefusesChangedOrMissingAuthorityWithoutClaimingSuccess(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var clock = new DetailCopyClock();
        var target = new CopyVoiceTarget { CaptureAvailable = boundary is not "capture" };
        if (boundary is not "none") { model.BindDetailCopyVoice(this, target, clock); }
        if (boundary is "ambiguous") { model.BindDetailCopyVoice(new object(), target); }
        if (boundary is "output") { model.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "owner") { model.BindVoiceOwnershipGate(static () => false); }
        if (boundary is "readback") { f.TextToSpeech.BeforeSpeak = () => target.IsCurrent = false; }
        if (boundary is "speech-completion")
        {
            model.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(model.IsSpeaking) && !model.IsSpeaking) { target.IsCurrent = false; }
            };
        }
        if (boundary is "binding") { f.TextToSpeech.BeforeSpeak = () => model.UnbindDetailCopyVoice(this); }
        var input = boundary is "invalid" ? "copy details unknown" : "copy details all";
        if (boundary is "typed") { await f.RunAsync("Kora, " + input); }
        else { await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + input, 1); }
        if (boundary is "selection") { model.InvalidateDetailCopyVoice(); }
        if (boundary is "expiry") { clock.Now = clock.Now.AddSeconds(60); }
        if (boundary is "clock-back") { clock.Now = clock.Now.AddTicks(-1); }
        f.Audit.BeforeWrite = item =>
        {
            if (boundary is "audit" && item.ActionId is "details-copy" && item.Outcome == SecurityAuditOutcome.Requested)
            { target.IsCurrent = false; }
        };
        target.Execute = _ => boundary switch
        {
            "exception" => throw new IOException("PRIVATE_COPIED_CONTENT"),
            "failed" => Task.FromResult(new DetailCopyResult(DetailCopyOutcome.Failed)),
            _ => Task.FromResult(new DetailCopyResult(DetailCopyOutcome.Refused, DetailCopyRefusal.ReviewChanged)),
        };
        await f.RaiseActivatedTranscriptAsync("Kora, " + (boundary is "cancel" ? "cancel details copy" :
            boundary is "yes" ? "yes" : "confirm details copy"), 1);
        target.Copies.Should().Be(boundary is "refused" or "failed" or "exception" ? 1 : 0);
        model.Transcript.Should().NotContain("Details copied").And.NotContain("PRIVATE_COPIED_CONTENT");
        f.TextToSpeech.SpokenText.Should().NotContain("PRIVATE_COPIED_CONTENT");
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "details-copy", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData("confirm details copy", 1)]
    [InlineData("cancel details copy", 0)]
    [InlineData("yes", 0)]
    public async Task DetailCopyAutomaticReplyAcceptsOnlyTheSeparateExactChoice(string reply, int copies)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        var target = new CopyVoiceTarget();
        model.BindDetailCopyVoice(this, target);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = reply;
        await f.RaiseActivatedTranscriptAsync("Kora, copy details all", 1);
        target.Copies.Should().Be(copies);
        f.Voice.StartedPhrases.Should().Equal("confirm details copy", "cancel details copy");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task DetailCopyConcurrentInputRetiresTheIncompleteReadback()
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        var target = new CopyVoiceTarget();
        model.BindDetailCopyVoice(this, target);
        Task concurrent = Task.CompletedTask;
        f.TextToSpeech.BeforeSpeak = () => concurrent = f.RunAsync("Kora, confirm details copy");
        await f.RaiseActivatedTranscriptAsync("Kora, copy details all", 1);
        await concurrent;
        f.TextToSpeech.BeforeSpeak = null;
        await f.RaiseActivatedTranscriptAsync("Kora, confirm details copy", 1);
        target.Copies.Should().Be(0);
        model.Transcript.Should().NotContain("Details copied");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DetailCopyUnrecoverableFailureSurfacesAndNeverClaimsSuccess(bool terminalAudit)
    {
        var f = await ReplyHostAsync();
        var model = f.ViewModel;
        var target = new CopyVoiceTarget();
        model.BindDetailCopyVoice(this, target);
        await f.RaiseActivatedTranscriptAsync("Kora, copy details all", 1);
        f.Audit.BeforeWrite = item =>
        {
            if (terminalAudit && item.ActionId is "details-copy" && item.Outcome == SecurityAuditOutcome.Succeeded)
            { throw new IOException("Deterministic terminal audit failure."); }
        };
        if (!terminalAudit) { target.Execute = _ => throw new NotSupportedException("Deterministic host failure."); }
        var confirming = (Func<Task>)(() => f.RaiseActivatedTranscriptAsync("Kora, confirm details copy", 1));
        if (terminalAudit) { await confirming.Should().ThrowAsync<IOException>(); }
        else { await confirming.Should().ThrowAsync<NotSupportedException>(); }
        target.Copies.Should().Be(1, "the admitted native operation was dispatched once");
        model.Transcript.Should().NotContain("Details copied");
        f.Audit.BeforeWrite = null;
        if (terminalAudit)
        { await ((Func<Task>)(async () => await model.DisposeAsync())).Should().ThrowAsync<IOException>(); }
        else
        {
            await f.RaiseActivatedTranscriptAsync("Kora, copy details all", 1);
            model.Transcript.Should().Contain("readback completed");
            await model.DisposeAsync();
        }
    }
}
