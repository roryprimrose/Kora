using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;

using static Kora.Core.UnitTests.Authorization.FileAccess.FileAccessFixture;

namespace Kora.Core.UnitTests.Authorization.FileAccess;

public sealed class FileAccessPolicyTests
{
    private readonly HostRequest run = Run();
    private readonly FileAccessLocations locations = Locations();

    private FileAccessEvaluation Evaluate(FileAccessRequest request, SessionPermissionLevel level, params FileAccessRule[] rules) =>
        FileAccessPolicy.Evaluate(request, run, Session(run), locations, rules, level);

    [Fact]
    public void ProtectedLocationsAreDeniedAtEveryLevelEvenWithAnAllowRule()
    {
        var request = Request(@"C:\Users\me\AppData\Local\Kora\interaction.db");
        foreach (var level in Enum.GetValues<SessionPermissionLevel>())
        {
            var result = Evaluate(request, level, Rule(run, Folder(@"C:\Users\me")));
            result.Kind.Should().Be(FileAccessEvaluationKind.DeniedProtected);
            result.IsDenied.Should().BeTrue();
            result.ReasonCode.Should().Be("protected-resource");
        }
    }

    [Fact]
    public void NeverPrecedesAllowAndSurvivesAScriptRevision()
    {
        var never = Rule(run, Folder(@"C:\Data"), FileAccessRuleEffect.Never, script: Script(HashB));
        var allow = Rule(run, Exact(@"C:\Data\photos\a.jpg"));
        var result = Evaluate(Request(), SessionPermissionLevel.ReviewAll, allow, never);
        result.Should().Be(new FileAccessEvaluation(FileAccessEvaluationKind.DeniedNever, never));
        result.ReasonCode.Should().Be("never-rule");
        Evaluate(Request(), SessionPermissionLevel.ApproveAll, never).Kind.Should().Be(FileAccessEvaluationKind.DeniedNever);
    }

    [Fact]
    public void TheEarliestApplicableAllowDecidesInReviewLevels()
    {
        var later = Rule(run, Folder(@"C:\Data"), created: Created.AddDays(1));
        var earlier = Rule(run, Folder(@"C:\Data\photos"));
        foreach (var level in new[] { SessionPermissionLevel.ReviewAll, SessionPermissionLevel.ModelReview })
        {
            var result = Evaluate(Request(), level, later, earlier);
            result.Should().Be(new FileAccessEvaluation(FileAccessEvaluationKind.Allowed, earlier));
            result.IsDenied.Should().BeFalse();
            result.ReasonCode.Should().Be("rule-allowed");
        }
    }

    [Fact]
    public void InapplicableRulesAreIgnoredAndSuppressionDeniesWithoutAPrompt()
    {
        var otherSession = Rule(Run(), Folder(@"C:\Data"), lifetime: OperationGrantScope.Session);
        var deny = Rule(run, Exact(@"C:\Data\photos\a.jpg"), FileAccessRuleEffect.Deny, OperationGrantScope.Session);
        Evaluate(Request(), SessionPermissionLevel.ReviewAll, otherSession).Kind.Should().Be(FileAccessEvaluationKind.ReviewRequired);
        var suppressed = Evaluate(Request(), SessionPermissionLevel.ReviewAll, otherSession, deny);
        suppressed.Should().Be(new FileAccessEvaluation(FileAccessEvaluationKind.DeniedSuppressed, deny));
        suppressed.ReasonCode.Should().Be("denied-this-session");
        Evaluate(Request(), SessionPermissionLevel.ApproveAll, deny).Kind.Should().Be(FileAccessEvaluationKind.DeniedSuppressed);
        Evaluate(Request(), SessionPermissionLevel.ReviewAll, Rule(run, Folder(@"C:\Data")), deny).Kind
            .Should().Be(FileAccessEvaluationKind.Allowed);
    }

    [Fact]
    public void ApproveAllAdmitsOnlyNonBroadExactRequestsWithoutEvaluatingAllowRules()
    {
        var automatic = Evaluate(Request(), SessionPermissionLevel.ApproveAll, Rule(run, Folder(@"C:\Data")));
        automatic.Should().Be(new FileAccessEvaluation(FileAccessEvaluationKind.AutomaticallyAllowed));
        automatic.ReasonCode.Should().Be("approve-all");
        var broad = Evaluate(Request(@"C:\Windows\win.ini"), SessionPermissionLevel.ApproveAll);
        broad.Kind.Should().Be(FileAccessEvaluationKind.ReviewRequired);
        broad.ReasonCode.Should().Be("review-required");
    }

