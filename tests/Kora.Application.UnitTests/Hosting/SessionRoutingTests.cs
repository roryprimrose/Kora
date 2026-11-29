using System.Collections.Immutable;
using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Hosting.SessionRouting;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Conversation.SessionRouting;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Hosting;

[Collection("Host tracing")]
public sealed partial class SessionRoutingTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    public SessionRoutingTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Theory]
    [InlineData("clear")]
    [InlineData("ambiguous")]
    [InlineData("none")]
    [InlineData("unavailable")]
    [InlineData("failed")]
    [InlineData("malformed")]
    [InlineData("off")]
    public async Task NonforegroundVoicePrefersLastSelectedButCanInferAnotherActiveChatWithoutSubmission(string mode)
    {
        var f = new Fixture();
        f.BeforeAdviceDecision = (_, _) => throw new InvalidOperationException("Voice must use standing consent only.");
        var last = new ForegroundConversationTarget(f.Entries[1], static () => true);
        last.ReleaseForeground();
        f.Matcher.Failure = mode is "failed";
        f.Matcher.Propose = snapshot => mode switch
        {
            "ambiguous" => new(snapshot.Revision, SessionRouteMatch.Ambiguous, [.. snapshot.Descriptors.Select(item => item.Candidate)]),
            "none" => new(snapshot.Revision, SessionRouteMatch.NoMatch, []),
            "unavailable" => new(snapshot.Revision, SessionRouteMatch.Unavailable, []),
            "malformed" => new(snapshot.Revision + 1, SessionRouteMatch.Clear, []),
            _ => new(snapshot.Revision, SessionRouteMatch.Clear, [snapshot.Descriptors[0].Candidate]),
        };
        var review = await f.Service.PrepareAsync("original voice", RequestOrigin.ActivatedVoice,
            static () => true, Token, lastSelected: last, standingAdvice: mode is "off" ? null : static () => true);
        review.Preselection!.Basis.Should().Be(mode is "clear" ? SessionRoutingReview.PreselectionBasis.Inferred
            : SessionRoutingReview.PreselectionBasis.LastSelected);
        review.Preselection.Destination.Entry.Should().Be(f.Entries[mode is "clear" ? 0 : 1]);
        review.Candidates.Should().Equal(review.Preselection.Destination);
        review.InferenceFailed.Should().Be(mode is "failed" or "malformed");
        if (mode is "off") { f.Matcher.Snapshot.Should().BeNull(); }
        else { f.Matcher.Preferred!.Entry.Should().Be(f.Entries[1]); }
        await f.Service.Invoking(service => service.SubmitAsync(new(review, review.Preselection.Destination.Entry), Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Messages.Should().BeEmpty();
        var acknowledged = await f.Service.SelectAsync(review, f.Entries[1].Authority.SessionId, Token);
        (await f.Service.SubmitAsync(acknowledged, Token)).Target.Should().Be(f.Entries[1]);
        f.Messages.Should().ContainSingle();
    }

    [Theory]
    [InlineData("none")]
    [InlineData("retired")]
    [InlineData("outside")]
    [InlineData("typed")]
    public async Task MissingUnpresentedOrRetiredLastSelectedIsNotUsedAsAProposal(string mode)
    {
        var f = new Fixture { AllowAdvice = false };
        var last = mode is "none" ? null : new ForegroundConversationTarget(
            mode is "outside" ? Fixture.Entry("Unpresented") : f.Entries[0], static () => true);
        if (mode is "retired") { last!.Retire(); }
        var review = await f.Service.PrepareAsync("original", mode is "typed" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice,
            static () => true, Token, lastSelected: last);
        review.Preselection.Should().BeNull();
        f.Matcher.Snapshot.Should().BeNull();
        f.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("preference")]
    [InlineData("target")]
    [InlineData("inventory")]
    [InlineData("cancel")]
    public async Task StandingConsentAndLastSelectionAreRevalidatedAcrossInference(string change)
    {
        var f = new Fixture();
        var consent = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var last = new ForegroundConversationTarget(f.Entries[1], static () => true);
        f.Matcher.Wait = () =>
        {
            if (change is "preference") { consent = false; }
            if (change is "target") { last.Retire(); }
            if (change is "inventory") { f.Entries.RemoveAt(0); }
            if (change is "cancel") { cancellation.Cancel(); }
            return Task.CompletedTask;
        };
        await f.Service.Invoking(service => service.PrepareAsync("original", RequestOrigin.ActivatedVoice,
            static () => true, cancellation.Token, lastSelected: last, standingAdvice: () => consent))
            .Should().ThrowAsync<Exception>();
        f.Messages.Should().BeEmpty();
        f.Creates.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceReviewSurvivesForegroundReleaseButNotResourceRetirement(bool acknowledged)
    {
        var f = new Fixture();
        var eligible = true;
        var foreground = new ForegroundConversationTarget(f.Entries[0], () => eligible);
        var review = await f.Service.PrepareAsync("original held voice", RequestOrigin.ActivatedVoice,
            static () => true, Token, foreground);
        foreground.ReleaseForeground();
        foreground.IsCurrent.Should().BeFalse();
        foreground.IsResourceCurrent.Should().BeTrue();
        f.Service.IsCurrent(review).Should().BeTrue();
        var selection = await f.Service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token);
        if (acknowledged)
        {
            eligible = false;
            foreground.IsResourceCurrent.Should().BeFalse();
            f.Service.IsCurrent(review).Should().BeFalse();
            await f.Service.Invoking(service => service.SubmitAsync(selection, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            f.Messages.Should().BeEmpty();
        }
        else
        {
            var receipt = await f.Service.SubmitAsync(selection, Token);
            receipt.Submission.Message.Body.Should().Be("original held voice");
            f.Messages.Should().ContainSingle();
        }
    }

    [Theory]
    [InlineData("foreground")]
    [InlineData("other")]
    [InlineData("new")]
    public async Task ForegroundVoiceProposalSkipsAdviceButRequiresExactAcknowledgment(string destination)
    {
        var f = new Fixture();
        f.BeforeAdviceDecision = (_, _) => throw new InvalidOperationException("Advice must not run.");
        f.Matcher.Propose = _ => throw new InvalidOperationException("Matching must not run.");
        var foreground = new ForegroundConversationTarget(f.Entries[1], static () => true);
        var review = await f.Service.PrepareAsync("original voice body", RequestOrigin.ActivatedVoice,
            static () => true, Token, foreground);
        review.Preselection!.Basis.Should().Be(SessionRoutingReview.PreselectionBasis.Foreground);
        review.Preselection.Destination.Entry.Should().Be(f.Entries[1]);
        review.Candidates.Should().Equal(review.Preselection.Destination);
        f.Service.IsCurrent(review).Should().BeTrue();
        f.Messages.Should().BeEmpty();
        await f.Service.Invoking(service => service.SubmitAsync(new(review, f.Entries[1]), Token))
            .Should().ThrowAsync<InvalidOperationException>();
        var selection = await f.Service.SelectAsync(review,
            destination is "new" ? null : f.Entries[destination is "foreground" ? 1 : 0].Authority.SessionId, Token);
        f.Messages.Should().BeEmpty();
        var receipt = await f.Service.SubmitAsync(selection, Token);
        receipt.Submission.Message.Body.Should().Be("original voice body");
        receipt.Submission.Message.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        receipt.Target.Should().Be(selection.Target);
        f.Messages.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ForegroundRetirementInvalidatesReviewBeforeAcknowledgmentOrSubmission(bool acknowledged)
    {
        var f = new Fixture();
        var foreground = new ForegroundConversationTarget(f.Entries[0], static () => true);
        var review = await f.Service.PrepareAsync("held voice", RequestOrigin.ActivatedVoice,
            static () => true, Token, foreground);
        var selection = acknowledged ? await f.Service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token) : null;
        foreground.Retire();
        f.Service.IsCurrent(review).Should().BeFalse();
        await f.Service.Invoking(service => service.SelectAsync(review, f.Entries[1].Authority.SessionId, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        if (selection is not null)
        {
            await f.Service.Invoking(service => service.SubmitAsync(selection, Token))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        f.Messages.Should().BeEmpty();
        f.Creates.Should().Be(0);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, false)]
    [InlineData(RequestOrigin.ActivatedVoice, false)]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    public async Task NonVoiceOrUnpresentedForegroundKeepsAdviceFlow(RequestOrigin origin, bool unpresented)
    {
        var f = new Fixture();
        var calls = 0;
        f.BeforeAdviceDecision = (_, _) => calls++;
        var foreground = new ForegroundConversationTarget(unpresented ? Fixture.Entry("Outside page") : f.Entries[0], static () => true);
        var review = await f.Service.PrepareAsync("ordinary request", origin, static () => true, Token,
            origin == RequestOrigin.ActivatedVoice && !unpresented ? null : foreground);
        calls.Should().Be(origin == RequestOrigin.LocalUi ? 1 : 0);
        review.Preselection.Should().BeNull();
        f.Matcher.Body.Should().Be(origin == RequestOrigin.LocalUi ? "ordinary request" : null);
    }

    [Fact]
    public async Task ForegroundVoiceProposalRetainsRoutingControlAdmission()
    {
        var f = new Fixture();
        await using var admission = new SessionRoutingControlAdmission(f, f, new(f));
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time, f.Matcher, admission, f.ReviewAdvice);
        var foreground = new ForegroundConversationTarget(f.Entries[0], static () => true);
        var review = await service.PrepareAsync("voice with control", RequestOrigin.ActivatedVoice,
            static () => true, Token, foreground);
        review.Preselection!.Destination.Entry.Should().Be(f.Entries[0]);
        review.Snapshot.Descriptors.Should().NotContain(item => item.Entry.Authority.SessionId == f.ControlSession!.SessionId);
        foreground.Retire();
        service.IsCurrent(review).Should().BeFalse();
        f.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task StopAndSendChoiceTravelsWithTheReviewAndATerminallyRefusedPromptStopsNothing()
    {
        var f = new Fixture();
        await f.Service.Invoking(service => service.PrepareAsync("request", RequestOrigin.LocalUi, () => f.Source, Token,
            mode: (PromptSubmissionMode)9)).Should().ThrowAsync<ArgumentOutOfRangeException>();
        f.Messages.Should().BeEmpty();
        var review = await f.Service.PrepareAsync("request", RequestOrigin.ActivatedVoice, () => f.Source, Token,
            mode: PromptSubmissionMode.StopAndSend);
        review.SubmissionMode.Should().Be(PromptSubmissionMode.StopAndSend);
        var selected = await f.Service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token);
        var receipt = await f.Service.SubmitAsync(selected, Token);
        receipt.Submission.Message.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        receipt.Stop.Should().Be(ConversationStopOutcome.NotRequested);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task ClearProposalAcknowledgesExactNameAndCorrectionSubmitsOriginalOnlyOnce(RequestOrigin origin)
    {
        var f = new Fixture();
        const string body = "  Original e\u0301🙂\r\nunchanged  ";
        var review = await f.Service.PrepareAsync(body, origin, () => f.Source, Token, standingAdvice: static () => true);
        f.Matcher.Body.Should().Be(body);
        f.Matcher.Snapshot!.Descriptors.Should().HaveCount(2);
        f.Matcher.Snapshot.Descriptors[0].Name.Should().Be("Alpha");
        review.Candidates.Should().ContainSingle().Which.Entry.Should().Be(f.Entries[0]);
        var proposed = await f.Service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token);
        proposed.Acknowledgment.Should().Be("Destination: Alpha.");
        f.Messages.Should().BeEmpty();
        var corrected = await f.Service.SelectAsync(review, f.Entries[1].Authority.SessionId, Token);
        corrected.Acknowledgment.Should().Be("Destination: Beta.");
        await f.Service.Invoking(service => service.SubmitAsync(proposed, Token)).Should().ThrowAsync<InvalidOperationException>();
        var receipt = await f.Service.SubmitAsync(corrected, Token);
        receipt.Target.Should().Be(f.Entries[1]);
        receipt.Submission.Message.Body.Should().Be(body);
        receipt.Submission.Message.Request.Origin.Should().Be(origin);
        receipt.Submission.Message.Request.SessionId.Should().Be(f.Entries[1].Authority.SessionId);
        receipt.Submission.Message.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        f.Messages.Should().ContainSingle();
        f.Admissions.Should().Be(1);
        f.Creates.Should().Be(0);
        await f.Service.Invoking(service => service.SubmitAsync(corrected, Token)).Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExactBoundedRegistryCursorIsPartOfProposalRevalidation(bool before, bool after)
    {
        var f = new Fixture { Next = before ? Guid.NewGuid() : null };
        var original = f.Next;
        f.Matcher.Propose = snapshot =>
        {
            f.Next = after ? before ? original : Guid.NewGuid() : null;
            return new(snapshot.Revision, SessionRouteMatch.Clear, [snapshot.Descriptors[0].Candidate]);
        };
        var operation = f.Service.PrepareAsync("request", RequestOrigin.LocalUi, () => true, Token);
        if (before && after) { (await operation).Snapshot.Descriptors.Should().HaveCount(2); }
        else { await this.Invoking(async _ => await operation).Should().ThrowAsync<InvalidOperationException>(); }
        f.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task AChangedNonemptyRegistryCursorCannotReuseThePresentedSnapshot()
    {
        var f = new Fixture { Next = Guid.NewGuid() };
        f.Matcher.Propose = snapshot =>
        {
            f.Next = Guid.NewGuid();
            return new(snapshot.Revision, SessionRouteMatch.Clear, [snapshot.Descriptors[0].Candidate]);
        };
        await f.Service.Invoking(service => service.PrepareAsync("request", RequestOrigin.LocalUi, () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ReentrantRetirementAtFinalTargetReadCannotPublishAnAcknowledgment()
    {
        var f = new Fixture();
        var remaining = 0;
        var review = await f.Service.PrepareAsync("request", RequestOrigin.LocalUi, () =>
        {
            if (--remaining == 0) { f.Service.Retire(); }
            return true;
        }, Token);
        remaining = 3;
        await f.Service.Invoking(service => service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SessionRouteMatch.Ambiguous)]
    [InlineData(SessionRouteMatch.NoMatch)]
    [InlineData(SessionRouteMatch.Unavailable)]
    public async Task AmbiguityAndFallbackOfferNewWithoutImplicitCreationOrGuessing(SessionRouteMatch match)
    {
        var f = new Fixture { Match = match };
        var review = await f.Service.PrepareAsync("new request", RequestOrigin.ActivatedVoice, () => f.Source, Token,
            standingAdvice: static () => true);
        review.Match.Should().Be(match);
        review.Candidates.Should().HaveCount(match == SessionRouteMatch.Ambiguous ? 2 : 0);
        var selected = await f.Service.SelectAsync(review, null, Token);
        selected.Acknowledgment.Should().Contain("New conversation");
        selected.CreationRequest.Should().BeNull();
        f.Creates.Should().Be(0);
        f.Messages.Should().BeEmpty();
        var receipt = await f.Service.SubmitAsync(selected, Token);
        f.Creates.Should().Be(1);
        selected.CreationRequest!.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        receipt.Target.Authority.SessionId.Should().Be(selected.CreationRequest.SessionId);
        receipt.Submission.Message.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        f.Entries.Take(2).Select(entry => entry.Metadata!.Name.Value).Should().Equal("Alpha", "Beta");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NewDestinationIsNamedByTheRoutingEvaluationOrDerivedFromTheOriginalRequest(bool proposed)
    {
        var f = new Fixture();
        f.Matcher.Propose = snapshot => new(snapshot.Revision, SessionRouteMatch.NoMatch, [],
            Name: proposed ? new SessionName("Sydney weather") : null);
        const string body = "  What's the weather in Sydney?\r\nThanks  ";
        var review = await f.Service.PrepareAsync(body, RequestOrigin.LocalUi, () => f.Source, Token);
        var expected = proposed ? "Sydney weather" : "What's the weather in Sydney?";
        review.NewSessionName.Value.Should().Be(expected);
        var selected = await f.Service.SelectAsync(review, null, Token);
        selected.Acknowledgment.Should().Be("Destination: New conversation \"" + expected + "\" (a fresh session).");
        f.Creates.Should().Be(0);
        var receipt = await f.Service.SubmitAsync(selected, Token);
        f.Creates.Should().Be(1);
        receipt.Target.Metadata!.Name.Value.Should().Be(expected);
        receipt.Submission.Message.Body.Should().Be(body);
        f.Entries.Where(entry => entry.Metadata is not null).Select(entry => entry.Metadata!.Name.Value)
            .Should().Equal("Alpha", "Beta", expected);
    }

    [Fact]
    public async Task ExistingDestinationIsNeverRenamedByTheRoutingEvaluationTitle()
    {
        var f = new Fixture();
        f.Matcher.Propose = snapshot => new(snapshot.Revision, SessionRouteMatch.Clear,
            [snapshot.Descriptors[0].Candidate], Name: new SessionName("Replacement title"));
        var review = await f.Service.PrepareAsync("original", RequestOrigin.LocalUi, () => f.Source, Token);
        var selected = await f.Service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token);
        (await f.Service.SubmitAsync(selected, Token)).Target.Should().Be(f.Entries[0]);
        f.Creates.Should().Be(0);
        f.Entries.Select(entry => entry.Metadata!.Name.Value).Should().Equal("Alpha", "Beta");
    }

    [Fact]
    public async Task NewDestinationWithoutPresentableRequestTextKeepsTheHostPlaceholder()
    {
        var f = new Fixture { AllowAdvice = false };
        var review = await f.Service.PrepareAsync("original", RequestOrigin.LocalUi, () => f.Source, Token);
        review.NewSessionName.Value.Should().Be("original");
        new SessionRoutingReview("\u200B", review.Origin, review.Snapshot, review.Match, review.Candidates,
            review.ExpiresAt, review.Continue).NewSessionName.Value.Should().Be("New conversation");
    }

    [Fact]
    public async Task UnqualifiedProductionMatcherAndUnnamedMetadataRemainTruthfullyUnavailable()
    {
        var f = new Fixture();
        f.Entries[0] = f.Entries[0] with { Metadata = null };
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time);
        var review = await service.PrepareAsync("ordinary request", RequestOrigin.LocalUi, () => true, Token);
        review.Match.Should().Be(SessionRouteMatch.Unavailable);
        review.Snapshot.Descriptors[0].Name.Should().Be("Unnamed conversation");
        var correction = await service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token);
        correction.Acknowledgment.Should().Be("Destination: Unnamed conversation.");
        service.Retire();
        await service.Invoking(value => value.SubmitAsync(correction, Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, SessionRouteMatch.Clear)]
    [InlineData(RequestOrigin.ActivatedVoice, SessionRouteMatch.Clear)]
    [InlineData(RequestOrigin.ActivatedVoice, SessionRouteMatch.Unavailable)]
    public async Task RoutingControlDomainIsCreatedBeforeFreezingMetadataAndNeverOfferedAsDestination(
        RequestOrigin origin, SessionRouteMatch match)
    {
        var f = new Fixture { Match = match };
        await using var admission = new SessionRoutingControlAdmission(f, f, new(f));
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time, f.Matcher, admission, f.ReviewAdvice);
        var review = await service.PrepareAsync("original", origin, static () => true, Token, standingAdvice: static () => true);
        review.Origin.Should().Be(origin);
        review.Snapshot.Descriptors.Should().HaveCount(2);
        review.Snapshot.Descriptors.Should().NotContain(item => item.Entry.Authority.SessionId == f.ControlSession!.SessionId);
        f.Tasks.Values.Should().HaveCount(2);
        f.Tasks.Values.Should().OnlyContain(task => task.IsTerminal && task.Request.Origin == origin);
        f.Tasks.Values.Should().Contain(task => task.State == (match == SessionRouteMatch.Unavailable
            ? HostTaskState.Unavailable : HostTaskState.Succeeded));
        var second = await service.PrepareAsync("second original", origin, static () => true, Token, standingAdvice: static () => true);
        second.Snapshot.Descriptors.Should().HaveCount(2);
        f.Entries.Should().HaveCount(3, "the existing routing domain is reused, not created during each metadata snapshot");
        f.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("generation")]
    [InlineData("input")]
    public async Task RoutingControlFailureCannotPublishAReviewAndRecordsJoinedTerminal(string fault)
    {
        var f = new Fixture();
        await using var admission = new SessionRoutingControlAdmission(f, f, new(f));
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time, f.Matcher, admission, f.ReviewAdvice);
        f.Matcher.Propose = snapshot =>
        {
            if (fault is "cancel") { throw new OperationCanceledException(); }
            if (fault is "generation") { f.ControlSession = f.ControlSession! with { Generation = new(2) }; }
            if (fault is "input") { f.Source = false; }
            return new(snapshot.Revision, SessionRouteMatch.Clear, [snapshot.Descriptors[0].Candidate]);
        };
        await service.Invoking(subject => subject.PrepareAsync("original", RequestOrigin.ActivatedVoice, () => f.Source, Token,
            standingAdvice: static () => true))
            .Should().ThrowAsync<Exception>();
        f.Tasks.Values.Should().OnlyContain(task => task.IsTerminal);
        f.Tasks.Values.Should().Contain(task => task.State == (fault == "cancel" ? HostTaskState.Unknown : HostTaskState.Failed));
        f.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData(Kora.Core.Dependencies.ModelTurnOutcome.Denied, HostTaskState.Denied)]
    [InlineData(Kora.Core.Dependencies.ModelTurnOutcome.DeniedEgress, HostTaskState.Denied)]
    [InlineData(Kora.Core.Dependencies.ModelTurnOutcome.Unknown, HostTaskState.Unknown)]
    [InlineData(Kora.Core.Dependencies.ModelTurnOutcome.TimedOut, HostTaskState.Unknown)]
    [InlineData(Kora.Core.Dependencies.ModelTurnOutcome.AuthenticationRequired, HostTaskState.Unavailable)]
    public async Task RoutingControlRecordsTheActualInferenceFailureNotASuccessfulEmptyMatch(
        ModelTurnOutcome outcome, HostTaskState expected)
    {
        var f = new Fixture();
        await using var admission = new SessionRoutingControlAdmission(f, f, new(f));
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time, f.Matcher, admission, f.ReviewAdvice);
        f.Matcher.Propose = _ => throw new SessionRoutingInferenceException(outcome, ModelTurnReason.ProviderOutcome);
        await service.Invoking(subject => subject.PrepareAsync("original", RequestOrigin.LocalUi, static () => true, Token))
            .Should().ThrowAsync<SessionRoutingInferenceException>();
        f.Tasks.Values.Should().OnlyContain(task => task.IsTerminal);
        f.Tasks.Values.Should().Contain(task => task.State == expected);
        f.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task RoutingCancellationBeforeDispatchRecordsCancelledWithoutOfferingNew()
    {
        var f = new Fixture { CancelDispatch = true };
        await using var admission = new SessionRoutingControlAdmission(f, f, new(f));
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time, f.Matcher, admission, f.ReviewAdvice);
        await service.Invoking(subject => subject.PrepareAsync("original", RequestOrigin.LocalUi, static () => true, Token))
            .Should().ThrowAsync<OperationCanceledException>();
        f.Tasks.Values.Should().OnlyContain(task => task.IsTerminal);
        f.Tasks.Values.Should().Contain(task => task.State == HostTaskState.Cancelled);
        f.Matcher.Snapshot.Should().BeNull();
        f.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task FailedRoutingCancellationReceiptIsAnExplicitFailureNeverACompletedReview()
    {
        var f = new Fixture { FailCancellationReceipt = true };
        await using var admission = new SessionRoutingControlAdmission(f, f, new(f));
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time, f.Matcher, admission, f.ReviewAdvice);
        f.Matcher.Propose = _ => throw new OperationCanceledException();
        await service.Invoking(subject => subject.PrepareAsync("original", RequestOrigin.LocalUi, static () => true, Token))
            .Should().ThrowAsync<IOException>();
        f.Tasks.Values.Should().Contain(task => task.State == HostTaskState.DispatchRecorded,
            "an unconfirmed terminal commit cannot manufacture completion or release its durable hold");
        f.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task RoutingCapturesTheOriginalAmbientVoiceChannelAndCausalLinkBeforeAwaitingStorage()
    {
        var f = new Fixture();
        await using var admission = new SessionRoutingControlAdmission(f, f, new(f));
        using var original = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        f.Matcher.Propose = snapshot =>
        {
            var current = HostActivity.RequireCurrent();
            current.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            current.Activity!.Parent!.Links.Should().ContainSingle()
                .Which.Context.Should().Be(original.Activity!.Context);
            return new(snapshot.Revision, SessionRouteMatch.Clear, [snapshot.Descriptors[0].Candidate]);
        };
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time, f.Matcher, admission, f.ReviewAdvice);
        var review = await service.PrepareAsync("original", RequestOrigin.ActivatedVoice, static () => true, Token);
        review.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        f.Tasks.Values.Should().OnlyContain(task => task.Request.Origin == RequestOrigin.ActivatedVoice && task.IsTerminal);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("foreign")]
    [InlineData("evidence")]
    [InlineData("duplicate")]
    [InlineData("clear-empty")]
    [InlineData("ambiguous-single")]
    [InlineData("unavailable-candidate")]
    [InlineData("default")]
    [InlineData("enum")]
    [InlineData("too-many")]
    [InlineData("no-match-candidate")]
    public async Task InvalidMatcherOutputFailsClosedWithoutFreshFallback(string fault)
    {
        var f = new Fixture();
        f.Matcher.Propose = snapshot =>
        {
            var candidate = snapshot.Descriptors[0].Candidate;
            return fault switch
            {
                "revision" => new(snapshot.Revision - 1, SessionRouteMatch.Clear, [candidate]),
                "foreign" => new(snapshot.Revision, SessionRouteMatch.Clear, [candidate with { SessionId = new(Guid.NewGuid()) }]),
                "evidence" => new(snapshot.Revision, SessionRouteMatch.Clear, [candidate with { EvidenceId = Guid.NewGuid() }]),
                "duplicate" => new(snapshot.Revision, SessionRouteMatch.Ambiguous, [candidate, candidate]),
                "clear-empty" => new(snapshot.Revision, SessionRouteMatch.Clear, []),
                "ambiguous-single" => new(snapshot.Revision, SessionRouteMatch.Ambiguous, [candidate]),
                "unavailable-candidate" => new(snapshot.Revision, SessionRouteMatch.Unavailable, [candidate]),
                "default" => new(snapshot.Revision, SessionRouteMatch.Clear, default),
                "too-many" => new(snapshot.Revision, SessionRouteMatch.Ambiguous, [candidate,
                    snapshot.Descriptors[1].Candidate, new(new(Guid.NewGuid()), Guid.NewGuid())]),
                "no-match-candidate" => new(snapshot.Revision, SessionRouteMatch.NoMatch, [candidate]),
                _ => new(snapshot.Revision, (SessionRouteMatch)99, []),
            };
        };
        await f.Service.Invoking(service => service.PrepareAsync("request", RequestOrigin.LocalUi, () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        f.Messages.Should().BeEmpty();
        f.Creates.Should().Be(0);
        f.Admissions.Should().Be(0);
    }

    [Theory]
    [InlineData("inventory")]
    [InlineData("target")]
    [InlineData("expiry")]
    [InlineData("cancel")]
    public async Task SelectionRevalidationCannotAcknowledgeAStaleOrCancelledChoice(string fault)
    {
        var f = new Fixture();
        var review = await f.Service.PrepareAsync("request", RequestOrigin.LocalUi, () => f.Source, Token);
        if (fault is "inventory") { f.Entries.RemoveAt(1); }
        if (fault is "target") { f.BeforeExactRead = () => f.Source = false; }
        if (fault is "expiry") { f.Time.Now = review.ExpiresAt; }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        if (fault is "cancel") { await cancellation.CancelAsync(); }
        await f.Service.Invoking(service => service.SelectAsync(review, f.Entries[0].Authority.SessionId, cancellation.Token))
            .Should().ThrowAsync<Exception>();
        f.Messages.Should().BeEmpty();
        f.Creates.Should().Be(0);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("cancel")]
    [InlineData("foreign")]
    [InlineData("inactive")]
    [InlineData("readback")]
    [InlineData("task")]
    [InlineData("request")]
    [InlineData("state")]
    [InlineData("revision")]
    [InlineData("source")]
    [InlineData("readback-cancel")]
    public async Task UnconfirmedFreshCreationKeepsTheOriginalAttemptAndCannotReplay(string fault)
    {
        var f = new Fixture { Match = SessionRouteMatch.Unavailable, CreationFault = fault };
        var review = await f.Service.PrepareAsync("request", RequestOrigin.ActivatedVoice, () => f.Source, Token);
        var selection = await f.Service.SelectAsync(review, null, Token);
        var failure = await f.Service.Invoking(service => service.SubmitAsync(selection, Token))
            .Should().ThrowAsync<SessionRoutingUnconfirmedException>();
        failure.Which.Creation.Should().Be(selection.CreationRequest);
        failure.Which.Creation.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        f.Messages.Should().BeEmpty();
        await f.Service.Invoking(service => service.SubmitAsync(selection, Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Creates.Should().Be(1);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("cancel")]
    [InlineData("storage")]
    public async Task FinalCanonicalBoundaryCannotCommitAfterOriginalSourceLoss(string fault)
    {
        var f = new Fixture();
        var review = await f.Service.PrepareAsync("request", RequestOrigin.LocalUi, () => f.Source, Token);
        var selection = await f.Service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token);
        f.BeforeExactRead = () =>
        {
            if (fault is "source") { f.Source = false; }
            if (fault is "cancel") { throw new OperationCanceledException(); }
            if (fault is "storage") { throw new IOException("private storage unavailable"); }
        };
        await f.Service.Invoking(service => service.SubmitAsync(selection, Token)).Should().ThrowAsync<Exception>();
        f.Messages.Should().BeEmpty();
        f.Admissions.Should().Be(0);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("control")]
    [InlineData("private")]
    [InlineData("permission")]
    [InlineData("metadata")]
    [InlineData("done")]
    [InlineData("retire")]
    [InlineData("cancel")]
    [InlineData("failure")]
    public async Task MatcherAwaitRevalidatesOriginalAuthorityAndInventoryWithoutFallback(string fault)
    {
        var f = new Fixture();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Matcher.Wait = async () => { entered.SetResult(); await release.Task; };
        var pending = f.Service.PrepareAsync("request", RequestOrigin.LocalUi, () => f.Source, cancellation.Token);
        await entered.Task;
        if (fault is "source") { f.Source = false; }
        if (fault is "control") { f.ControlRevision++; }
        if (fault is "private") { f.CanInspect = false; }
        if (fault is "permission") { f.CanControl = false; }
        if (fault is "metadata") { f.Entries[0] = f.Entries[0] with { Metadata = f.Entries[0].Metadata! with { Revision = new(2) } }; }
        if (fault is "done") { f.Entries[0] = f.Entries[0] with { Authority = f.Entries[0].Authority with { IsActive = false } }; }
        if (fault is "retire") { f.Service.Retire(); }
        if (fault is "cancel") { await cancellation.CancelAsync(); }
        if (fault is "failure") { f.Matcher.Failure = true; }
        release.SetResult();
        await this.Invoking(async _ => await pending).Should().ThrowAsync<Exception>();
        f.Messages.Should().BeEmpty();
        f.Creates.Should().Be(0);
    }

    [Theory]
    [InlineData("expiry")]
    [InlineData("generation")]
    [InlineData("metadata")]
    [InlineData("done")]
    [InlineData("control")]
    [InlineData("source")]
    [InlineData("retire")]
    public async Task DestinationChangesAfterAcknowledgmentCannotSubmitOrCreateFallback(string fault)
    {
        var f = new Fixture();
        var review = await f.Service.PrepareAsync("request", RequestOrigin.LocalUi, () => f.Source, Token);
        var selected = await f.Service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token);
        if (fault is "expiry") { f.Time.Now = review.ExpiresAt; }
        if (fault is "generation") { f.Entries[0] = f.Entries[0] with { Authority = f.Entries[0].Authority with { Generation = new(2) } }; }
        if (fault is "metadata") { f.Entries[0] = f.Entries[0] with { Metadata = f.Entries[0].Metadata! with { Revision = new(2) } }; }
        if (fault is "done") { f.Entries[0] = f.Entries[0] with { Authority = f.Entries[0].Authority with { IsActive = false } }; }
        if (fault is "control") { f.ControlRevision++; }
        if (fault is "source") { f.Source = false; }
        if (fault is "retire") { f.Service.Retire(); }
        await f.Service.Invoking(service => service.SubmitAsync(selected, Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Messages.Should().BeEmpty();
        f.Creates.Should().Be(0);
    }

    [Fact]
    public async Task ArchivedEntriesAreNeverProposedAndUnpresentedCorrectionIsDenied()
    {
        var f = new Fixture();
        f.Entries[1] = f.Entries[1] with { Authority = f.Entries[1].Authority with { IsActive = false } };
        var review = await f.Service.PrepareAsync("request", RequestOrigin.LocalUi, () => true, Token);
        review.Snapshot.Descriptors.Should().ContainSingle();
        await f.Service.Invoking(service => service.SelectAsync(review, f.Entries[1].Authority.SessionId, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task FailedCorrectionCannotLeaveThePreviousDestinationSubmissionArmed()
    {
        var f = new Fixture();
        var review = await f.Service.PrepareAsync("request", RequestOrigin.LocalUi, () => true, Token);
        var previous = await f.Service.SelectAsync(review, f.Entries[0].Authority.SessionId, Token);
        await f.Service.Invoking(service => service.SelectAsync(review, new(Guid.NewGuid()), Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await f.Service.Invoking(service => service.SubmitAsync(previous, Token)).Should().ThrowAsync<InvalidOperationException>();
        f.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("default")]
    [InlineData("oversized")]
    [InlineData("metadata-owner")]
    [InlineData("metadata-revision")]
    [InlineData("empty-id")]
    [InlineData("generation")]
    public async Task MalformedHostInventoryDoesNotBecomeAnEmptyFallback(string fault)
    {
        var f = new Fixture();
        if (fault is "duplicate") { f.Entries.Add(f.Entries[0]); }
        if (fault is "default") { f.DefaultInventory = true; }
        if (fault is "oversized") { for (var i = 0; i < 50; i++) { f.Entries.Add(Fixture.Entry("Extra")); } }
        if (fault is "metadata-owner") { f.Entries[0] = f.Entries[0] with { Metadata = f.Entries[0].Metadata! with { SessionId = new(Guid.NewGuid()) } }; }
        if (fault is "metadata-revision") { f.Entries[0] = f.Entries[0] with { Metadata = f.Entries[0].Metadata! with { Revision = default } }; }
        if (fault is "empty-id") { f.Entries[0] = f.Entries[0] with { Authority = f.Entries[0].Authority with { SessionId = default } }; }
        if (fault is "generation") { f.Entries[0] = f.Entries[0] with { Authority = f.Entries[0].Authority with { Generation = default } }; }
        await f.Service.Invoking(service => service.PrepareAsync("request", RequestOrigin.LocalUi, () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        f.Creates.Should().Be(0);
        f.Matcher.Snapshot.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingOrDeclinedAdviceConsentStillCompletesExactDestinationSubmissionWithoutMatching(bool hasReviewer)
    {
        var f = new Fixture { AllowAdvice = false };
        var service = new SessionRoutingService(f.Workspace, f.Conversation, f, f.Time, f.Matcher,
            reviewAdvice: hasReviewer ? f.ReviewAdvice : null);
        const string body = "  Original request\r\nunchanged  ";
        var review = await service.PrepareAsync(body, RequestOrigin.ActivatedVoice, () => f.Source, Token);
        review.Match.Should().Be(SessionRouteMatch.Unavailable);
        f.Matcher.Snapshot.Should().BeNull();
        f.Messages.Should().BeEmpty();
        f.Creates.Should().Be(0);
        var selected = await service.SelectAsync(review, f.Entries[1].Authority.SessionId, Token);
        (await service.SubmitAsync(selected, Token)).Submission.Message.Body.Should().Be(body);
        f.Messages.Should().ContainSingle();
        f.Admissions.Should().Be(1);
        f.Matcher.Snapshot.Should().BeNull();
    }

    [Theory]
    [InlineData("expiry")]
    [InlineData("input")]
    [InlineData("control")]
    [InlineData("metadata")]
    [InlineData("deleted")]
    [InlineData("generation")]
    [InlineData("cursor")]
    [InlineData("cancel")]
    public async Task AdviceConsentCannotDiscloseAfterOriginalSnapshotOrAuthorityChanges(string change)
    {
        var f = new Fixture();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        f.BeforeAdviceDecision = (advice, live) =>
        {
            advice.Body.Should().Be("exact original");
            advice.Origin.Should().Be(RequestOrigin.LocalUi);
            advice.Snapshot.Descriptors.Select(item => item.Entry).Should().Equal(f.Entries);
            live().Should().BeTrue();
            f.Matcher.Snapshot.Should().BeNull();
            f.Admissions.Should().Be(0);
            f.Messages.Should().BeEmpty();
            if (change is "expiry") { f.Time.Now = advice.ExpiresAt; }
            if (change is "input") { f.Source = false; }
            if (change is "control") { f.ControlRevision++; }
            if (change is "metadata") { f.Entries[0] = f.Entries[0] with { Metadata = f.Entries[0].Metadata! with { Revision = new(2) } }; }
            if (change is "deleted") { f.Entries.RemoveAt(0); }
            if (change is "generation") { f.Entries[0] = f.Entries[0] with { Authority = f.Entries[0].Authority with { Generation = new(2) } }; }
            if (change is "cursor") { f.Next = Guid.NewGuid(); }
            if (change is "cancel") { cancellation.Cancel(); }
        };
        await f.Service.Invoking(service => service.PrepareAsync("exact original", RequestOrigin.LocalUi,
            () => f.Source, cancellation.Token)).Should().ThrowAsync<Exception>();
        f.Matcher.Snapshot.Should().BeNull();
        f.Messages.Should().BeEmpty();
        f.Admissions.Should().Be(0);
        f.Creates.Should().Be(0);
    }

    [Fact]
    public async Task LateAdviceAfterDisclosureExpiryCannotPublishADestinationReview()
    {
        var f = new Fixture();
        f.Matcher.Wait = () => { f.Time.Now = f.Time.Now.AddSeconds(60); return Task.CompletedTask; };
        await f.Service.Invoking(service => service.PrepareAsync("original", RequestOrigin.LocalUi, () => f.Source, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Messages.Should().BeEmpty();
        f.Admissions.Should().Be(0);
    }

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Matcher : ISessionRelatednessMatcher
    {
        internal string? Body { get; private set; }
        internal SessionRouteSnapshot? Snapshot { get; private set; }
        internal Func<SessionRouteSnapshot, SessionRouteProposal> Propose { get; set; } =
            snapshot => new(snapshot.Revision, SessionRouteMatch.Clear, [snapshot.Descriptors[0].Candidate]);
        internal Func<Task>? Wait { get; set; }
        internal bool Failure { get; set; }
        internal SessionRouteDescriptor? Preferred { get; private set; }
        public async Task<SessionRouteProposal> MatchAsync(string request, SessionRouteSnapshot snapshot, Func<bool> admitted, CancellationToken token,
            SessionRouteDescriptor? preferred = null)
        {
            Preferred = preferred;
            Body = request; Snapshot = snapshot;
            if (Wait is { } wait) { await wait(); }
            if (Failure) { throw new IOException("Inference failed, not unavailable."); }
            return Propose(snapshot);
        }
    }

    private sealed class Fixture : ISessionWorkspaceStore, ISessionConversationStore, IHostTaskStore, IModelTurnAdmission,
        ISessionWorkspaceAccess, ISessionRoutingControlStore, ISessionRetentionControlStore
    {
        internal List<SessionWorkspaceEntry> Entries { get; } = [Entry("Alpha"), Entry("Beta")];
        internal Dictionary<HostId<TaskIdentity>, HostTaskRecord> Tasks { get; } = [];
        internal List<ConversationMessage> Messages { get; } = [];
        internal Matcher Matcher { get; } = new();
        internal Clock Time { get; } = new();
        internal SessionWorkspaceService Workspace { get; }
        internal SessionConversationService Conversation { get; }
        internal SessionRoutingService Service { get; }
        internal bool Source { get; set; } = true;
        internal bool DefaultInventory { get; set; }
        internal Action? BeforeExactRead { get; set; }
        internal string? CreationFault { get; set; }
        internal Guid? Next { get; set; }
        internal int Creates { get; private set; }
        internal int Admissions { get; private set; }
        internal WorkSessionAuthorization? ControlSession { get; set; }
        internal bool CancelDispatch { get; set; }
        internal bool FailCancellationReceipt { get; set; }
        internal bool AllowAdvice { get; set; } = true;
        internal Action<SessionRoutingAdvice, Func<bool>>? BeforeAdviceDecision { get; set; }
        public bool CanInspect { get; set; } = true;
        public bool CanControl { get; set; } = true;
        public long ControlRevision { get; set; } = 1;
        public bool IsQuiescent => true;
        internal SessionRouteMatch Match
        {
            set => Matcher.Propose = snapshot => new(snapshot.Revision, value,
                value == SessionRouteMatch.Clear ? [snapshot.Descriptors[0].Candidate]
                    : value == SessionRouteMatch.Ambiguous ? [.. snapshot.Descriptors.Select(item => item.Candidate)] : []);
        }

        internal Fixture(bool retention = true)
        {
            Workspace = new(retention ? this : new WorkspaceOnly(this), new(this), this, NullLogger<SessionWorkspaceService>.Instance);
            Conversation = new(this, this, Workspace, this, this, Time, NullLogger<SessionConversationService>.Instance);
            Service = new(Workspace, Conversation, this, Time, Matcher, reviewAdvice: ReviewAdvice);
        }
        internal Dictionary<HostId<SessionIdentity>, DateTimeOffset> Activity { get; } = [];
        internal string? RetentionFault { get; set; }
        internal int RetentionReads { get; private set; }
        public ValueTask<long> ValidatePassiveInspectionAsync(CancellationToken token) => ValueTask.FromResult(1L);
        public ValueTask<SessionRetentionObservation> ReadRetentionObservationAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            RetentionReads++;
            if (RetentionFault is "io") { throw new IOException("Retention read failed."); }
            if (RetentionFault is "invalid") { throw new InvalidDataException("Retention row is malformed."); }
            var activity = Activity.TryGetValue(session, out var value) ? value : Time.Now;
            var state = new SessionRetentionState(session, activity, activity.AddDays(1), activity.AddDays(30), false, RetentionFault is "purged");
            return ValueTask.FromResult(new SessionRetentionObservation(state, new(RetentionFault is "generation" ? 2 : 1), 0, false)
            { Removed = RetentionFault is "removed" });
        }
        public ValueTask<SessionRetentionObservation> SetRetentionHoldAsync(HostRequest request, SessionRetentionObservation expected,
            bool perpetual, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        internal Task<bool> ReviewAdvice(SessionRoutingAdvice advice, Func<bool> admitted, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            BeforeAdviceDecision?.Invoke(advice, admitted);
            return Task.FromResult(AllowAdvice);
        }
        internal static SessionWorkspaceEntry Entry(string name)
        {
            var id = new HostId<SessionIdentity>(Guid.NewGuid());
            return new(new(id, new(1), true), new(id, new(1), new(name)));
        }
        public ValueTask<WorkSessionAuthorization> CreateRoutingControlSessionAsync(HostRequest request, Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            ControlSession = new(request.SessionId, new(1), true);
            Entries.Add(new(ControlSession, null));
            return ValueTask.FromResult(ControlSession);
        }
        public ValueTask<T> WithRoutingControlSessionAsync<T>(HostRequest request, HostRevision generation, Func<T> operation, CancellationToken token)
        {
            if (ControlSession?.SessionId != request.SessionId || ControlSession.Generation != generation)
            { throw new InvalidOperationException("Stale routing control session."); }
            return ValueTask.FromResult(operation());
        }
        public ValueTask<HostTaskRecord> AdmitLocalContextDispatchAsync(HostRequest request, HostRevision generation,
            Func<bool> eligible, CancellationToken token)
        {
            eligible().Should().BeTrue();
            if (CancelDispatch) { throw new OperationCanceledException(); }
            var dispatched = Tasks[request.TaskId].Next(HostTaskState.DispatchRecorded);
            Tasks[request.TaskId] = dispatched;
            return ValueTask.FromResult(dispatched);
        }
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken token)
        {
            after.Should().BeNull(); limit.Should().Be(50);
            return ValueTask.FromResult(new SessionPage<SessionWorkspaceEntry>(DefaultInventory ? default : [.. Entries], Next));
        }
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            BeforeExactRead?.Invoke();
            if (Creates > 0 && CreationFault is "readback-cancel") { throw new OperationCanceledException(); }
            var entry = Entries.Single(item => item.Authority.SessionId == session);
            if (Creates > 0 && CreationFault is "readback") { entry = entry with { Metadata = entry.Metadata! with { Revision = new(2) } }; }
            return ValueTask.FromResult(entry);
        }
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken token)
        {
            var task = new HostTaskRecord(request, new(1), HostTaskState.IntentRecorded);
            Tasks.Add(request.TaskId, task);
            return ValueTask.FromResult(task);
        }
        public ValueTask CommitAsync(HostTaskRecord record, long revision, CancellationToken token)
        {
            if (FailCancellationReceipt && record.State is HostTaskState.Unknown or HostTaskState.Cancelled)
            { throw new IOException("Cancellation receipt is unavailable."); }
            Tasks[record.Request.TaskId] = record;
            return ValueTask.CompletedTask;
        }
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name, Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            Creates++;
            if (CreationFault is "create") { throw new IOException("creation outcome unavailable"); }
            if (CreationFault is "cancel") { throw new OperationCanceledException(); }
            var entry = new SessionWorkspaceEntry(new(request.SessionId, new(1), true), new(request.SessionId, new(1), name));
            Entries.Add(entry);
            if (CreationFault is "source") { Source = false; }
            return ValueTask.FromResult(CreationFault switch
            {
                "foreign" => entry with { Authority = entry.Authority with { SessionId = new(Guid.NewGuid()) } },
                "inactive" => entry with { Authority = entry.Authority with { IsActive = false } },
                _ => entry,
            });
        }
        public ValueTask<ConversationSubmissionReceipt> RetainConversationMessageAsync(HostRequest request, HostRevision generation,
            long revision, string body, Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            var message = new ConversationMessage(request, generation, Messages.Count + 1, 1, Time.Now, body, null, null);
            Messages.Add(message);
            var task = new HostTaskRecord(request, new(1), HostTaskState.IntentRecorded);
            Tasks.Add(request.TaskId, task);
            return ValueTask.FromResult(new ConversationSubmissionReceipt(message, task));
        }
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context, ModelHandoffReview? review, CancellationToken token)
        { Admissions++; return Task.FromResult(new ModelTurnAdmission(new(ModelTurnOutcome.Unavailable, ModelTurnReason.UnregisteredModel))); }
        public ValueTask<ConversationSubmissionReceipt> CompleteConversationSubmissionAsync(HostRequest request, ModelTurnOutcome outcome,
            ModelTurnReason reason, Func<bool> admitted, CancellationToken token)
        {
            admitted().Should().BeTrue();
            var index = Messages.FindIndex(message => message.Request == request);
            var message = Messages[index] with { Revision = 2, Outcome = outcome, Reason = reason };
            Messages[index] = message;
            var task = Tasks[request.TaskId].Next(message.ExpectedTaskState);
            Tasks[request.TaskId] = task;
            return ValueTask.FromResult(new ConversationSubmissionReceipt(message, task));
        }
        public ValueTask<HostTaskRecord?> ReadTaskAsync(HostId<TaskIdentity> task, CancellationToken token) =>
            ValueTask.FromResult(Tasks.GetValueOrDefault(task));
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken token)
        {
            if (!Tasks.TryGetValue(task, out var record) || Creates > 0 && CreationFault is "task") { return ValueTask.FromResult<HostTaskObservation?>(null); }
            if (Creates > 0)
            {
                record = CreationFault switch
                {
                    "request" => new(HostRequest.Create(RequestOrigin.ActivatedVoice), record.Revision, record.State),
                    "state" => new(record.Request, record.Revision, HostTaskState.Denied),
                    "revision" => new(record.Request, new(3), record.State),
                    _ => record,
                };
            }
            return ValueTask.FromResult<HostTaskObservation?>(new(record, new(1), "host", true, null));
        }
        public ValueTask<ConversationMessage> ReadConversationMessageAsync(HostId<SessionIdentity> session, HostId<RequestIdentity> request, CancellationToken token) =>
            ValueTask.FromResult(Messages.Single(message => message.Request.SessionId == session && message.Request.RequestId == request));
        public ValueTask<IReadOnlyList<HostTaskRecord>> ReadIncompleteAsync(int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session, HostRevision generation, long revision, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest request, HostTaskCancellationTarget target, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision generation, long revision, SessionName name, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<Kora.Core.Interaction.HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision generation, bool active, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord> RecordConversationCredentialRejectionAsync(HostRequest request, HostRevision generation, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationDraftSnapshot> ReadConversationDraftAsync(HostId<SessionIdentity> session, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationDraftSnapshot> CommitConversationDraftAsync(HostRequest request, ConversationDraftSnapshot expected, string? body, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<ConversationPage> ReadConversationPageAsync(HostId<SessionIdentity> session, ConversationCursor? cursor, int limit, CancellationToken token) => throw new NotSupportedException();
    }
}
