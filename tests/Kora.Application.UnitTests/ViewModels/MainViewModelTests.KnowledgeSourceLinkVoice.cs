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
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task KnowledgeLinkReadsBackBeforeSeparateVoiceConfirmation(bool unlink, bool cancel)
    {
        var f = await ReplyHostAsync();
        var target = new KnowledgeLinkTarget();
        f.ViewModel.BindKnowledgeSourceLinkVoice(target);
        await f.RaiseActivatedTranscriptAsync("Kora, " + (unlink ? "review source unlink" : "review source link Team notes"), 1);
        f.TextToSpeech.SpokenText.Should().Be(target.Readback);
        target.Read.Should().BeTrue();
        target.Confirmations.Should().Be(0);
        await f.RaiseActivatedTranscriptAsync("Kora, " + (cancel ? "cancel source link" : unlink ? "confirm source unlink" : "confirm source link"), 1);
        target.Confirmations.Should().Be(cancel ? 0 : 1);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm source link", 1);
        target.Confirmations.Should().Be(cancel ? 0 : 1);
        f.ViewModel.Transcript.Should().Contain("refused");
        f.ViewModel.UnbindKnowledgeSourceLinkVoice(target);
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
    public async Task KnowledgeLinkRefusesMissingOrChangedAuthority(string boundary)
    {
        var f = await ReplyHostAsync();
        var target = new KnowledgeLinkTarget { IsCurrent = boundary is not "stale", Failure = boundary };
        if (boundary is not "none") { f.ViewModel.BindKnowledgeSourceLinkVoice(target); }
        if (boundary is "multiple") { f.ViewModel.BindKnowledgeSourceLinkVoice(new KnowledgeLinkTarget()); }
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "late") { target.IsCurrent = false; }
            if (boundary is "binding") { f.ViewModel.UnbindKnowledgeSourceLinkVoice(target); }
        };
        if (boundary is "typed") { await f.RunAsync("review source link Team notes"); }
        else { await f.RaiseActivatedTranscriptAsync((boundary is "activation" ? "" : "Kora, ")
            + (boundary is "malformed" ? "confirm source link extra" : "review source link Team notes"), 1); }
        target.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().ContainAny("refused", "unconfirmed");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("binding")]
    [InlineData("confirm")]
    public async Task KnowledgeLinkConfirmationRevalidatesAndSurfacesUncertainFailure(string fault)
    {
        var f = await ReplyHostAsync();
        var target = new KnowledgeLinkTarget();
        f.ViewModel.BindKnowledgeSourceLinkVoice(target);
        await f.RaiseActivatedTranscriptAsync("Kora, review source link Team notes", 1);
        if (fault is "stale") { target.IsCurrent = false; }
        if (fault is "binding") { f.ViewModel.UnbindKnowledgeSourceLinkVoice(target); }
        target.Failure = fault;
        await f.RaiseActivatedTranscriptAsync("Kora, confirm source link", 1);
        target.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().ContainAny("refused", "unconfirmed");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task KnowledgeLinkAutomaticReplyHasSeparateVoiceRequest(bool unlink, bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        var target = new KnowledgeLinkTarget();
        f.ViewModel.BindKnowledgeSourceLinkVoice(target);
        var confirm = unlink ? "confirm source unlink" : "confirm source link";
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = cancel ? "cancel source link" : confirm;
        await f.RaiseActivatedTranscriptAsync("Kora, " + (unlink ? "review source unlink" : "review source link Team notes"), 1);
        target.Read.Should().BeTrue();
        target.Confirmations.Should().Be(cancel ? 0 : 1);
        f.Voice.StartedPhrases.Should().Equal(confirm, "cancel source link");
        f.Voice.IsCaptureQuiescent.Should().BeTrue();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task KnowledgeLinkReplyRetirementCannotArmConfirmationAfterPlayback()
    {
        var f = await AutomaticConfirmationHost();
        var target = new KnowledgeLinkTarget();
        f.ViewModel.BindKnowledgeSourceLinkVoice(target);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = "not a confirmation";
        f.ViewModel.PropertyChanged += (_, _) =>
        {
            if (f.ViewModel.Transcript.StartsWith("The voice confirmation window closed without the required reply.", StringComparison.Ordinal))
            { target.IsCurrent = false; }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, review source link Team notes", 1);
        target.Read.Should().BeFalse();
        target.Confirmations.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain("refused");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task KnowledgeLinkRejectsForgedOriginAndReentrantRequests()
    {
        var f = await ReplyHostAsync();
        var target = new KnowledgeLinkTarget();
        f.ViewModel.BindKnowledgeSourceLinkVoice(target);
        var dispatch = typeof(MainViewModel).GetMethod("ExecuteKnowledgeSourceLinkVoiceAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        using (var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request))
        {
            await (Task)dispatch.Invoke(f.ViewModel, [new KnowledgeSourceLinkVoiceCommand(KnowledgeSourceLinkVoiceCommand.Operation.ReviewLink, "Team notes"),
                "Kora, review source link Team notes", SecurityAuditInitiator.VoiceCommand])!;
        }
        target.Read.Should().BeFalse();
        Task? nested = null;
        target.BeforePrepare = () => nested = (Task)dispatch.Invoke(f.ViewModel,
            [new KnowledgeSourceLinkVoiceCommand(KnowledgeSourceLinkVoiceCommand.Operation.ReviewUnlink),
                "Kora, review source unlink", SecurityAuditInitiator.VoiceCommand])!;
        await f.RaiseActivatedTranscriptAsync("Kora, review source link Team notes", 1);
        await nested!;
        target.Confirmations.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void KnowledgeLinkPhrasesAreDisjointFromActualFixedPhraseInventory()
    {
        var phrases = typeof(SessionCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Where(type => type != typeof(KnowledgeSourceLinkVoiceCommand))
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!)
            .Concat([
                "preview " + AuditRetentionCommand.OptionId + " 30",
                "preview " + DiagnosticRetentionCommand.OptionId + " 1",
                "review session retention-apply 00000000-0000-0000-0000-000000000001 1 0",
                "confirm session retention-apply 00000000-0000-0000-0000-000000000001 1 0",
            ]).ToArray();
        phrases.Should().Contain("exception report confirm").And.Contain("find text").And.Contain("confirm model change");
        foreach (var phrase in phrases)
        {
            KnowledgeSourceLinkVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            foreach (var fresh in KnowledgeSourceLinkVoiceCommand.FixedPhrases)
            {
                fresh.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                phrase.StartsWith(fresh, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
    }

    private sealed class KnowledgeLinkTarget : IKnowledgeSourceLinkVoiceTarget
    {
        public bool IsCurrent { get; set; } = true;
        public string Status => "Source link completed.";
        public string Readback => "Link Team notes to conversation Alpha. Folder C:\\Notes, 3 files, version 2, revision exact. Nothing is copied.";
        public bool Read { get; private set; }
        public int Confirmations { get; private set; }
        public string? Failure { get; set; }
        public Action? BeforePrepare { get; set; }
        private HostRequest? original;
        public Task<string> PrepareVoiceReviewAsync(KnowledgeSourceLinkVoiceCommand command, Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            original = HostActivity.RequireCurrent().Request;
            BeforePrepare?.Invoke();
            if (Failure is "prepare") { throw new InvalidOperationException("Private source unavailable."); }
            return Task.FromResult(Readback);
        }
        public void CompleteVoiceReadback()
        {
            if (Failure is "readback") { throw new IOException("Private readback failed."); }
            Read = true;
        }
        public Task ConfirmVoiceReviewAsync(KnowledgeSourceLinkVoiceCommand.Operation operation, CancellationToken token)
        {
            Read.Should().BeTrue();
            var current = HostActivity.RequireCurrent().Request;
            current.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            current.RequestId.Should().NotBe(original!.RequestId);
            if (Failure is "confirm") { throw new IOException("Commit readback unconfirmed."); }
            Confirmations++;
            return Task.CompletedTask;
        }
        public void CancelVoiceReview() { }
    }
}
