using System.Collections.Immutable;

using AwesomeAssertions;

using Kora.Application.Scripts;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;
using Kora.Core.Skills;

namespace Kora.Application.UnitTests.Interaction;

[Collection("Host tracing")]
public sealed class HostAuthorizationServiceScriptTests
{
    private static readonly ScriptAccessRequest Report = Access(ScriptResourceKind.Program, @"C:\Tools\Reports\report.exe");

    [Fact]
    public async Task An_unset_resource_is_asked_and_each_choice_is_kept_as_its_own_retained_record()
    {
        using var fixture = new InteractionFixture();
        var presented = await AskAsync(fixture, Report);
        presented.Outcome.Should().Be(HostInteractionOutcome.Presented);
        presented.Question!.Spec.SourceId.Should().Be("script-access");
        presented.Question.Spec.Options.Select(option => option.Label)
            .Should().Equal("Never", "Allow once", "Allow in this session", "Always allow");
        presented.Question.Spec.Text.Should().Contain(@"C:\Tools\Reports\report.exe").And.Contain("Cancel stops the script");

        var never = await fixture.RunAsync(() => fixture.Authorization.ApproveAsync(presented.Question.Key, new(["never"]),
            RequestOrigin.LocalUi, CancellationToken.None));
        never.Grant!.Scope.Should().Be(OperationGrantScope.Never);
        var consumeNever = await fixture.RunAsync(() => fixture.Authorization.ConsumeAsync(fixture.Request, never.Grant.Id,
            never.Grant.Revision, CancellationToken.None));
        consumeNever.Reason.Should().Be("grant-not-applicable");

        var denied = await AskAsync(fixture, Access(ScriptResourceKind.Program, @"c:\tools\reports\REPORT.exe"));
        denied.Outcome.Should().Be(HostInteractionOutcome.Denied);
        denied.Reason.Should().Be("script-permission-never");
        denied.Grant!.Id.Should().Be(never.Grant.Id);
        fixture.Store.Snapshot.Questions.Should().ContainSingle();
    }

    [Theory]
    [InlineData("perpetual", false, true)]
    [InlineData("perpetual", true, true)]
    [InlineData("session", false, true)]
    [InlineData("session", true, false)]
    public async Task Always_and_this_session_grants_on_the_resource_admit_without_asking(string scope, bool otherSession, bool admitted)
    {
        using var fixture = new InteractionFixture();
        var first = await AskAsync(fixture, Report);
        var grant = await fixture.RunAsync(() => fixture.Authorization.ApproveAsync(first.Question!.Key, new([scope]),
            RequestOrigin.LocalUi, CancellationToken.None));
        if (otherSession) { fixture.Rebind(newSession: true); }

        var decision = await AskAsync(fixture, Report);
        if (admitted)
        {
            decision.Outcome.Should().Be(HostInteractionOutcome.Consumed);
            decision.Admission!.Basis.Should().Be(SessionPermissionBasis.ExistingGrant);
            decision.Admission.GrantId.Should().Be(grant.Grant!.Id);
            var used = fixture.Store.Snapshot.Grants.Single(item => item.Id == grant.Grant.Id);
            used.UseCount.Should().Be(1);
            used.Revision.Should().Be(new HostRevision(2));
            used.LastUsedAt.Should().Be(fixture.Time.Now);
        }
        else { decision.Outcome.Should().Be(HostInteractionOutcome.Presented); }
    }

