using System.Reflection;
using AwesomeAssertions;
using Kora.Application.Hosting;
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task SessionSourceOpenerPreservesOriginAndAuditsOnlyNavigation(bool voice)
    {
        var f = await ReplyHostAsync();
        var store = BindSessions(f);
        var opener = new SourceWindowOpener();
        f.ViewModel.BindSessionKnowledgeSourceOpener(opener);
        var phrase = "session source open " + store.Session.Authority.SessionId.Value.ToString("D");
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, " + phrase, 1); }
        else { await f.RunAsync(phrase); }
        opener.Session.Should().Be(store.Session.Authority.SessionId);
        opener.Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        opener.Opened.Should().BeTrue();
        f.TextToSpeech.SpokenText.Should().Be(voice ? SourceWindowOpener.Readback : null);
        f.ViewModel.ResponseTitle.Should().Be("Conversation source window opened.");
        f.Audit.Events.Where(item => string.Equals(item.ActionId, "session.source.open", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events.Where(item => string.Equals(item.ActionId, "session.source.open", StringComparison.Ordinal)).Should().OnlyContain(item =>
            item.Initiator == (voice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand));
        f.HostStore.Records.Should().BeEmpty();
        f.Session.LockCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("prefix")]
    [InlineData("call")]
    [InlineData("output")]
    [InlineData("failure")]
    [InlineData("late")]
    [InlineData("binding")]
    public async Task SessionSourceOpenerRefusesUnavailableOrChangedAuthority(string boundary)
    {
        var f = await ReplyHostAsync();
        var store = BindSessions(f);
        var opener = new SourceWindowOpener { Fail = boundary is "failure" };
        f.ViewModel.BindSessionKnowledgeSourceOpener(boundary is "unbound" ? null : opener);
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "late") { f.CallState.SetState(CallState.Active); }
            if (boundary is "binding") { f.ViewModel.BindSessionKnowledgeSourceOpener(null); }
        };
        await f.RaiseActivatedTranscriptAsync((boundary is "prefix" ? "" : "Kora, ")
            + "session source open " + store.Session.Authority.SessionId.Value.ToString("D"), 1);
        opener.Opened.Should().BeFalse();
        f.ViewModel.ResponseTitle.Should().NotBe("Conversation source window opened.");
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "session.source.open", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Succeeded);
        f.HostStore.Records.Should().BeEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task SessionSourceOpenerCancellationAndPostOpenRevocationCannotReportSuccess()
    {
        var f = await ReplyHostAsync();
        var store = BindSessions(f);
        var opener = new SourceWindowOpener { AfterOpen = () => f.ViewModel.BindSessionKnowledgeSourceOpener(null) };
        f.ViewModel.BindSessionKnowledgeSourceOpener(opener);
        await f.RunAsync("session source open " + store.Session.Authority.SessionId.Value.ToString("D"));
        f.Audit.Events.Should().Contain(item => string.Equals(item.ActionId, "session.source.open", StringComparison.Ordinal)
            && item.Outcome == SecurityAuditOutcome.Cancelled);
        f.ViewModel.ResponseTitle.Should().NotBe("Conversation source window opened.");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void SessionSourceOpenerIsDisjointFromActualFixedPhrasesIncludingLinkAndQuestionRoutes()
    {
        var phrases = typeof(SessionCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!)
            .Concat(SessionCommand.DiscoveryPhrases).ToArray();
        phrases.Should().Contain("review source link").And.Contain("open linked source")
            .And.Contain("get source answer").And.Contain("find source excerpts");
        const string fresh = "session source open 00000000-0000-0000-0000-000000000001";
        foreach (var phrase in phrases)
        {
            SessionCommand.Parse(phrase, "Kora")?.Operation.Should().NotBe(SessionCommandOperation.KnowledgeSourceOpen, phrase);
            fresh.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            phrase.StartsWith("session source open", StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
        }
        KnowledgeSourceLinkVoiceCommand.Parse(fresh, "Kora").Should().BeNull();
        KnowledgeSourceQuestionVoiceCommand.Parse(fresh, "Kora").Should().BeNull();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, false)]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    public async Task SessionSourceOpenerCannotPromoteForgedOrInvokedVoiceToOriginalAuthority(RequestOrigin actual, bool invoked)
    {
        var f = await ReplyHostAsync();
        var store = BindSessions(f);
        var opener = new SourceWindowOpener();
        f.ViewModel.BindSessionKnowledgeSourceOpener(opener);
        // Read the production name revision without adding a test-only admission API.
        var names = (AssistantNameConfigurationService)typeof(MainViewModel)
            .GetField("assistantNameConfiguration", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(f.ViewModel)!;
        var request = new HostRequest(new(Guid.NewGuid()), store.Session.Authority.SessionId,
            new(Guid.NewGuid()), actual, invoked ? new(Guid.NewGuid()) : null);
        using (var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.ViewModel.ExecuteSessionCommandAsync(new(SessionCommandOperation.KnowledgeSourceOpen,
                store.Session.Authority.SessionId.Value), SecurityAuditInitiator.VoiceCommand,
                originalScopeEligibility: () => true, originalScopeNameRevision: names.Get().Revision);
        }
        opener.Opened.Should().BeFalse();
        f.Audit.Events.Should().NotContain(item => string.Equals(item.ActionId, "session.source.open", StringComparison.Ordinal));
        await f.ViewModel.DisposeAsync();
    }

    private sealed class SourceWindowOpener : ISessionKnowledgeSourceOpener
    {
        internal const string Readback = "Open the documentation source window for conversation: Alpha. This only opens the window. No source will be linked or read, and no question will be asked.";
        internal HostId<SessionIdentity>? Session { get; private set; }
        internal RequestOrigin? Origin { get; private set; }
        internal bool Opened { get; private set; }
        internal bool Fail { get; init; }
        internal Action? AfterOpen { get; init; }

        public async Task OpenAsync(HostId<SessionIdentity> session, RequestOrigin origin, Func<bool> admitted,
            Func<string, Func<bool>, CancellationToken, Task>? readback, CancellationToken token)
        {
            Session = session;
            Origin = origin;
            if (Fail) { throw new IOException("Source window unavailable."); }
            if (readback is not null) { await readback(Readback, admitted, token); }
            if (!admitted()) { throw new OperationCanceledException("Original source changed."); }
            Opened = true;
            AfterOpen?.Invoke();
        }
    }
}
