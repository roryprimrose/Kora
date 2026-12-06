using System.Reflection;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("check", false)]
    [InlineData("open new issue", true)]
    [InlineData("open issue 12", false)]
    public async Task Exception_report_voice_reads_back_before_a_separate_confirm_or_cancel(string operation, bool cancel)
    {
        var f = await ReplyHostAsync();
        var target = new ReportVoiceTarget();
        f.ViewModel.BindExceptionReportVoice(target);
        await f.RaiseActivatedTranscriptAsync("Kora, exception report " + operation, 1);
        f.TextToSpeech.SpokenText.Should().Be(target.Readback);
        target.Read.Should().BeTrue();
        target.Confirmations.Should().Be(0);
        await f.RaiseActivatedTranscriptAsync("Kora, exception report " + (cancel ? "cancel" : "confirm"), 1);
        target.Confirmations.Should().Be(cancel ? 0 : 1, f.ViewModel.Transcript);
        await f.RaiseActivatedTranscriptAsync("Kora, exception report confirm", 1);
        target.Confirmations.Should().Be(cancel ? 0 : 1);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.UnbindExceptionReportVoice(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("owner")]
    [InlineData("activation")]
    [InlineData("target")]
    [InlineData("binding")]
    [InlineData("none")]
    [InlineData("multiple")]
    [InlineData("stale")]
    [InlineData("malformed")]
    [InlineData("typed")]
    [InlineData("prepare-fails")]
    [InlineData("readback-fails")]
    public async Task Exception_report_voice_refuses_missing_or_changed_admission_without_execution(string boundary)
    {
        var f = await ReplyHostAsync();
        var target = new ReportVoiceTarget
        {
            IsCurrent = boundary is not "stale",
            Failure = boundary is "prepare-fails" or "readback-fails" ? boundary : null,
        };
        if (boundary is not "none") { f.ViewModel.BindExceptionReportVoice(target); }
        if (boundary is "multiple") { f.ViewModel.BindExceptionReportVoice(new ReportVoiceTarget()); }
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "target") { target.IsCurrent = false; }
            if (boundary is "binding") { f.ViewModel.UnbindExceptionReportVoice(target); }
        };
        if (boundary is "typed") { await f.RunAsync("exception report check"); }
        else { await f.RaiseActivatedTranscriptAsync((boundary is "activation" ? "" : "Kora, ")
            + "exception report check" + (boundary is "malformed" ? " extra" : ""), 1); }
        target.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain(boundary is "prepare-fails" or "readback-fails" or "output" or "target" or "binding"
            ? "unconfirmed" : "refused");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("binding")]
    [InlineData("failure")]
    public async Task Exception_report_confirmation_revalidates_and_reports_failure(string boundary)
    {
        var f = await ReplyHostAsync();
        var target = new ReportVoiceTarget();
        f.ViewModel.BindExceptionReportVoice(target);
        await f.RaiseActivatedTranscriptAsync("Kora, exception report check", 1);
        if (boundary is "target") { target.IsCurrent = false; }
        if (boundary is "binding") { f.ViewModel.UnbindExceptionReportVoice(target); }
        if (boundary is "failure") { target.Failure = "confirm-fails"; }
        await f.RaiseActivatedTranscriptAsync("Kora, exception report confirm", 1);
        target.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain(boundary is "failure" ? "unconfirmed" : "refused");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void Exception_report_phrases_are_disjoint_from_the_actual_complete_fixed_phrase_inventory()
    {
        var phrases = typeof(SessionCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Where(type => type != typeof(ExceptionReportVoiceCommand))
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!).ToArray();
        phrases.Should().Contain("review external browser").And.Contain("find text").And.Contain("confirm model change");
        foreach (var phrase in phrases)
        {
            ExceptionReportVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            foreach (var fresh in ExceptionReportVoiceCommand.FixedPhrases)
            {
                fresh.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                phrase.StartsWith(fresh, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
        foreach (var phrase in ExceptionReportVoiceCommand.FixedPhrases.Append("exception report open issue 12"))
        {
            ModelSelectionCommand.Parse(phrase, "Kora").Should().BeNull();
            ModelChangeCommand.Parse(phrase, "Kora").Should().BeNull();
            Kora.Application.Configuration.ModelPinCommand.Parse(phrase, "Kora").Should().BeNull();
            FileAccessSpokenReply.Parse(phrase, "Kora").Should().BeNull();
            Kora.Core.Network.ExternalBrowser.ExternalBrowserVoiceCommand.Parse(phrase, "Kora").Should().BeNull();
            Kora.Core.Context.LiteralFindVoiceCommand.Parse(phrase, "Kora").Should().BeNull();
        }
    }

    private sealed class ReportVoiceTarget : IExceptionReportVoiceTarget
    {
        public bool IsCurrent { get; set; } = true;
        public string Status => "Report action completed without posting.";
        public string Readback => "Check the fingerprint at api.github.com. Nothing is posted.";
        public bool Read { get; private set; }
        public int Confirmations { get; private set; }
        public string? Failure { get; set; }
        public Action? BeforePrepare { get; set; }
        public string PrepareVoiceReview(ExceptionReportVoiceCommand command, Func<bool> admitted)
        {
            admitted().Should().BeTrue();
            BeforePrepare?.Invoke();
            if (Failure is "prepare-fails") { throw new InvalidOperationException("Synthetic preparation failure."); }
            return Readback;
        }
        public void CompleteVoiceReadback()
        {
            if (Failure is "readback-fails") { throw new IOException("Synthetic readback failure."); }
            Read = true;
        }
        public Task ConfirmVoiceReviewAsync()
        {
            Read.Should().BeTrue();
            HostActivity.RequireCurrent().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            if (Failure is "confirm-fails") { throw new IOException("Synthetic confirmation failure."); }
            Confirmations++;
            return Task.CompletedTask;
        }
        public void CancelVoiceReview() { }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exception_report_automatic_reply_is_separate_and_accepts_only_its_bound_choice(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        var target = new ReportVoiceTarget();
        f.ViewModel.BindExceptionReportVoice(target);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = cancel ? "exception report cancel" : "exception report confirm";
        await f.RaiseActivatedTranscriptAsync("Kora, exception report check", 1);
        target.Read.Should().BeTrue();
        target.Confirmations.Should().Be(cancel ? 0 : 1);
        f.Voice.StartedPhrases.Should().Equal("exception report confirm", "exception report cancel");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task Exception_report_voice_origin_cannot_be_forged_and_reentrant_commands_cannot_replace_review()
    {
        var f = await ReplyHostAsync();
        var target = new ReportVoiceTarget();
        f.ViewModel.BindExceptionReportVoice(target);
        var dispatch = typeof(MainViewModel).GetMethod("ExecuteExceptionReportVoiceCommandAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        using (var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            await (Task)dispatch.Invoke(f.ViewModel, [new ExceptionReportVoiceCommand(ExceptionReportVoiceCommand.Operation.Check),
                "Kora, exception report check", SecurityAuditInitiator.VoiceCommand])!;
        }
        target.Read.Should().BeFalse();
        Task? nested = null;
        target.BeforePrepare = () => nested = (Task)dispatch.Invoke(f.ViewModel,
            [new ExceptionReportVoiceCommand(ExceptionReportVoiceCommand.Operation.Check),
                "Kora, exception report check", SecurityAuditInitiator.VoiceCommand])!;
        await f.RaiseActivatedTranscriptAsync("Kora, exception report check", 1);
        await nested!;
        target.Read.Should().BeTrue();
        target.Confirmations.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task Exception_report_reply_retirement_after_speech_does_not_complete_readback()
    {
        var f = await AutomaticConfirmationHost();
        var target = new ReportVoiceTarget();
        f.ViewModel.BindExceptionReportVoice(target);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "exception report confirm";
        f.Voice.BeforeEnd = () => target.IsCurrent = false;
        await f.RaiseActivatedTranscriptAsync("Kora, exception report check", 1);
        target.Read.Should().BeFalse();
        target.Confirmations.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task Exception_report_target_retired_at_playback_completion_cannot_arm_confirmation()
    {
        var f = await ReplyHostAsync();
        var target = new ReportVoiceTarget();
        f.ViewModel.BindExceptionReportVoice(target);
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(MainViewModel.IsSpeaking) && !f.ViewModel.IsSpeaking)
            { target.IsCurrent = false; }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, exception report check", 1);
        target.Read.Should().BeFalse();
        target.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain("refused");
        await f.ViewModel.DisposeAsync();
    }
}
