using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Hosting.SessionRouting;
using Kora.Core.Authorization;
using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

using static Kora.Application.Hosting.SessionRouting.SessionRoutingReview;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionRoutingTests
{
    [Theory]
    [InlineData(10, "none", "last", RecencyBasis.Recent)]
    [InlineData(29, "ambiguous", "last", RecencyBasis.Recent)]
    [InlineData(30, "none", "new", RecencyBasis.IdleUnrelated)]
    [InlineData(45, "none", "new", RecencyBasis.IdleUnrelated)]
    [InlineData(45, "ambiguous", "last", RecencyBasis.IdleKept)]
    [InlineData(45, "unavailable", "last", RecencyBasis.IdleKept)]
    [InlineData(45, "off", "last", RecencyBasis.IdleKept)]
    [InlineData(60, "unavailable", "new", RecencyBasis.FreshStart)]
    [InlineData(600, "ambiguous", "new", RecencyBasis.FreshStart)]
    [InlineData(600, "off", "new", RecencyBasis.FreshStart)]
    public async Task IdleTimeOfTheLastSelectedChatDecidesBetweenContinuingAndNew(
        int idleMinutes, string advice, string expected, RecencyBasis recency)
    {
        var f = new Fixture();
        var last = LastSelected(f);
        f.Activity[f.Entries[1].Authority.SessionId] = f.Time.Now.AddMinutes(-idleMinutes);
        f.Match = advice switch
        {
            "ambiguous" => SessionRouteMatch.Ambiguous,
            "unavailable" => SessionRouteMatch.Unavailable,
            _ => SessionRouteMatch.NoMatch,
        };
        var review = await f.Service.PrepareAsync("original voice", RequestOrigin.ActivatedVoice, static () => true, Token,
            lastSelected: last, standingAdvice: advice is "off" ? null : static () => true,
            voiceRouting: VoiceRoutingPreferences.Default);
        review.Recency.Should().Be(recency);
        review.LastSelectedIdle.Should().Be(TimeSpan.FromMinutes(idleMinutes));
        review.OneOffApplied.Should().BeFalse();
        f.RetentionReads.Should().Be(1);
        if (expected is "last")
        {
            review.ProposesNew.Should().BeFalse();
            review.Preselection!.Basis.Should().Be(PreselectionBasis.LastSelected);
            review.Candidates.Should().Equal(review.Preselection.Destination);
            return;
        }
        review.ProposesNew.Should().BeTrue();
        review.Preselection.Should().BeNull();
        review.NewSessionName.Value.Should().Be("original voice");
        review.Candidates.Select(item => item.Entry).Should().Equal(advice is "ambiguous"
            ? [f.Entries[1], f.Entries[0]] : new[] { f.Entries[1] });
        f.Messages.Should().BeEmpty();
        f.Creates.Should().Be(0);
        var receipt = await f.Service.SubmitAsync(await f.Service.SelectAsync(review, null, Token), Token);
        receipt.Target.Metadata!.Name.Value.Should().Be("original voice");
        f.Creates.Should().Be(1);
        f.Messages.Should().ContainSingle();
    }

    [Fact]
    public async Task ClearAdviceWinsWithoutReadingIdleTime()
    {
        var f = new Fixture();
        f.Activity[f.Entries[1].Authority.SessionId] = f.Time.Now.AddDays(-2);
        var review = await f.Service.PrepareAsync("original voice", RequestOrigin.ActivatedVoice, static () => true, Token,
            lastSelected: LastSelected(f), standingAdvice: static () => true, voiceRouting: VoiceRoutingPreferences.Default);
        review.Preselection!.Basis.Should().Be(PreselectionBasis.Inferred);
        review.Preselection.Destination.Entry.Should().Be(f.Entries[0]);
        review.Recency.Should().Be(RecencyBasis.NotApplied);
        review.ProposesNew.Should().BeFalse();
        f.RetentionReads.Should().Be(0);
    }

    [Theory]
    [InlineData("settings")]
    [InlineData("unsupported")]
    [InlineData("io")]
    [InlineData("invalid")]
    [InlineData("removed")]
    [InlineData("purged")]
    [InlineData("generation")]
    [InlineData("future")]
    public async Task UnknownIdleTimeOrSettingsKeepTheLastSelectedChatAndSaySo(string fault)
    {
        var f = new Fixture(retention: fault is not "unsupported");
        f.RetentionFault = fault;
        f.Activity[f.Entries[1].Authority.SessionId] = fault is "future" ? f.Time.Now.AddMinutes(1) : f.Time.Now.AddDays(-2);
        f.Match = SessionRouteMatch.NoMatch;
        var review = await f.Service.PrepareAsync("original voice", RequestOrigin.ActivatedVoice, static () => true, Token,
            lastSelected: LastSelected(f), standingAdvice: static () => true,
            voiceRouting: fault is "settings" ? null : VoiceRoutingPreferences.Default);
        review.Recency.Should().Be(fault is "settings" ? RecencyBasis.SettingsUnavailable : RecencyBasis.ActivityUnavailable);
        review.Preselection!.Basis.Should().Be(PreselectionBasis.LastSelected);
        review.Preselection.Destination.Entry.Should().Be(f.Entries[1]);
        review.LastSelectedIdle.Should().BeNull();
        review.ProposesNew.Should().BeFalse();
        f.RetentionReads.Should().Be(fault is "settings" or "unsupported" ? 0 : 1);
    }

    [Theory]
    [InlineData(OneOffDestination.NewChat, 0, true, "new")]
    [InlineData(OneOffDestination.LastChat, 0, true, "last")]
    [InlineData(OneOffDestination.LastChat, 0, false, "plain")]
    [InlineData(OneOffDestination.QuickQuestions, 1, true, "quick")]
    [InlineData(OneOffDestination.QuickQuestions, 0, true, "new-quick")]
    [InlineData(OneOffDestination.QuickQuestions, 2, true, "choose-quick")]
    [InlineData(OneOffDestination.QuickQuestions, 1, false, "plain")]
    public async Task OneOffQuestionsUseTheChosenDestinationOnlyWhenTheyWouldOtherwiseStartNew(
        OneOffDestination destination, int quickChats, bool oneOff, string expected)
    {
        var f = new Fixture();
        for (var index = 0; index < quickChats; index++) { f.Entries.Add(Fixture.Entry("Quick questions")); }
        var last = LastSelected(f);
        f.Activity[f.Entries[1].Authority.SessionId] = f.Time.Now.AddHours(-3);
        f.Matcher.Propose = snapshot => new(snapshot.Revision, SessionRouteMatch.NoMatch, [], oneOff);
        var review = await f.Service.PrepareAsync("what is 5 miles in km", RequestOrigin.ActivatedVoice, static () => true, Token,
            lastSelected: last, standingAdvice: static () => true, voiceRouting: new(30, 60, destination));
        review.Recency.Should().Be(RecencyBasis.FreshStart);
        review.OneOffApplied.Should().Be(expected is not ("new" or "plain"));
        switch (expected)
        {
            case "last":
                review.Preselection!.Basis.Should().Be(PreselectionBasis.LastSelected);
                review.Preselection.Destination.Entry.Should().Be(f.Entries[1]);
                break;
            case "quick":
                review.Preselection!.Basis.Should().Be(PreselectionBasis.QuickQuestions);
                review.Preselection.Destination.Name.Should().Be("Quick questions");
                review.Candidates.Should().Equal(review.Preselection.Destination);
                break;
            case "choose-quick":
                review.Preselection.Should().BeNull();
                review.ProposesNew.Should().BeFalse();
                review.Candidates.Should().HaveCount(2).And.OnlyContain(item => item.Name == "Quick questions");
                break;
            default:
                review.Preselection.Should().BeNull();
                review.ProposesNew.Should().BeTrue();
                review.Candidates.Select(item => item.Entry).Should().Equal(f.Entries[1]);
                break;
        }
        if (expected is "new-quick")
        {
            review.NewSessionName.Should().Be(VoiceRoutingPreferences.QuickQuestionsName);
            var receipt = await f.Service.SubmitAsync(await f.Service.SelectAsync(review, null, Token), Token);
            receipt.Target.Metadata!.Name.Should().Be(VoiceRoutingPreferences.QuickQuestionsName);
            f.Messages.Should().ContainSingle();
        }
        else { review.NewSessionName.Value.Should().Be("what is 5 miles in km"); }
    }

    [Theory]
    [InlineData(OneOffDestination.QuickQuestions, 1, true, "quick")]
    [InlineData(OneOffDestination.QuickQuestions, 0, true, "new-quick")]
    [InlineData(OneOffDestination.LastChat, 0, true, "plain")]
    [InlineData(OneOffDestination.NewChat, 0, false, "plain")]
    public async Task WithoutALastSelectedChatOneOffStillChoosesTheConfiguredDestination(
        OneOffDestination destination, int quickChats, bool oneOff, string expected)
    {
        var f = new Fixture();
        for (var index = 0; index < quickChats; index++) { f.Entries.Add(Fixture.Entry("Quick questions")); }
        f.Matcher.Propose = snapshot => new(snapshot.Revision, SessionRouteMatch.NoMatch, [], oneOff);
        var review = await f.Service.PrepareAsync("what is 5 miles in km", RequestOrigin.ActivatedVoice, static () => true, Token,
            standingAdvice: static () => true, voiceRouting: new(30, 60, destination));
        review.Recency.Should().Be(RecencyBasis.NotApplied);
        f.RetentionReads.Should().Be(0);
        review.Preselection?.Basis.Should().Be(PreselectionBasis.QuickQuestions);
        (review.Preselection is not null).Should().Be(expected is "quick");
        review.ProposesNew.Should().Be(expected is "new-quick");
        review.NewSessionName.Value.Should().Be(expected is "new-quick" ? "Quick questions" : "what is 5 miles in km");
        if (expected is not "quick") { review.Candidates.Should().BeEmpty(); }
    }

    [Fact]
    public async Task UnavailableAdviceCannotClaimAOneOffClassification()
    {
        var f = new Fixture();
        f.Activity[f.Entries[1].Authority.SessionId] = f.Time.Now.AddMinutes(-45);
        f.Matcher.Propose = snapshot => new(snapshot.Revision, SessionRouteMatch.Unavailable, [], OneOff: true);
        var review = await f.Service.PrepareAsync("original voice", RequestOrigin.ActivatedVoice, static () => true, Token,
            lastSelected: LastSelected(f), standingAdvice: static () => true,
            voiceRouting: new(30, 60, OneOffDestination.QuickQuestions));
        review.InferenceFailed.Should().BeTrue();
        review.OneOffApplied.Should().BeFalse();
        review.Recency.Should().Be(RecencyBasis.IdleKept);
        review.Preselection!.Basis.Should().Be(PreselectionBasis.LastSelected);
    }

    [Fact]
    public async Task TypedAndForegroundRequestsIgnoreVoiceRoutingPreferences()
    {
        var f = new Fixture();
        f.Activity[f.Entries[1].Authority.SessionId] = f.Time.Now.AddDays(-2);
        var typed = await f.Service.PrepareAsync("typed", RequestOrigin.LocalUi, static () => true, Token,
            lastSelected: LastSelected(f), voiceRouting: VoiceRoutingPreferences.Default);
        typed.Recency.Should().Be(RecencyBasis.NotApplied);
        typed.ProposesNew.Should().BeFalse();
        var foreground = await f.Service.PrepareAsync("voice", RequestOrigin.ActivatedVoice, static () => true, Token,
            new ForegroundConversationTarget(f.Entries[1], static () => true), voiceRouting: VoiceRoutingPreferences.Default);
        foreground.Preselection!.Basis.Should().Be(PreselectionBasis.Foreground);
        foreground.Recency.Should().Be(RecencyBasis.NotApplied);
        f.RetentionReads.Should().Be(0);
    }

    private static ForegroundConversationTarget LastSelected(Fixture f)
    {
        var last = new ForegroundConversationTarget(f.Entries[1], static () => true);
        last.ReleaseForeground();
        return last;
    }

    private sealed class WorkspaceOnly(ISessionWorkspaceStore inner) : ISessionWorkspaceStore
    {
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session,
            HostRevision expectedGeneration, long expectedMetadataRevision, CancellationToken cancellationToken) =>
            inner.PreviewDispositionAsync(session, expectedGeneration, expectedMetadataRevision, cancellationToken);
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview,
            Func<bool> canControl, CancellationToken cancellationToken) =>
            inner.DisposeSessionAsync(request, preview, canControl, cancellationToken);
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken cancellationToken) =>
            inner.RecordControlIntentAsync(request, cancellationToken);
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken cancellationToken) =>
            inner.ReadSessionsAsync(after, limit, cancellationToken);
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken cancellationToken) =>
            inner.ReadMetadataPageAsync(after, limit, cancellationToken);
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken) =>
            inner.ReadMetadataAsync(session, cancellationToken);
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task,
            CancellationToken cancellationToken) => inner.ReadTaskAsync(session, task, cancellationToken);
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest control, HostTaskCancellationTarget target,
            Func<bool> canControl, CancellationToken cancellationToken) =>
            inner.CancelWaitingTaskAsync(control, target, canControl, cancellationToken);
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name,
            Func<bool> canControl, CancellationToken cancellationToken) =>
            inner.CreateNamedSessionAsync(request, name, canControl, cancellationToken);
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision expectedGeneration,
            long expectedMetadataRevision, SessionName name, Func<bool> canControl, CancellationToken cancellationToken) =>
            inner.RenameSessionAsync(request, expectedGeneration, expectedMetadataRevision, name, canControl, cancellationToken);
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after,
            int limit, CancellationToken cancellationToken) => inner.ReadQuestionPageAsync(session, after, limit, cancellationToken);
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after,
            int limit, CancellationToken cancellationToken) => inner.ReadTaskPageAsync(session, after, limit, cancellationToken);
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision expectedGeneration,
            bool active, Func<bool> canControl, CancellationToken cancellationToken) =>
            inner.ChangeIdleLifecycleAsync(request, expectedGeneration, active, canControl, cancellationToken);
    }
}
