using System.Collections.Immutable;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Presentation;

public sealed class SessionRequestTextTests
{
    private const string Body = "What is next?";
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
    private readonly HostId<SessionIdentity> session = new(Guid.NewGuid());

    [Fact]
    public void UnnamedConversationWithRequestOnlyLocalProfileShowsTheChoiceAndSubmitsNothing()
    {
        var profile = new ProviderProfileTuple(ProviderService.Local, new("account"), new(4), new("model-1"), new("high"), new("window"));
        var review = Review() with { LocalRequestProfile = profile };

        var lines = SessionRequestText.Review(review).Split('\n');

        lines.Take(5).Should().Equal(
            $"Conversation: Unnamed conversation | ID: {session.Value:D}",
            "Generation 1 | metadata revision 0",
            "Provider: Local | original channel: LocalUi",
            "This request only: account account, catalogue revision 4, model model-1, reasoning high, context window.",
            "No preferences change and no other provider will be used.");
        lines.Should().NotContain(line => line.StartsWith("New request using message", StringComparison.Ordinal)
            || line.StartsWith("Claude read-only tools", StringComparison.Ordinal));
        lines.Should().Contain(line => line.StartsWith("Nothing submitted yet.", StringComparison.Ordinal));
    }

    [Fact]
    public void FailedRetryReviewNamesTheExactSourceAndRetryProfileOnItsOriginalChannel()
    {
        var request = Request(RequestOrigin.ActivatedVoice);
        var failed = new ConversationMessage(request, new(1), 3, 3, Now, Body, ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderBusy)
        {
            Version = 2,
            Execution = new(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate),
            ExecutionMetadataRevision = 0,
        };
        var source = new FailedRequestRetrySource(failed, new(request, new(3), HostTaskState.Unavailable));
        source.Validate();
        var profile = new ProviderProfileTuple(ProviderService.Local, new("retry"), new(2), new("model-2"), new("low"), new("short"));
        var review = Review() with { FailedSource = source, Origin = request.Origin, RetryProviderProfile = profile };

        var lines = SessionRequestText.Review(review).Split('\n');

        lines.Skip(2).Take(5).Should().Equal(
            "Provider: Local | original channel: ActivatedVoice",
            $"New request using message 3 (Unavailable, ProviderBusy), request {request.RequestId.Value:D}, task {request.TaskId.Value:D}.",
            "This request only: account retry, catalogue revision 2, model model-2, reasoning low, context short.",
            "No preferences change and no other provider will be used.",
            $"Nothing submitted yet. Review expires: {LocalTimeDisplay.Format(review.ExpiresAt)}. Hosted sends still need separate approval.");
    }

    [Fact]
    public void ExpiredOrdinaryReviewWithoutCurrentLocalProfileNamesTheSourceWithoutClaimingAProfile()
    {
        var request = Request(RequestOrigin.LocalUi);
        var expired = new ConversationMessage(request, new(1), 2, 2, Now, Body, ModelTurnOutcome.Denied, ModelTurnReason.ContextExpired)
        { OrdinaryText = true };
        var source = new ExpiredOrdinaryRequestSource(expired, new(request, new(2), HostTaskState.Denied));
        source.Validate();

        var text = SessionRequestText.Review(Review() with { ExpiredSource = source });

        text.Should().Contain("Provider: Default | original channel: LocalUi\n"
            + $"New request using message 2 (Denied, ContextExpired), request {request.RequestId.Value:D}, task {request.TaskId.Value:D}.\n"
            + "Nothing submitted yet.");
        text.Should().NotContain("This request only").And.NotContain("No preferences change");
    }