    [Fact]
    public void UnknownLevelsAndMissingInputsFailClosed()
    {
        var level = () => Evaluate(Request(), (SessionPermissionLevel)9);
        level.Should().Throw<InvalidDataException>();
        var session = Session(run);
        ((Action)(() => FileAccessPolicy.Evaluate(null!, run, session, locations, [], SessionPermissionLevel.ReviewAll)))
            .Should().Throw<ArgumentNullException>();
        ((Action)(() => FileAccessPolicy.Evaluate(Request(), null!, session, locations, [], SessionPermissionLevel.ReviewAll)))
            .Should().Throw<ArgumentNullException>();
        ((Action)(() => FileAccessPolicy.Evaluate(Request(), run, null!, locations, [], SessionPermissionLevel.ReviewAll)))
            .Should().Throw<ArgumentNullException>();
        ((Action)(() => FileAccessPolicy.Evaluate(Request(), run, session, null!, [], SessionPermissionLevel.ReviewAll)))
            .Should().Throw<ArgumentNullException>();
        ((Action)(() => FileAccessPolicy.Evaluate(Request(), run, session, locations, null!, SessionPermissionLevel.ReviewAll)))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void FinalHandleLocationMustBeTheExactTargetOutsideProtectionAndInsideAnActiveRule()
    {
        var request = Request();
        var rule = Rule(run, Folder(@"C:\Data"));
        FileAccessPolicy.AdmitsFinalLocation(request, At(@"c:\data\PHOTOS\a.jpg"), locations, rule).Should().BeTrue();
        FileAccessPolicy.AdmitsFinalLocation(request, request.Target, locations, null).Should().BeTrue();
        FileAccessPolicy.AdmitsFinalLocation(request, At(@"C:\Data\photos\b.jpg"), locations, rule).Should().BeFalse();
        FileAccessPolicy.AdmitsFinalLocation(request, At(@"C:\Data\photos\a.jpg", RemovableVolume), locations, rule).Should().BeFalse();
        FileAccessPolicy.AdmitsFinalLocation(request, request.Target, locations, rule.End(FileAccessRule.RemovedReason)).Should().BeFalse();
        FileAccessPolicy.AdmitsFinalLocation(request, request.Target, locations, Rule(run, Folder(@"C:\Other"))).Should().BeFalse();
        var junction = Request(@"C:\Users\me\AppData\Local\Kora\keys");
        FileAccessPolicy.AdmitsFinalLocation(junction, junction.Target, locations, null).Should().BeFalse();
        ((Action)(() => FileAccessPolicy.AdmitsFinalLocation(null!, request.Target, locations, null))).Should().Throw<ArgumentNullException>();
        ((Action)(() => FileAccessPolicy.AdmitsFinalLocation(request, null!, locations, null))).Should().Throw<ArgumentNullException>();
        ((Action)(() => FileAccessPolicy.AdmitsFinalLocation(request, request.Target, null!, null))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void BroadRootsCoverDrivesProfilesSystemFoldersAndTheirContainers()
    {
        locations.IsBroad(Folder(@"C:\")).Should().BeTrue();
        locations.IsBroad(Folder(@"D:\", RemovableVolume)).Should().BeTrue();
        locations.IsBroad(Folder(@"C:\Users\me")).Should().BeTrue();
        locations.IsBroad(Exact(@"C:\Users\me")).Should().BeTrue();
        locations.IsBroad(Folder(@"C:\Users")).Should().BeTrue();
        locations.IsBroad(Folder(@"C:\Users\other\Documents")).Should().BeTrue();
        locations.IsBroad(Exact(@"C:\Windows\win.ini")).Should().BeTrue();
        locations.IsBroad(Folder(@"C:\Users\me\Documents")).Should().BeFalse();
        locations.IsBroad(Exact(@"C:\Users\me\notes.txt")).Should().BeFalse();
        locations.IsBroad(Folder(@"C:\Data")).Should().BeFalse();
        locations.IsProtected(At(@"C:\Program Files\Kora\Kora.exe")).Should().BeTrue();
        locations.IsProtected(At(@"C:\Program Files\Other")).Should().BeFalse();
        ((Action)(() => locations.IsBroad(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => locations.IsProtected(null!))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ProtectedLocationsMustBeEstablishedAndComplete()
    {
        ((Action)(() => _ = new FileAccessLocations([], [], []))).Should().Throw<InvalidDataException>();
        ((Action)(() => _ = new FileAccessLocations([At(@"C:\K")], [null!], []))).Should().Throw<InvalidDataException>();
        ((Action)(() => _ = new FileAccessLocations(null!, [], []))).Should().Throw<ArgumentNullException>();
    }
}
