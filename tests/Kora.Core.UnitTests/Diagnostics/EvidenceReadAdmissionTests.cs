using AwesomeAssertions;

using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Diagnostics;

public sealed class EvidenceReadAdmissionTests
{
    private static readonly bool[] InvocationStates = [false, true];
    public static IEnumerable<object[]> Channels => Enum.GetValues<RequestOrigin>()
        .SelectMany(origin => Enum.GetValues<EvidenceSource>().SelectMany(source =>
            InvocationStates.Select(invoked => new object[] { origin, source, invoked })));

    [Theory]
    [MemberData(nameof(Channels))]
    public void OriginalChannelPolicyLimitsVoiceToLogsAndAuthorityAuditWithoutInvocations(RequestOrigin origin, EvidenceSource source, bool invoked)
    {
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            origin, invoked ? new HostId<InvocationIdentity>(Guid.NewGuid()) : null);
        var expected = !invoked && (origin == RequestOrigin.LocalUi
            || origin == RequestOrigin.ActivatedVoice && source is EvidenceSource.Log or EvidenceSource.AuthorityAudit);
        EvidenceReadAdmission.IsAllowed(request, source).Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Channels))]
    public void DiagnosticVoiceQueriesRequireAnExactSessionAndLogRecord(RequestOrigin origin, EvidenceSource source, bool invoked)
    {
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            origin, invoked ? new HostId<InvocationIdentity>(Guid.NewGuid()) : null);
        var allowed = EvidenceReadAdmission.IsAllowed(request, source);
        var query = new EvidenceQuery { Source = source };
        var scoped = query with { SessionId = request.SessionId };
        EvidenceReadAdmission.IsAllowed(request, query).Should().Be(allowed
            && (origin != RequestOrigin.ActivatedVoice || source != EvidenceSource.Log));
        EvidenceReadAdmission.IsAllowed(request, scoped).Should().Be(allowed);
        EvidenceReadAdmission.IsAllowed(request, scoped with { Record = new(EvidenceSource.Log, new(Guid.NewGuid())) })
            .Should().Be(allowed);
        EvidenceReadAdmission.IsAllowed(request, scoped with { Record = new(EvidenceSource.Audit, new(Guid.NewGuid())) })
            .Should().Be(allowed && (origin != RequestOrigin.ActivatedVoice || source != EvidenceSource.Log));
    }

    [Fact]
    public void Application_scope_is_not_implicit_voice_authority()
    {
        var query = new EvidenceQuery { ApplicationOnly = true, Source = EvidenceSource.AuthorityAudit };
        EvidenceReadAdmission.IsAllowed(HostRequest.Create(RequestOrigin.ActivatedVoice), query).Should().BeFalse();
        EvidenceReadAdmission.IsAllowed(HostRequest.Create(RequestOrigin.LocalUi), query).Should().BeTrue();
    }

    [Fact]
    public void MissingQueryCannotEstablishBoundedAdmission() =>
        FluentActions.Invoking(() => EvidenceReadAdmission.IsAllowed(HostRequest.Create(RequestOrigin.ActivatedVoice), (EvidenceQuery)null!))
            .Should().Throw<ArgumentNullException>();

    [Fact]
    public void MissingRequestCannotEstablishOriginalUserAuthority() =>
        FluentActions.Invoking(() => EvidenceReadAdmission.IsAllowed(null!, EvidenceSource.AuthorityAudit))
            .Should().Throw<ArgumentNullException>();
}
