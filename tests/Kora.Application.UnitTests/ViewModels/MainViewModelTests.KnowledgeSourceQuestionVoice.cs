using System.Reflection;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.KnowledgeSources;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("open linked source")]
    [InlineData("find source excerpts: alpha?")]
    public async Task SourceQuestionPreparationSpeaksOnlyStatusAndNeverRunsAModel(string phrase)
    {
        var f = await ReplyHostAsync();
        var target = new SourceQuestionTarget();
        f.ViewModel.BindKnowledgeSourceQuestionVoice(target);
        await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1);
        target.Executions.Should().Be(1);
        target.Confirmations.Should().Be(0);
        f.TextToSpeech.SpokenText.Should().Be(target.Status);
        f.ViewModel.UnbindKnowledgeSourceQuestionVoice(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceQuestionReadsBackThenRequiresSeparateConfirmOrCancel(bool cancel)
    {
        var f = await ReplyHostAsync();
        var target = new SourceQuestionTarget();
        f.ViewModel.BindKnowledgeSourceQuestionVoice(target);
        await f.RaiseActivatedTranscriptAsync("Kora, get source answer", 1);
        target.Read.Should().BeTrue();
        target.Confirmations.Should().Be(0);
        f.TextToSpeech.SpokenText.Should().Be(target.Readback);
        await f.RaiseActivatedTranscriptAsync("Kora, " + (cancel ? "cancel source question" : "get source answer"), 1);
        target.Confirmations.Should().Be(cancel ? 0 : 1);
        f.TextToSpeech.SpokenText.Should().Be(target.Readback, "answers and citations must not be spoken");
        f.ViewModel.UnbindKnowledgeSourceQuestionVoice(target);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("none")]
    [InlineData("multiple")]
    [InlineData("typed")]
    [InlineData("activation")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("owner")]
    [InlineData("stale")]
    [InlineData("late")]
    [InlineData("binding")]
    [InlineData("prepare")]
    [InlineData("readback")]
    [InlineData("malformed")]
    [InlineData("execute")]
    public async Task SourceQuestionRefusesMissingOrChangedAuthorityWithoutModelConfirmation(string boundary)
    {
        var f = await ReplyHostAsync();
        var target = new SourceQuestionTarget { IsCurrent = boundary is not "stale", Failure = boundary };
        if (boundary is not "none") { f.ViewModel.BindKnowledgeSourceQuestionVoice(target); }
        if (boundary is "multiple") { f.ViewModel.BindKnowledgeSourceQuestionVoice(new SourceQuestionTarget()); }
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "late") { target.IsCurrent = false; }
            if (boundary is "binding") { f.ViewModel.UnbindKnowledgeSourceQuestionVoice(target); }
        };
        if (boundary is "typed") { await f.RunAsync("get source answer"); }
        else { await f.RaiseActivatedTranscriptAsync((boundary is "activation" ? "" : "Kora, ")
            + (boundary is "malformed" ? "get source answer extra" : boundary is "execute" ? "open linked source" : "get source answer"), 1); }
        target.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().ContainAny("refused", "unconfirmed");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("confirm")]
    [InlineData("target")]
    public async Task SourceQuestionConfirmationRevalidatesExactTarget(string fault)
    {
        var f = await ReplyHostAsync();
        var target = new SourceQuestionTarget();
        var other = new SourceQuestionTarget { IsCurrent = false };
        f.ViewModel.BindKnowledgeSourceQuestionVoice(target);
        f.ViewModel.BindKnowledgeSourceQuestionVoice(other);
        await f.RaiseActivatedTranscriptAsync("Kora, get source answer", 1);
        if (fault is "stale") { target.IsCurrent = false; }
        if (fault is "target") { target.IsCurrent = false; other.IsCurrent = true; }
        target.Failure = fault;
        await f.RaiseActivatedTranscriptAsync("Kora, get source answer", 1);
        target.Confirmations.Should().Be(0);
        other.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().ContainAny("refused", "unconfirmed");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceQuestionAutomaticReplyUsesASeparateVoiceRequest(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        var target = new SourceQuestionTarget();
        f.ViewModel.BindKnowledgeSourceQuestionVoice(target);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = cancel ? "cancel source question" : "get source answer";
        await f.RaiseActivatedTranscriptAsync("Kora, get source answer", 1);
        target.Read.Should().BeTrue();
        target.Confirmations.Should().Be(cancel ? 0 : 1);
        f.Voice.StartedPhrases.Should().Equal("get source answer", "cancel source question");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task SourceQuestionRejectsForgedOriginAndReentrantRequests()
    {
        var f = await ReplyHostAsync();
        var target = new SourceQuestionTarget();
        f.ViewModel.BindKnowledgeSourceQuestionVoice(target);
        var dispatch = typeof(MainViewModel).GetMethod("ExecuteKnowledgeSourceQuestionVoiceAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        using (var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            await (Task)dispatch.Invoke(f.ViewModel, [new KnowledgeSourceQuestionVoiceCommand(KnowledgeSourceQuestionVoiceCommand.Operation.Answer),
                "Kora, get source answer", SecurityAuditInitiator.VoiceCommand])!;
        }
        target.Read.Should().BeFalse();
        Task? nested = null;
        target.BeforePrepare = () => nested = (Task)dispatch.Invoke(f.ViewModel,
            [new KnowledgeSourceQuestionVoiceCommand(KnowledgeSourceQuestionVoiceCommand.Operation.Answer),
                "Kora, get source answer", SecurityAuditInitiator.VoiceCommand])!;
        await f.RaiseActivatedTranscriptAsync("Kora, get source answer", 1);
        await nested!;
        target.Confirmations.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task SourceQuestionReplyRetirementCannotArmConfirmationAfterPlayback()
    {
        var f = await AutomaticConfirmationHost();
        var target = new SourceQuestionTarget();
        f.ViewModel.BindKnowledgeSourceQuestionVoice(target);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "not a confirmation";
        f.ViewModel.PropertyChanged += (_, _) =>
        {
            if (f.ViewModel.Transcript.StartsWith("The voice confirmation window closed without the required reply.", StringComparison.Ordinal))
            { target.IsCurrent = false; }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, get source answer", 1);
        target.Read.Should().BeFalse();
        target.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain("refused");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void SourceQuestionPhrasesAreDisjointFromActualFixedPhraseInventoryIncludingSourceLinkAndRetention()
    {
        var phrases = typeof(SessionCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Where(type => type != typeof(KnowledgeSourceQuestionVoiceCommand))
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!)
            .Concat([
                "preview " + AuditRetentionCommand.OptionId + " 30",
                "preview " + DiagnosticRetentionCommand.OptionId + " 1",
                "review session retention-apply 00000000-0000-0000-0000-000000000001 1 0",
                "confirm session retention-apply 00000000-0000-0000-0000-000000000001 1 0",
                "answer using source", "search file", "answer file",
            ]).ToArray();
        phrases.Should().Contain("review source link").And.Contain("find text").And.Contain("confirm model change")
            .And.Contain("owned skill start-test");
        foreach (var phrase in phrases)
        {
            KnowledgeSourceQuestionVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            foreach (var fresh in KnowledgeSourceQuestionVoiceCommand.FixedPhrases)
            {
                fresh.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                phrase.StartsWith(fresh, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
    }

    private sealed class SourceQuestionTarget : IKnowledgeSourceQuestionVoiceTarget
    {
        public bool IsCurrent { get; set; } = true;
        public string Status => "Excerpts found. Read the result in the source window.";
        public string Readback => "Question: alpha? Using 2 excerpts, 40 bytes. The answer uses the model on this PC and is saved in this conversation.";
        public bool Read { get; private set; }
        public int Executions { get; private set; }
        public int Confirmations { get; private set; }
        public string? Failure { get; set; }
        public Action? BeforePrepare { get; set; }
        private HostRequest? original;
        public Task<string> ExecuteVoiceAsync(KnowledgeSourceQuestionVoiceCommand command, Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            if (Failure is "execute") { throw new IOException("Private source unavailable."); }
            Executions++;
            return Task.FromResult(Status);
        }
        public Task<string> PrepareVoiceAnswerAsync(Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            original = HostActivity.RequireCurrent().Request;
            BeforePrepare?.Invoke();
            if (Failure is "prepare") { throw new InvalidOperationException("Private source unavailable."); }
            return Task.FromResult(Readback);
        }
        public void CompleteVoiceReadback()
        {
            if (Failure is "readback") { throw new IOException("Readback unconfirmed."); }
            Read = true;
        }
        public Task ConfirmVoiceAnswerAsync(CancellationToken token)
        {
            Read.Should().BeTrue();
            var current = HostActivity.RequireCurrent().Request;
            current.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            current.RequestId.Should().NotBe(original!.RequestId);
            if (Failure is "confirm") { throw new IOException("Answer unconfirmed."); }
            Confirmations++;
            return Task.CompletedTask;
        }
        public void CancelVoiceQuestion() { }
    }
}