    [Fact]
    public async Task Inactive_once_other_effect_other_session_or_older_generation_records_never_decide_a_resource()
    {
        using var fixture = new InteractionFixture();
        var asked = await AskAsync(fixture, Report);
        var grant = (await fixture.RunAsync(() => fixture.Authorization.ApproveAsync(asked.Question!.Key, new(["perpetual"]),
            RequestOrigin.LocalUi, CancellationToken.None))).Grant!;
        var otherSession = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid()));
        OperationGrant[] variants =
        [
            grant with { Status = OperationGrantStatus.Revoked },
            grant with { Scope = OperationGrantScope.Once },
            grant with { ApprovedProposal = new(grant.ApprovedProposal.Request, new(Guid.NewGuid()), new(1),
                grant.ApprovedProposal.Binding, HostOperationEffect.BoundedRead, grant.ApprovedProposal.ExpiresAt) },
            grant with { Scope = OperationGrantScope.Session, SessionGeneration = new(2) },
            grant with { Scope = OperationGrantScope.Session, ApprovedProposal = new(otherSession, new(Guid.NewGuid()), new(1),
                grant.ApprovedProposal.Binding, grant.ApprovedProposal.Effect, grant.ApprovedProposal.ExpiresAt) },
        ];
        foreach (var variant in variants)
        {
            fixture.Store.Change(snapshot => snapshot with { Grants = [variant], Questions = [] });
            (await AskAsync(fixture, Report)).Outcome.Should().Be(HostInteractionOutcome.Presented);
        }
    }
    [Fact]
    public async Task The_pre_run_review_shows_each_found_resource_with_its_current_permission()
    {
        using var fixture = new InteractionFixture();
        var never = Access(ScriptResourceKind.Program, @"C:\Never.exe");
        var always = Access(ScriptResourceKind.Program, @"C:\Tools\tool.exe");
        var session = Access(ScriptResourceKind.WebAddress, "https://example.com");
        foreach (var (access, scope) in new[] { (never, "never"), (always, "perpetual"), (session, "session") })
        {
            var asked = await AskAsync(fixture, access);
            await fixture.RunAsync(() => fixture.Authorization.ApproveAsync(asked.Question!.Key, new([scope]),
                RequestOrigin.LocalUi, CancellationToken.None));
        }
        var found = new ScriptStaticReview([never, always, session, Report],
            [FixedSessionAction.Lock, FixedSessionAction.Shutdown, FixedSessionAction.Restart], []);
        var review = ScriptPermissionReview.ForScript(fixture.Request, ScriptIdentity.ForReviewedText("Tidy files", "'x'"),
            new("Tidy files", "'x'", TimeSpan.FromMinutes(1)), found);
        fixture.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
        var decision = await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None));

        decision.Outcome.Should().Be(HostInteractionOutcome.Presented);
        var text = decision.Question!.Spec.Text;
        decision.Question.Spec.SourceId.Should().Be("script-review");
        text.Should().Contain(@"Run program C:\Never.exe (set to Never)")
            .And.Contain(@"Run program C:\Tools\tool.exe (always allowed)")
            .And.Contain("Contact website https://example.com (allowed in this session)")
            .And.Contain(@"Run program C:\Tools\Reports\report.exe (asks first)")
            .And.Contain("Scripts can't use files or folders yet.")
            .And.Contain("Lock the computer (Kora asks you to confirm this every time)")
            .And.Contain("Shut down the computer").And.Contain("Restart the computer");
        review.Listed.Should().HaveCount(4);
        review.ReviewText.Should().Be("'x'");
    }

    [Fact]
    public async Task Stale_questions_and_approve_all_sessions_follow_existing_policy_but_never_still_denies()
    {
        using var fixture = new InteractionFixture();
        var review = Review(fixture, Report);
        (await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None)))
            .Reason.Should().Be("script-permission-not-current");
        fixture.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
        (await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Presented);
        (await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None)))
            .Reason.Should().Be("script-permission-not-current");
        fixture.Store.Change(snapshot => snapshot with { Policy = snapshot.Policy with { IsUnlocked = false } });
        (await AskAsync(fixture, Report)).Reason.Should().Be("script-permission-not-current");
        fixture.Store.Change(snapshot => snapshot with
        {
            Policy = snapshot.Policy with { IsUnlocked = true },
            Permission = SessionPermissionPolicy.Default(snapshot.Session) with { Level = SessionPermissionLevel.ApproveAll },
        });
        var automatic = await AskAsync(fixture, Report);
        automatic.Outcome.Should().Be(HostInteractionOutcome.Consumed);
        automatic.Admission!.Basis.Should().Be(SessionPermissionBasis.ApproveAll);
        var refusal = ScriptPermissionReview.ForAccess(fixture.Request, "Tidy files", Report);
        fixture.Store.Change(snapshot => snapshot with
        {
            Proposal = refusal.Proposal,
            Grants = [new OperationGrant(new(Guid.NewGuid()), new(1), refusal.Proposal, OperationGrantScope.Never, new(1),
                RequestOrigin.LocalUi, fixture.Time.Now)],
        });
        (await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(refusal, CancellationToken.None)))
            .Reason.Should().Be("script-permission-never");
        FluentActions.Invoking(() => fixture.Authorization.RequestScriptPermissionAsync(null!, CancellationToken.None))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task A_never_record_is_not_reusable_authority_for_ordinary_operations()
    {
        using var fixture = new InteractionFixture();
        var presented = await fixture.RunAsync(() => fixture.Authorization.PresentAsync(fixture.Request, CancellationToken.None));
        var never = presented.Question!.Spec;
        var grant = new OperationGrant(new(Guid.NewGuid()), new(1), fixture.Store.Snapshot.Proposal!, OperationGrantScope.Never,
            new(1), RequestOrigin.LocalUi, fixture.Time.Now);
        fixture.Store.Change(snapshot => snapshot with { Grants = [grant], Questions = [] });
        var decision = await fixture.RunAsync(() => fixture.Authorization.RequestGrantAsync(fixture.Request, never, CancellationToken.None));
        decision.Outcome.Should().Be(HostInteractionOutcome.Presented);
        fixture.Store.Snapshot.Grants.Single().UseCount.Should().Be(0);
    }

    [Theory]
    [InlineData("once", false)]
    [InlineData("session", true)]
    [InlineData("perpetual", true)]
    public async Task A_model_written_script_is_reviewed_even_when_the_session_approves_all_and_only_the_users_own_grant_for_its_exact_text_skips_it(
        string scope, bool reused)
    {
        using var fixture = new InteractionFixture();
        fixture.Store.Change(snapshot => snapshot with
        { Permission = SessionPermissionPolicy.Default(snapshot.Session) with { Level = SessionPermissionLevel.ApproveAll } });
        const string text = "Get-ChildItem C:\\Data";
        var review = ModelReview(fixture, text);
        review.AlwaysShown.Should().BeTrue();
        review.Proposal.Binding.Target!.Label.Should().Be("Script written by Claude: \"List the Data folder.\"");
        review.Proposal.Binding.Target.Kind.Should().Be(PermissionGrantArtifactKind.Tool);
        var presented = await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None));

        presented.Outcome.Should().Be(HostInteractionOutcome.Presented);
        presented.Question!.Spec.Text.Should().StartWith("Review the script \"Script written by Claude\" before it runs.")
            .And.Contain("The model wrote this script. In the model's own words, it's for: \"List the Data folder.\"")
            .And.Contain(@"Run program C:\Tools\Reports\report.exe (asks first)")
            .And.Contain("if the model changes anything in it, Kora asks again");
        review.ReviewText.Should().Be(text);
        var approved = await fixture.RunAsync(() => fixture.Authorization.ApproveAsync(presented.Question.Key, new([scope]),
            RequestOrigin.LocalUi, CancellationToken.None));
        approved.Outcome.Should().Be(HostInteractionOutcome.Approved);
        var consumed = await fixture.RunAsync(() => fixture.Authorization.ConsumeAsync(review.Proposal.Request, approved.Grant!.Id,
            approved.Grant.Revision, CancellationToken.None));
        consumed.Outcome.Should().Be(HostInteractionOutcome.Consumed);
        consumed.Admission!.Basis.Should().NotBe(SessionPermissionBasis.ApproveAll);

        var again = ModelReview(fixture, text);
        var second = await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(again, CancellationToken.None));
        second.Outcome.Should().Be(reused ? HostInteractionOutcome.Consumed : HostInteractionOutcome.Presented);
        if (reused) { second.Admission!.Basis.Should().Be(SessionPermissionBasis.ExistingGrant); }

        var changed = ModelReview(fixture, text + " -Recurse");
        (await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(changed, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Presented);
    }

    [Fact]
    public async Task Never_for_a_model_written_script_refuses_its_exact_text_without_asking()
    {
        using var fixture = new InteractionFixture();
        var review = ModelReview(fixture, "'x'");
        var presented = await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None));
        await fixture.RunAsync(() => fixture.Authorization.ApproveAsync(presented.Question!.Key, new(["never"]),
            RequestOrigin.LocalUi, CancellationToken.None));
        fixture.Store.Change(snapshot => snapshot with
        { Permission = SessionPermissionPolicy.Default(snapshot.Session) with { Level = SessionPermissionLevel.ApproveAll } });
        (await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(ModelReview(fixture, "'x'"), CancellationToken.None)))
            .Reason.Should().Be("script-permission-never");
    }

    [Fact]
    public void Only_a_model_written_scripts_review_is_always_shown()
    {
        var root = HostRequest.Create(RequestOrigin.LocalUi);
        var request = new HostRequest(root.RequestId, root.SessionId, root.TaskId, root.Origin, new(Guid.NewGuid()));
        var script = new ScriptRunDefinition("Tidy files", "'x'", TimeSpan.FromMinutes(1));
        ScriptPermissionReview.IsAlwaysShown(null).Should().BeFalse();
        ScriptPermissionReview.ForScript(request, ScriptIdentity.ForReviewedText("Tidy files", "'x'"), script, new([], [], []))
            .AlwaysShown.Should().BeFalse();
        ScriptPermissionReview.ForAccess(request, "Script written by Claude", Report).AlwaysShown.Should().BeFalse();
        var model = ScriptIdentity.ForModelText("the on-device model", "'x'", "Show x.");
        model.Id.Should().StartWith("model-script.").And.NotBe(ScriptIdentity.ForReviewedText("Tidy files", "'x'").Id);
        model.Name.Should().Be("Script written by the on-device model");
        model.ModelPurpose.Should().Be("Show x.");
        model.Scope.Should().BeNull();
        ScriptIdentity.ForReviewedText("Tidy files", "'x'").ModelPurpose.Should().BeNull();
        FluentActions.Invoking(() => ScriptIdentity.ForModelText(" ", "'x'", "Why.")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ScriptIdentity.ForModelText("Claude", " ", "Why.")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ScriptIdentity.ForModelText("Claude", "'x'", " ")).Should().Throw<ArgumentException>();
    }

    internal static ScriptAccessRequest Access(ScriptResourceKind kind, string target) =>
        new(ScriptResource.Create(kind, target), kind == ScriptResourceKind.Program ? ScriptOperation.Run : ScriptOperation.Contact);

    private static ScriptPermissionReview Review(InteractionFixture fixture, ScriptAccessRequest access) =>
        ScriptPermissionReview.ForAccess(fixture.Request, "Tidy files", access);

    private static ScriptPermissionReview ModelReview(InteractionFixture fixture, string text)
    {
        var identity = ScriptIdentity.ForModelText("Claude", text, "List the Data folder.");
        var review = ScriptPermissionReview.ForScript(fixture.Request, identity, new(identity.Name, text, TimeSpan.FromMinutes(2)),
            new([Report], [], []));
        fixture.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
        return review;
    }

    private static async Task<HostInteractionDecision> AskAsync(InteractionFixture fixture, ScriptAccessRequest access)
    {
        var review = Review(fixture, access);
        fixture.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
        return await fixture.RunAsync(() => fixture.Authorization.RequestScriptPermissionAsync(review, CancellationToken.None));
    }
}
