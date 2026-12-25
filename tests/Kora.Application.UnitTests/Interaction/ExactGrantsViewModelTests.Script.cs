using AwesomeAssertions;

using Kora.Application.Scripts;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;

namespace Kora.Application.UnitTests.Interaction;

public sealed partial class ExactGrantsViewModelTests
{
    [Theory]
    [InlineData("session", true)]
    [InlineData("perpetual", true)]
    [InlineData("never", true)]
    [InlineData("once", false)]
    [InlineData("ordinary", false)]
    public async Task Only_the_live_model_review_can_attach_content_to_the_answer_transaction(string choice, bool retained)
    {
        using var f = new InteractionFixture();
        var token = TestContext.Current.CancellationToken;
        const string source = "  'private script'\r\n";
        var identity = choice is "ordinary" ? ScriptIdentity.ForReviewedText("Example", source)
            : ScriptIdentity.ForModelText("Claude", source, "Display a value.", "model-a");
        var review = ScriptPermissionReview.ForScript(f.Request, identity,
            new(identity.Name, source, TimeSpan.FromMinutes(1)), new([], []));
        f.Store.Change(snapshot => snapshot with { Proposal = review.Proposal });
        var presented = await f.Authorization.PresentScriptAsync(review, async (live, admitted, cancellation) =>
        {
            var question = (await f.RunAsync(() =>
                f.Authorization.RequestScriptPermissionAsync(live, cancellation))).Question!;
            f.Store.Commits.Single().SavedScript.Should().BeNull();
            var answer = choice is "ordinary" ? "perpetual" : choice;
            var decision = await f.RunAsync(() => answer is "session"
                ? f.Authorization.ApproveAsync(question, new([answer]), RequestOrigin.ActivatedVoice, admitted, cancellation)
                : f.Authorization.ApproveAsync(question.Key, new([answer]), RequestOrigin.LocalUi, cancellation));
            return new(question, decision);
        }, static () => true, token);
        presented.Decision.Outcome.Should().Be(HostInteractionOutcome.Approved);
        f.Store.Commits.Last().SavedScript.Should().Be(retained ? new SavedScriptInspection(source, "model-a", "Display a value.", "Claude") : null);
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Fact]
    public async Task Interrupted_presentation_releases_only_its_own_review_and_rejects_duplicate_owners()
    {
        using var f = new InteractionFixture();
        var token = TestContext.Current.CancellationToken;
        var identity = ScriptIdentity.ForModelText("Claude", "'x'", "Show x.");
        var review = ScriptPermissionReview.ForScript(f.Request, identity,
            new(identity.Name, "'x'", TimeSpan.FromMinutes(1)), new([], []));
        Task<ScriptPermissionPresentation> CancelAsync() => f.Authorization.PresentScriptAsync(review,
            static (_, _, _) => Task.FromResult(new ScriptPermissionPresentation(null,
                new(HostInteractionOutcome.Cancelled, "cancelled"))), static () => true, token);
        var interrupt = () => f.Authorization.PresentScriptAsync(review, async (_, _, _) =>
        {
            await FluentActions.Awaiting(CancelAsync).Should().ThrowAsync<InvalidOperationException>();
            throw new IOException("Interrupted.");
        }, static () => true, token);
        await interrupt.Should().ThrowAsync<IOException>();
        (await CancelAsync()).Decision.Outcome.Should().Be(HostInteractionOutcome.Cancelled);
        f.Store.Commits.Should().BeEmpty();
    }

    [Theory]
    [InlineData("current")]
    [InlineData("legacy")]
    [InlineData("private")]
    [InlineData("control-revision")]
    [InlineData("native")]
    [InlineData("replaced")]
    [InlineData("revoked")]
    [InlineData("cancelled")]
    public async Task Saved_script_requires_a_live_inventory_row_and_fresh_inspection_after_the_read(string boundary)
    {
        await using var f = new Fixture(managementView: true);
        const string source = "  'hello'\r\n";
        var identity = ScriptIdentity.ForModelText("Claude", source, "Show a greeting.", "test-model");
        var review = ScriptPermissionReview.ForScript(f.Preview.Grant.ApprovedProposal.Request, identity,
            new(identity.Name, source, TimeSpan.FromMinutes(1)), new([], []));
        var exact = f.Preview with { Grant = f.Preview.Grant with { ApprovedProposal = review.Proposal } };
        f.Store.Current = exact;
        await f.State.RefreshAsync(f.Token);
        var row = f.State.PermissionRows.Single();
        f.State.CanReadSavedScript(row).Should().BeTrue();
        f.State.CanReadSavedScript(row with { }).Should().BeFalse();
        (await f.State.ReadSavedScriptAsync(row with { }, f.Token)).Should().BeNull();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(f.Token);
        var pending = new TaskCompletionSource<SavedScriptInspection?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Store.ReadScript = (inspected, session, admitted, token) =>
        {
            inspected.Should().Be(exact);
            session.Should().BeNull();
            admitted().Should().BeTrue();
            token.CanBeCanceled.Should().BeTrue();
            return new(pending.Task);
        };
        var read = f.State.ReadSavedScriptAsync(row, cancellation.Token);
        switch (boundary)
        {
            case "private": f.Access.CanInspect = false; break;
            case "control-revision": f.Access.ControlRevision++; break;
            case "native": f.Store.BeforeRead = () => f.Eligible = false; break;
            case "replaced": await f.State.RefreshAsync(f.Token); break;
            case "revoked": f.Store.Current = exact with { Grant = exact.Grant.Revoke("removed") }; break;
            case "cancelled": await cancellation.CancelAsync(); break;
        }
        pending.SetResult(boundary is "legacy" ? null : review.Inspection);
        if (boundary is "cancelled")
        {
            await FluentActions.Awaiting(() => read).Should().ThrowAsync<OperationCanceledException>();
        }
        else
        {
            (await read).Should().Be(boundary is "current" ? review.Inspection : null);
        }
        f.Store.Revokes.Should().Be(0);
        f.Store.HistoryReads.Should().Be(0);
    }
}
