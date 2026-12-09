using System.Diagnostics;

using AwesomeAssertions;

using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Hosting;

[Collection("Host tracing")]
public sealed class DecisionAnswerTests
{
    [Theory]
    [InlineData(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice)]
    [InlineData(RequestOrigin.ActivatedVoice, RequestOrigin.LocalUi)]
    public void CaptureHostKeepsReviewOriginAndAnswerCauseWithoutASession(RequestOrigin reviewOrigin, RequestOrigin channel)
    {
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(HostRequest.Create(channel), HostActivityLayer.Core, HostOperation.Request);
        var id = Guid.NewGuid();
        var answer = DecisionAnswer.CaptureHost(id, 3, reviewOrigin, true);
        answer.SessionScope.Should().BeNull();
        FluentActions.Invoking(() => { _ = answer.SessionId; }).Should().Throw<InvalidOperationException>();
        answer.DecisionId.Should().Be(id);
        answer.DecisionRevision.Should().Be(3);
        answer.ReviewOrigin.Should().Be(reviewOrigin);
        answer.AnswerChannel.Should().Be(channel);
        answer.Causes.Should().ContainSingle().Which.Context.Should().Be(host.Activity!.Context);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("revision")]
    [InlineData("origin")]
    [InlineData("missing-origin")]
    [InlineData("host")]
    [InlineData("invocation")]
    public void CaptureHostRejectsInvalidBindingAndNonUserCallers(string boundary)
    {
        using var listener = Listen();
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            boundary is "host" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi,
            boundary is "invocation" ? new(Guid.NewGuid()) : null);
        using var host = HostActivity.BeginRoot(request, HostActivityLayer.Core, HostOperation.Request);
        var capture = () => DecisionAnswer.CaptureHost(boundary is "id" ? Guid.Empty : Guid.NewGuid(),
            boundary is "revision" ? -1 : 0,
            boundary is "missing-origin" ? null : boundary is "origin" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi, true);
        if (boundary is "id" or "revision") { capture.Should().Throw<ArgumentException>(); }
        else { capture.Should().Throw<InvalidOperationException>(); }
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice, true)]
    [InlineData(RequestOrigin.ActivatedVoice, RequestOrigin.LocalUi, false)]
    public void CaptureBindsCrossChannelAnswerToTheReviewedSessionAndCause(
        RequestOrigin reviewOrigin, RequestOrigin channel, bool accepted)
    {
        using var listener = Listen();
        var caller = HostRequest.Create(channel);
        var reviewedSession = new HostId<SessionIdentity>(Guid.NewGuid());
        using var host = HostActivity.BeginRoot(caller, HostActivityLayer.Core, HostOperation.Request);
        var id = Guid.NewGuid();
        var answer = DecisionAnswer.Capture(id, reviewedSession, 7, reviewOrigin, accepted);
        answer.DecisionId.Should().Be(id);
        answer.SessionId.Should().Be(reviewedSession).And.NotBe(caller.SessionId);
        answer.DecisionRevision.Should().Be(7);
        answer.ReviewOrigin.Should().Be(reviewOrigin);
        answer.AnswerChannel.Should().Be(channel);
        answer.Accepted.Should().Be(accepted);
        answer.Causes.Should().ContainSingle().Which.Context.Should().Be(host.Activity!.Context);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("session")]
    [InlineData("revision")]
    [InlineData("review-origin")]
    [InlineData("missing-review-origin")]
    [InlineData("answer-channel")]
    [InlineData("invocation")]
    [InlineData("missing-host")]
    public void CaptureRefusesMalformedBindingAndNonUserAuthority(string boundary)
    {
        using var listener = Listen();
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            boundary is "answer-channel" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi,
            boundary is "invocation" ? new(Guid.NewGuid()) : null);
        using var host = boundary is "missing-host" ? null
            : HostActivity.BeginRoot(request, HostActivityLayer.Core, HostOperation.Request);
        var capture = () => DecisionAnswer.Capture(boundary is "id" ? Guid.Empty : Guid.NewGuid(),
            boundary is "session" ? default : request.SessionId, boundary is "revision" ? -1 : 0,
            boundary is "missing-review-origin" ? null
                : boundary is "review-origin" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi, true);
        if (boundary is "id" or "session" or "revision") { capture.Should().Throw<ArgumentException>(); }
        else { capture.Should().Throw<InvalidOperationException>(); }
    }

    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }
}
