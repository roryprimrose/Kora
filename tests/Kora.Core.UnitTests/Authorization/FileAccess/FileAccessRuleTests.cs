using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;

using static Kora.Core.UnitTests.Authorization.FileAccess.FileAccessFixture;

namespace Kora.Core.UnitTests.Authorization.FileAccess;

public sealed class FileAccessRuleTests
{
    private readonly HostRequest run = Run();

    [Fact]
    public void ValidRulesOfEveryEffectAndLifetimeRoundTrip()
    {
        foreach (var rule in new[]
        {
            Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Once),
            Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Session),
            Rule(run, Folder(@"C:\Data")),
            Rule(run, Folder(@"C:\Data"), FileAccessRuleEffect.Never),
            Rule(run, Exact(@"C:\Data\a.txt"), FileAccessRuleEffect.Deny, OperationGrantScope.Session),
        })
        {
            rule.Validate();
            var json = JsonSerializer.Serialize(rule);
            json.Should().NotContain("IsActive");
            JsonSerializer.Deserialize<FileAccessRule>(json).Should().Be(rule);
        }
    }

    public static TheoryData<int> InvalidRules => new() { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19 };

    [Theory]
    [MemberData(nameof(InvalidRules))]
    public void InvalidPersistedRulesAreRejectedNotReinterpreted(int invalid)
    {
        var allow = Rule(run, Folder(@"C:\Data"));
        var once = Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Once);
        var deny = Rule(run, Exact(@"C:\Data\a.txt"), FileAccessRuleEffect.Deny, OperationGrantScope.Session);
        FileAccessRule bad = invalid switch
        {
            0 => allow with { Script = null! },
            1 => allow with { Scope = null! },
            2 => allow with { UseCount = -1 },
            3 => allow with { Effect = (FileAccessRuleEffect)9 },
            4 => allow with { Lifetime = (OperationGrantScope)9 },
            5 => allow with { Access = (FileAccessKind)9 },
            6 => allow with { Status = (OperationGrantStatus)9 },
            7 => allow with { CreatorChannel = RequestOrigin.HostSystem },
            8 => allow with { RunId = run.InvocationId },
            9 => once with { RunId = null },
            10 => allow with { Effect = FileAccessRuleEffect.Never, Lifetime = OperationGrantScope.Session },
            11 => deny with { Lifetime = OperationGrantScope.Perpetual },
            12 => deny with { Scope = Folder(@"C:\Data") },
            13 => deny with { UseCount = 1, LastUsedAt = Created },
            14 => allow with { Status = OperationGrantStatus.Consumed, EndReason = "run-ended" },
            15 => allow with { Status = OperationGrantStatus.Revoked },
            16 => allow with { EndReason = "user-removed" },
            17 => allow with { Status = OperationGrantStatus.Revoked, EndReason = "Bad reason" },
            18 => allow with { Status = OperationGrantStatus.Revoked, EndReason = new string('a', 129) },
            _ => allow with { LastUsedAt = Created },
        };
        var validate = bad.Validate;
        validate.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void EmptyIdentitiesAndRevisionsAreRejected()
    {
        var allow = Rule(run, Folder(@"C:\Data"));
        var id = () => (allow with { Id = default }).Validate();
        id.Should().Throw<InvalidDataException>();
        var session = () => (allow with { SessionId = default }).Validate();
        session.Should().Throw<InvalidDataException>();
        var runId = () => (allow with { RunId = default(HostId<InvocationIdentity>) }).Validate();
        runId.Should().Throw<InvalidDataException>();
        var revision = () => (allow with { Revision = default }).Validate();
        revision.Should().Throw<InvalidDataException>();
        var generation = () => (allow with { SessionGeneration = default }).Validate();
        generation.Should().Throw<InvalidDataException>();
        var emptyReason = () => (allow with { Status = OperationGrantStatus.Revoked, EndReason = string.Empty }).Validate();
        emptyReason.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void AllowBindsExactScriptButNeverBindsTheSkillSource()
    {
        var changed = Request(script: Script(HashB));
        Rule(run, Folder(@"C:\Data")).Matches(changed).Should().BeFalse();
        Rule(run, Folder(@"C:\Data"), FileAccessRuleEffect.Never).Matches(changed).Should().BeTrue();
        Rule(run, Folder(@"C:\Data"), FileAccessRuleEffect.Never, script: new("user.scripts", "other", HashA))
            .Matches(changed).Should().BeFalse();
        Rule(run, Folder(@"C:\Data")).Matches(Request()).Should().BeTrue();
        Rule(run, Folder(@"C:\Data"), access: FileAccessKind.Write).Matches(Request()).Should().BeFalse();
        Rule(run, Folder(@"C:\Other")).Matches(Request()).Should().BeFalse();
        Rule(run, Folder(@"C:\Data")).End(FileAccessRule.RemovedReason).Matches(Request()).Should().BeFalse();
        var missing = () => Rule(run, Folder(@"C:\Data")).Matches(null!);
        missing.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void LifetimesApplyOnlyToTheirLiveSessionGenerationAndRun()
    {
        var session = Session(run);
        var otherRun = Run(run.SessionId);
        var perpetual = Rule(run, Folder(@"C:\Data"));
        var sessionRule = Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Session);
        var once = Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Once);

        var foreign = Run();
        perpetual.IsApplicable(foreign, Session(foreign)).Should().BeTrue();
        perpetual.IsApplicable(run, Session(run, active: false)).Should().BeFalse();
        perpetual.IsApplicable(run, Session(Run())).Should().BeFalse();
        sessionRule.IsApplicable(otherRun, session).Should().BeTrue();
        sessionRule.IsApplicable(run, Session(run, generation: 2)).Should().BeFalse();
        sessionRule.IsApplicable(foreign, Session(foreign)).Should().BeFalse();
        once.IsApplicable(run, session).Should().BeTrue();
        once.IsApplicable(otherRun, session).Should().BeFalse();
        once.IsApplicable(run, Session(run, generation: 2)).Should().BeFalse();
        once.IsApplicable(foreign, Session(foreign)).Should().BeFalse();
        var nullRun = () => once.IsApplicable(null!, session);
        nullRun.Should().Throw<ArgumentNullException>();
        var nullSession = () => once.IsApplicable(run, null!);
        nullSession.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void TransitionsAdvanceRevisionAndEndedRulesCannotChange()
    {
        var once = Rule(run, Folder(@"C:\Data"), lifetime: OperationGrantScope.Once);
        var used = once.RecordUse(Created.AddMinutes(1));
        used.Revision.Value.Should().Be(2);
        used.UseCount.Should().Be(1);
        used.LastUsedAt.Should().Be(Created.AddMinutes(1));
        var ended = used.End(FileAccessRule.RunEndedReason);
        ended.Status.Should().Be(OperationGrantStatus.Consumed);
        var restart = () => ended.RecordUse(Created);
        restart.Should().Throw<InvalidOperationException>();

        var perpetual = Rule(run, Folder(@"C:\Data"));
        perpetual.End(FileAccessRule.ContentChangedReason).Status.Should().Be(OperationGrantStatus.Revoked);
        var consumePerpetual = () => perpetual.End(FileAccessRule.RunEndedReason);
        consumePerpetual.Should().Throw<InvalidDataException>();

        var narrowed = perpetual.Narrow(Folder(@"C:\Data\photos"));
        narrowed.Scope.Should().Be(Folder(@"C:\Data\photos"));
        narrowed.Revision.Value.Should().Be(2);
        var broaden = () => perpetual.Narrow(Folder(@"C:\"));
        broaden.Should().Throw<InvalidOperationException>();
        var deny = () => Rule(run, Exact(@"C:\Data\a"), FileAccessRuleEffect.Deny, OperationGrantScope.Session)
            .Narrow(Exact(@"C:\Data\a"));
        deny.Should().Throw<InvalidOperationException>();
        var missing = () => perpetual.Narrow(null!);
        missing.Should().Throw<ArgumentNullException>();
    }
}
