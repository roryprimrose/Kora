using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.Presentation;

[Collection("Host tracing")]
public sealed class DiagnosticIssueContextTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public DiagnosticIssueContextTests() => ActivitySource.AddActivityListener(listener);

    public void Dispose() => listener.Dispose();

    [Theory]
    [InlineData("none")]
    [InlineData("live")]
    [InlineData("stopped")]
    [InlineData("host")]
    [InlineData("invocation")]
    public void Scope_is_captured_only_for_a_live_original_local_ui_request(string scope)
    {
        var request = scope switch
        {
            "host" => HostRequest.Create(RequestOrigin.HostSystem),
            "invocation" => new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
                RequestOrigin.LocalUi, new HostId<InvocationIdentity>(Guid.NewGuid())),
            _ => HostRequest.Create(RequestOrigin.LocalUi),
        };
        if (scope is "none")
        {
            DiagnosticIssueContext.Scope.Capture().Should().BeNull();
            return;
        }
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        if (scope is "live")
        {
            DiagnosticIssueContext.Scope.Capture().Should().Be(new DiagnosticIssueContext.Scope(
                request.SessionId, request.RequestId, root.Activity!.TraceId.ToHexString()));
            return;
        }
        if (scope is "stopped") { root.Activity!.Stop(); }

        DiagnosticIssueContext.Scope.Capture().Should().BeNull();
    }

    [Fact]
    public void Issue_text_never_exposes_its_request_or_trace_identities()
    {
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var setup = DiagnosticIssueContext.Scope.Capture()!;
        var issue = new DiagnosticIssueContext(setup, null, preferChoice: true, static () => true);

        issue.ToString().Should().Be(nameof(DiagnosticIssueContext));
        issue.ChoiceQuery.Should().BeNull();
        issue.PreferChoice.Should().BeFalse("a missing choice scope cannot be preferred");
    }

    [Theory]
    [InlineData("current", true)]
    [InlineData("no-issue", true)]
    [InlineData("cancelled", false)]
    [InlineData("source", false)]
    [InlineData("issue", false)]
    public void Navigation_is_current_only_while_its_token_source_and_issue_remain_current(string loss, bool current)
    {
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var issue = loss is "no-issue" ? null
            : new DiagnosticIssueContext(DiagnosticIssueContext.Scope.Capture()!, null, preferChoice: false,
                () => loss is not "issue");
        using var cancellation = new CancellationTokenSource();
        if (loss is "cancelled") { cancellation.Cancel(); }

        var request = new DiagnosticNavigationRequest(issue, () => loss is not "source", offerRecovery: false,
            cancellation.Token);

        request.IsCurrent.Should().Be(current);
    }
}