    [Theory]
    [InlineData(false, "Claude read-only tools: none")]
    [InlineData(true, "Claude read-only tools: application.get_version, readiness.get")]
    public void ClaudeReviewListsOnlyTheExplicitReadOnlyToolsBeforeTheUnsubmittedNotice(bool tools, string expected)
    {
        var named = new SessionWorkspaceEntry(new WorkSessionAuthorization(session, new(2), true),
            new SessionMetadata(session, new(5), new SessionName("Travel plans")));
        var review = Review(named, SessionRequestReview.ProviderChoice.Claude) with
        {
            ClaudeTools = tools ? [ReadOnlyCapabilityCatalog.Version, ReadOnlyCapabilityCatalog.Readiness] : [],
        };

        var lines = SessionRequestText.Review(review).Split('\n');

        lines.Take(4).Should().Equal(
            $"Conversation: Travel plans | ID: {session.Value:D}",
            "Generation 2 | metadata revision 5",
            "Provider: Claude | original channel: LocalUi",
            expected);
        lines[4].Should().StartWith("Nothing submitted yet.");
    }

    [Fact]
    public void SearchShowsPendingStatusAndLabelsOnDeviceAnswers()
    {
        var pendingRequest = Request(RequestOrigin.LocalUi);
        var pending = new ConversationMessage(pendingRequest, new(1), 1, 1, Now, "Still waiting", null, null);
        var answeredRequest = Request(RequestOrigin.LocalUi);
        var execution = new ModelTurnProvenance(new(Guid.NewGuid()), answeredRequest, ModelProviderSelection.OllamaCandidate);
        var answered = new ConversationMessage(answeredRequest, new(1), 2, 3, Now, Body, ModelTurnOutcome.Succeeded, ModelTurnReason.None)
        {
            Version = 2, Execution = execution, ExecutionMetadataRevision = 0,
            AssistantResponse = new ConversationResponse(execution, "Pack light."),
        };
        var hostedRequest = Request(RequestOrigin.LocalUi);
        var hostedExecution = new ModelTurnProvenance(new(Guid.NewGuid()), hostedRequest, ModelProviderSelection.CopilotCandidate);
        var hosted = new ConversationMessage(hostedRequest, new(1), 3, 3, Now, Body, ModelTurnOutcome.Succeeded, ModelTurnReason.None)
        {
            Version = 2, Execution = hostedExecution, ExecutionMetadataRevision = 0,
            AssistantResponse = new ConversationResponse(hostedExecution, "Bring a coat."),
        };
        var failedRequest = Request(RequestOrigin.LocalUi);
        var failed = new ConversationMessage(failedRequest, new(1), 4, 2, Now, "Too late", ModelTurnOutcome.Denied, ModelTurnReason.ContextExpired);
        foreach (var message in new[] { pending, answered, hosted, failed }) { message.Validate(); }
        var page = new ConversationSearchPage(new WorkSessionAuthorization(session, new(1), true), 4, 4, "digest",
            [pending, answered, hosted, failed], 4, null);

        var text = SessionRequestText.Search(page);

        text.Should().Contain($"Request {pendingRequest.RequestId.Value:D} | task {pendingRequest.TaskId.Value:D}\n"
            + "Pending. Check the request in this conversation for updates.\nOriginal message:\nStill waiting\n");
        text.Should().Contain("\nHost: Succeeded\nOriginal message:\n" + Body + "\nAnswer:\n"
            + ConversationResponse.OnDeviceAnswerNotice + "\nPack light.\n");
        text.Should().Contain("\nHost: Succeeded\nOriginal message:\n" + Body + "\nAnswer:\nBring a coat.\n");
        text.Should().EndWith("\nHost: Denied (ContextExpired)\nOriginal message:\nToo late");
        text.Split(ConversationResponse.OnDeviceAnswerNotice).Should().HaveCount(2);
        text.Should().NotContain("Next page:");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PendingReviewNamesOnlyAnActualUnaffectedRunningTaskBeforeTheDecisionCommands(bool running)
    {
        var waiting = Entry(1);
        var current = Request(RequestOrigin.LocalUi);
        var status = running
            ? new ConversationExecutionStatus(
                new ConversationCancellationTarget(Guid.NewGuid(), current, new(1), new(2), Now, Now.AddMinutes(1)),
                ConversationExecutionPhase.Running)
            : null;
        var review = Snapshot([waiting], status);

        var lines = SessionRequestText.PendingReview(review).Split('\n');

        lines[^2..].Should().Equal(
            $"Confirm: session pending confirm {session.Value:D} {review.Id:D}",
            $"Discard: session pending cancel {session.Value:D} {review.Id:D}");
        lines[^3].Should().Be(running
            ? $"Unaffected task {current.TaskId.Value:D}: Running"
            : PendingEntryLine(waiting));
        lines.Should().HaveCount(running ? 7 : 6);
    }

    [Fact]
    public void ConfirmedPendingResultReportsSavedCancellationWithoutTheUnconfirmedWarning()
    {
        var entry = Entry(1);
        var result = new ConversationPendingClearResult(Snapshot([entry], null),
            [new(entry, true, HostTaskState.Cancelled, true, "cancelled-retained")], [], null, false, "reviewed-pending-cancelled");

        SessionRequestText.PendingResult(result).Split('\n').Should().Equal(
            $"Session {session.Value:D}. Running work and saved history were not cleared.",
            $"Request {entry.Request.RequestId.Value:D} | task {entry.Request.TaskId.Value:D}: Cancellation confirmed. Saved state: Cancelled. Cancellation requested.",
            "Currently waiting: 0. Dispatch held: no. This count doesn't resolve unconfirmed requests.");
    }

    [Fact]
    public void UnconfirmedPendingResultWarnsAndReportsEachRequestWithoutClaimingCancellation()
    {
        var first = Entry(1);
        var second = Entry(2);
        var reviewed = Snapshot([first, second], null);
        var result = new ConversationPendingClearResult(reviewed,
            [new(first, false, null, false, "not-requested"), new(second, true, null, false, "unknown-inspect-exact-original")],
            [second], null, true, "partial-or-unconfirmed");

        var lines = SessionRequestText.PendingResult(result).Split('\n');

        lines[..5].Should().Equal(
            $"Session {session.Value:D}. Running work and saved history were not cleared.",
            "I couldn't confirm the whole operation. Check each original request in the conversation before taking more action.",
            $"Request {first.Request.RequestId.Value:D} | task {first.Request.TaskId.Value:D}: Cancellation not confirmed. Cancellation not requested.",
            $"Request {second.Request.RequestId.Value:D} | task {second.Request.TaskId.Value:D}: Cancellation not confirmed. Cancellation requested.",
            "Currently waiting: 1. Dispatch held: yes. This count doesn't resolve unconfirmed requests.");
        lines[5].Should().Be(PendingEntryLine(second));
        lines.Should().HaveCount(6).And.NotContain(line => line.Contains("Saved state", StringComparison.Ordinal));
    }

    private SessionRequestReview Review(SessionWorkspaceEntry? target = null,
        SessionRequestReview.ProviderChoice provider = SessionRequestReview.ProviderChoice.Default) =>
        new(Guid.NewGuid(), target ?? new SessionWorkspaceEntry(new WorkSessionAuthorization(session, new(1), true), null),
            Body, RequestOrigin.LocalUi, Now.AddSeconds(60), provider);

    private HostRequest Request(RequestOrigin origin) => new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), origin);

    private ConversationPendingClearEntry Entry(int position) =>
        new(Request(RequestOrigin.LocalUi), new(1), 1, position, position, Now.AddMinutes(30));

    private static string PendingEntryLine(ConversationPendingClearEntry entry) =>
        $"Position {entry.Position}: message {entry.Sequence}, revision 1 | request {entry.Request.RequestId.Value:D}"
        + $" | task {entry.Request.TaskId.Value:D}, revision 1 | expires {LocalTimeDisplay.Format(entry.ExpiresAt)}";

    private ConversationPendingClearSnapshot Snapshot(ImmutableArray<ConversationPendingClearEntry> entries,
        ConversationExecutionStatus? running) =>
        new(Guid.NewGuid(), session, new(1), 0, 1, RequestOrigin.LocalUi, Now, Now.AddSeconds(60), entries, running);
}
