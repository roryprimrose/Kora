using AwesomeAssertions;

using Kora.Application.UnitTests.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Network.ExternalBrowser;

namespace Kora.Application.UnitTests.Network;

public sealed partial class ExternalBrowserTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Report_voice_review_never_speaks_payload_and_confirms_the_exact_complete_url_once(bool existing)
    {
        var report = GitHubExceptionReportTests.Create();
        var destination = existing ? ExternalBrowserDestination.Validate("https://github.com/roryprimrose/Kora/issues/12")!
            : report.NewIssueDestination([]);
        var launch = new Launcher();
        var audit = new Audit();
        var workflow = Create(launch, audit: audit);
        Kora.Application.Network.ExternalBrowser.ExternalBrowserReview review;
        using (var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request))
        {
            review = workflow.PrepareIssue(destination, static () => true);
            if (existing) { review.VoiceReadback.Should().Contain(destination.ExactAddress); }
            else { review.VoiceReadback.Should().Contain("prefilled with this exception report"); }
            review.VoiceReadback.Should().NotContain(report.Signature.ExceptionType).And.NotContain(report.Signature.StackTrace)
                .And.NotContain(report.Signature.Fingerprint).And.NotContain("title=").And.NotContain("body=");
            launch.Calls.Should().Be(0);
            workflow.CompleteVoiceReadback(review);
            (await workflow.ConfirmAsync(review.Id, static () => true, Token)).Should().Be(ExternalBrowserLaunchOutcome.Denied);
            review = workflow.PrepareIssue(destination, static () => true);
            workflow.CompleteVoiceReadback(review);
        }
        using var confirm = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        (await workflow.ConfirmAsync(review.Id, static () => true, Token)).Should().Be(ExternalBrowserLaunchOutcome.Accepted);
        launch.Address.Should().Be(destination.ExactAddress);
        launch.Calls.Should().Be(1);
        audit.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand
            && item.TargetId == "network.external-browser");
    }

    [Fact]
    public void General_browser_review_of_an_issue_url_keeps_its_existing_exact_readback()
    {
        using var root = Root();
        var destination = GitHubExceptionReportTests.Create().NewIssueDestination([]);
        var review = Create(new Launcher()).Prepare(Snapshot(destination.ExactAddress), static () => true);
        review.VoiceReadback.Should().Contain(destination.ExactAddress).And.Contain("confirm external browser");
    }

    [Fact]
    public void Issue_review_replaces_and_retires_both_retrieved_and_final_source_reviews()
    {
        using var root = Root();
        var workflow = Create(new Launcher());
        var destination = ExternalBrowserDestination.Validate("https://github.com/roryprimrose/Kora/issues/new")!;
        var retrieved = workflow.Prepare(Snapshot(), static () => true);
        var issue = workflow.PrepareIssue(destination, static () => true);
        workflow.IsCurrent(retrieved).Should().BeFalse();
        workflow.IsCurrent(issue).Should().BeTrue();
        var (_, source) = FinalSource();
        var request = source.CaptureNavigation(0, FinalLink.Length, FinalAddress);
        var final = workflow.Prepare(request, static () => true);
        workflow.PrepareIssue(destination, static () => true);
        workflow.IsCurrent(final).Should().BeFalse();
        request.IsCurrent.Should().BeFalse();
        request.Destination.Should().BeEmpty();
        FluentActions.Invoking(() => workflow.PrepareIssue(null!, static () => true))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => workflow.PrepareIssue(destination, null!))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task Active_browser_handoff_cannot_be_replaced_by_an_issue_review()
    {
        using var root = Root();
        var launcher = new Launcher { Release = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var workflow = Create(launcher);
        var review = workflow.Prepare(Snapshot(), static () => true);
        var pending = workflow.ConfirmAsync(review.Id, static () => true, Token);
        FluentActions.Invoking(() => workflow.PrepareIssue(
            ExternalBrowserDestination.Validate("https://github.com/roryprimrose/Kora/issues/12")!, static () => true))
            .Should().Throw<InvalidOperationException>();
        launcher.Release.SetResult();
        (await pending).Should().Be(ExternalBrowserLaunchOutcome.Unknown);
        launcher.Calls.Should().Be(1);
    }
}
