using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Kora.Application.KnowledgeSources.InPlace;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources.InPlace;

namespace Kora.Application.UnitTests.KnowledgeSources.InPlace;

[Collection("Host tracing")]
public sealed class InPlaceKnowledgeSourceServiceTests : IDisposable
{
    private const string Root = @"C:\Synthetic\Notes";
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public InPlaceKnowledgeSourceServiceTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static HostActivity Host(RequestOrigin origin = RequestOrigin.LocalUi) =>
        HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, origin);

    [Fact]
    public async Task IndexesMoreThan32NestedFilesInPlaceAndCitesVerifiedOriginalExcerpts()
    {
        using var host = Host();
        var files = new FakeFiles();
        for (var folder = 0; folder < 40; folder++)
        {
            files.Write($@"d{folder:00}\a.md", $"# Topic {folder}\nshared words for folder{folder}\n");
            files.Write($@"d{folder:00}\nested\b.txt", $"line one\r\nunique{folder} marker\r\n");
        }
        using var service = Service(files);
        var source = await service.RegisterAsync(" Notes ", Root, () => true, Token);
        source.Should().Be(new InPlaceKnowledgeSource(source.Id, "Notes", Root, 0, 0, InPlaceCoverage.NotIndexed));

        var first = await service.ReconcileAsync(source.Id, InPlaceReconcileMode.Incremental, () => true, Token);
        first.Should().BeEquivalentTo(new { Added = 80, Updated = 0, Unchanged = 0, Removed = 0, SkippedEntries = 0, TotalIssues = 0 });
        first.Source.Should().Be(source with { Generation = 1, IndexedFiles = 80, Coverage = InPlaceCoverage.Complete });
        files.Reads.Should().Be(80);

        var result = await service.SearchAsync(source.Id, "UNIQUE27 marker", () => true, Token);
        var path = Root + @"\d27\nested\b.txt";
        result.TotalMatches.Should().Be(40);
        result.Truncated.Should().BeTrue();
        result.Citations.Should().HaveCount(8);
        result.Citations[0].Should().Be(new InPlaceKnowledgeCitation(source.Id, 1, files.Metadata(path), @"d27\nested\b.txt",
            Convert.ToHexStringLower(SHA256.HashData(files.Bytes(path))), 0, result.Citations[0].Length, null,
            InPlaceCitationStatus.Verified, result.Citations[0].Excerpt, 1, 2));
        result.Citations[0].Excerpt.Should().Contain("unique27 marker");
        files.Reads.Should().Be(88);

        var second = await service.ReconcileAsync(source.Id, InPlaceReconcileMode.Incremental, () => true, Token);
        second.Should().BeEquivalentTo(new { Added = 0, Updated = 0, Unchanged = 80, Removed = 0 });
        second.Source.Generation.Should().Be(2);
        files.Reads.Should().Be(88, "incremental reconciliation compares metadata before reading");
        service.List().Should().Equal(second.Source);
        files.Audit.Select(item => (item.ActionId, item.Outcome)).Should().Equal(
            ("knowledge.in-place.register", SecurityAuditOutcome.Requested), ("knowledge.in-place.register", SecurityAuditOutcome.Succeeded),
            ("knowledge.in-place.reconcile", SecurityAuditOutcome.Requested), ("knowledge.in-place.reconcile", SecurityAuditOutcome.Succeeded),
            ("knowledge.in-place.read", SecurityAuditOutcome.Requested), ("knowledge.in-place.read", SecurityAuditOutcome.Succeeded),
            ("knowledge.in-place.reconcile", SecurityAuditOutcome.Requested), ("knowledge.in-place.reconcile", SecurityAuditOutcome.Succeeded));
        files.Audit.Should().OnlyContain(item => item.TargetId == "knowledge.in-place-local"
            && item.Initiator == SecurityAuditInitiator.LocalUser && item.Category == SecurityAuditCategory.ProtectedOperation);
    }

    [Fact]
    public async Task IncrementalReconcileAppliesChangesAdditionsAndRemovalsWithoutLeavingOldTerms()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("keep.md", "steady content");
        files.Write("edit.md", "original wording");
        files.Write("gone.md", "vanishing phrase");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        files.Write("edit.md", "revised wording that is longer");
        files.Write("new.md", "fresh addition");
        files.Delete("gone.md");
        var result = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        result.Should().BeEquivalentTo(new { Added = 1, Updated = 1, Unchanged = 1, Removed = 1 });
        (await service.SearchAsync(id, "original", () => true, Token)).TotalMatches.Should().Be(0);
        (await service.SearchAsync(id, "vanishing", () => true, Token)).TotalMatches.Should().Be(0);
        (await service.SearchAsync(id, "revised", () => true, Token)).Citations.Single().Excerpt.Should().Be("revised wording that is longer");
        (await service.SearchAsync(id, "fresh", () => true, Token)).Citations.Single().RelativePath.Should().Be("new.md");
    }

    [Fact]
    public async Task SameLengthEditWithPreservedTimestampRefusesStaleExcerptAndReconcileMakesNewTermsDiscoverable()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("doc.md", "alpha beta");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        var before = files.Metadata(Root + @"\doc.md");

        files.Write("doc.md", "gamma beta", preserveMetadata: true);
        files.Metadata(Root + @"\doc.md").Should().Be(before);
        (await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token)).Unchanged.Should().Be(1,
            "metadata alone cannot see this edit");

        var stale = await service.SearchAsync(id, "alpha", () => true, Token);
        stale.Citations.Single().Should().BeEquivalentTo(new
        {
            Status = InPlaceCitationStatus.Changed, Excerpt = (string?)null, StartLine = (int?)null, EndLine = (int?)null,
        });
        stale.Source.Coverage.Should().Be(InPlaceCoverage.Partial);
        stale.Source.IndexedFiles.Should().Be(0, "the changed revision's postings were removed, not only hidden");
        (await service.SearchAsync(id, "alpha beta", () => true, Token)).TotalMatches.Should().Be(0);

        var repaired = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        repaired.Should().BeEquivalentTo(new { Added = 1, Unchanged = 0 });
        repaired.Source.Coverage.Should().Be(InPlaceCoverage.Complete);
        (await service.SearchAsync(id, "gamma", () => true, Token)).Citations.Single().Should().BeEquivalentTo(new
        {
            Status = InPlaceCitationStatus.Verified, Excerpt = "gamma beta",
        });
        (await service.SearchAsync(id, "alpha", () => true, Token)).TotalMatches.Should().Be(0);
    }

    [Fact]
    public async Task CitationHeadingsComeOnlyFromAVerifiedRereadOfTheOriginal()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("doc.md", "# Plan\n\nalpha beta\n");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        (await service.SearchAsync(id, "alpha", () => true, Token)).Citations.Single().Should().BeEquivalentTo(new
        {
            Status = InPlaceCitationStatus.Verified, Heading = "# Plan", Excerpt = "alpha beta\n",
        });

        files.Write("doc.md", "# Plan\n\ngamma beta\n", preserveMetadata: true);
        (await service.SearchAsync(id, "alpha", () => true, Token)).Citations.Single().Should().BeEquivalentTo(new
        {
            Status = InPlaceCitationStatus.Changed, Heading = (string?)null, Excerpt = (string?)null,
        });
    }

    [Fact]
    public async Task VerifyContentReconcileFindsSameLengthPreservedTimestampEditsWithoutASearch()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("doc.md", "alpha beta");
        files.Write("same.md", "unchanged text");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        files.Write("doc.md", "gamma beta", preserveMetadata: true);

        var result = await service.ReconcileAsync(id, InPlaceReconcileMode.VerifyContent, () => true, Token);

        result.Should().BeEquivalentTo(new { Added = 0, Updated = 1, Unchanged = 1, Removed = 0 });
        (await service.SearchAsync(id, "alpha", () => true, Token)).TotalMatches.Should().Be(0);
        (await service.SearchAsync(id, "gamma", () => true, Token)).Citations.Single().Excerpt.Should().Be("gamma beta");
    }

    [Theory]
    [InlineData("files")]
    [InlineData("directories")]
    [InlineData("entries")]
    [InlineData("postings")]
    public async Task OverLimitWorkReportsPartialCoverageAndDropsEntriesBeyondTheLimit(string limit)
    {
        using var host = Host();
        var files = new FakeFiles();
        for (var index = 0; index < 6; index++) { files.Write($@"s{index}\late{index}.md", $"term{index} shared"); }
        using var service = Service(files, new InPlaceKnowledgeLimits(100, 100, 4, 100, 100));
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        (await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token)).Source.Coverage
            .Should().Be(InPlaceCoverage.Complete);

        using var limited = Service(files, limit switch
        {
            "files" => new InPlaceKnowledgeLimits(3, 100, 4, 100, 100),
            "directories" => new InPlaceKnowledgeLimits(100, 4, 4, 100, 100),
            "entries" => new InPlaceKnowledgeLimits(100, 100, 4, 4, 100),
            _ => new InPlaceKnowledgeLimits(100, 100, 4, 100, 6),
        });
        var limitedId = (await limited.RegisterAsync("Notes", Root, () => true, Token)).Id;
        var result = await limited.ReconcileAsync(limitedId, InPlaceReconcileMode.Incremental, () => true, Token);

        var expected = string.Equals(limit, "entries", StringComparison.Ordinal) ? 4 : 3;
        result.Source.Coverage.Should().Be(InPlaceCoverage.Partial);
        result.Issues.Should().ContainSingle(issue => issue.Kind == InPlaceKnowledgeIssueKind.LimitReached);
        result.Source.IndexedFiles.Should().Be(expected);
        (await limited.SearchAsync(limitedId, "term5", () => true, Token)).TotalMatches.Should().Be(0);
        (await limited.SearchAsync(limitedId, "shared", () => true, Token)).TotalMatches.Should().Be(expected);
    }

    [Fact]
    public async Task ShrinkingCoverageRemovesPreviouslyIndexedFilesBeyondTheLimitAndReportsTooDeepFolders()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("z.md", "zulu words");
        files.Write(@"one\two\deep.md", "deep words");
        using var service = Service(files, new InPlaceKnowledgeLimits(1, 100, 1, 100, 100));
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        var first = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        first.Issues.Should().Equal(new InPlaceKnowledgeIssue(@"one\two", InPlaceKnowledgeIssueKind.TooDeep));
        first.Source.Coverage.Should().Be(InPlaceCoverage.Partial);

        files.Write("a.md", "alpha words");
        var second = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        second.Should().BeEquivalentTo(new { Added = 1, Unchanged = 0, Removed = 1 });
        second.Issues.Should().Contain(new InPlaceKnowledgeIssue("z.md", InPlaceKnowledgeIssueKind.LimitReached));
        (await service.SearchAsync(id, "zulu", () => true, Token)).TotalMatches.Should().Be(0, "over-limit files are not left stale");
    }

    [Fact]
    public async Task ReadTimePermissionLossRemovesPostingsAndSuppressesTheExcerpt()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("private.md", "secretive plan");
        files.Write("open.md", "public plan");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        files.Deny("private.md");

        var result = await service.SearchAsync(id, "plan", () => true, Token);

        result.Citations.Should().HaveCount(2);
        result.Citations.Single(item => string.Equals(item.RelativePath, "private.md", StringComparison.Ordinal)).Should().BeEquivalentTo(new
        {
            Status = InPlaceCitationStatus.Unavailable, Excerpt = (string?)null, StartLine = (int?)null,
        });
        result.Citations.Single(item => string.Equals(item.RelativePath, "open.md", StringComparison.Ordinal)).Status.Should().Be(InPlaceCitationStatus.Verified);
        (await service.SearchAsync(id, "secretive", () => true, Token)).TotalMatches.Should().Be(0);
        service.List().Single().Should().BeEquivalentTo(new { IndexedFiles = 1, Coverage = InPlaceCoverage.Partial });
    }

    [Fact]
    public async Task ReconcilePermissionLossAndUnavailableFoldersRemoveOldPostings()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("denied.md", "hidden alpha");
        files.Write("moved.md", "moved alpha");
        files.Write(@"sub\inner.md", "inner alpha");
        files.Write("ok.md", "kept alpha");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        files.Deny("denied.md");
        files.Write("moved.md", "moved alpha again");
        files.FailRead("moved.md");
        files.MakeUnavailable("sub");

        var result = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        result.Should().BeEquivalentTo(new { Unchanged = 1, Removed = 3, SkippedEntries = 0 });
        result.Issues.Should().BeEquivalentTo(new[]
        {
            new InPlaceKnowledgeIssue("denied.md", InPlaceKnowledgeIssueKind.Unreadable),
            new InPlaceKnowledgeIssue("moved.md", InPlaceKnowledgeIssueKind.Unreadable),
            new InPlaceKnowledgeIssue("sub", InPlaceKnowledgeIssueKind.DirectoryUnavailable),
        });
        result.Source.Coverage.Should().Be(InPlaceCoverage.Partial);
        (await service.SearchAsync(id, "alpha", () => true, Token)).Citations.Select(item => item.RelativePath).Should().Equal("ok.md");

        files.MakeUnavailable("");
        var lost = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        lost.Source.Should().BeEquivalentTo(new { IndexedFiles = 0, Coverage = InPlaceCoverage.Unavailable });
        lost.Issues.Should().Equal(new InPlaceKnowledgeIssue("", InPlaceKnowledgeIssueKind.RootUnavailable));
        (await service.SearchAsync(id, "alpha", () => true, Token)).TotalMatches.Should().Be(0);
    }

    [Fact]
    public async Task RevocationDuringAReadSuppressesDisclosureAndBlocksFurtherReads()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "revealed text");
        files.Write("b.md", "revealed more");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.OnRead = async _ =>
        {
            started.TrySetResult();
            await release.Task;
        };
        var readsBefore = files.Reads;

        var search = service.SearchAsync(id, "revealed", () => true, Token);
        await started.Task.WaitAsync(Token);
        await service.RevokeAsync(id, () => true, Token);
        release.SetResult();

        await FluentActions.Awaiting(() => search).Should().ThrowAsync<InvalidOperationException>();
        files.Reads.Should().Be(readsBefore + 1, "no further original file is read after revocation");
        service.List().Should().BeEmpty();
        await FluentActions.Awaiting(() => service.SearchAsync(id, "revealed", () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        files.Audit.Where(item => string.Equals(item.ActionId, "knowledge.in-place.read", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
        files.Audit.Where(item => string.Equals(item.ActionId, "knowledge.in-place.revoke", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LostEligibilityOrRevocationBeforeDisclosureShowsNothing(bool revokeOnLastRead)
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "revealed text");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        var eligible = true;
        files.OnRead = async _ =>
        {
            if (revokeOnLastRead) { await service.RevokeAsync(id, () => true, Token); }
            else { eligible = false; }
        };

        await FluentActions.Awaiting(() => service.SearchAsync(id, "revealed", () => eligible, Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task RevocationDuringReconcileKeepsNothing()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "words");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        files.OnRead = _ => service.RevokeAsync(id, () => true, Token);

        await FluentActions.Awaiting(() => service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        service.List().Should().BeEmpty();
    }

    [Fact]
    public async Task CancellationKeepsThePreviousGenerationSearchableAndAllowsAnotherPass()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "first words");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        files.Write("b.md", "second words");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        files.OnRead = _ =>
        {
            cancellation.Cancel();
            return Task.CompletedTask;
        };

        await FluentActions.Awaiting(() => service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, cancellation.Token))
            .Should().ThrowAsync<OperationCanceledException>();

        service.List().Single().Generation.Should().Be(1);
        files.OnRead = null;
        (await service.SearchAsync(id, "first", () => true, Token)).Citations.Single().Status.Should().Be(InPlaceCitationStatus.Verified);
        (await service.SearchAsync(id, "second", () => true, Token)).TotalMatches.Should().Be(0);
        (await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token)).Added.Should().Be(1);
        files.Audit.Where(item => string.Equals(item.ActionId, "knowledge.in-place.reconcile", StringComparison.Ordinal)).Select(item => item.Outcome).Should().Equal(
            SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded, SecurityAuditOutcome.Requested, SecurityAuditOutcome.Cancelled,
            SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task RestartStartsEmptyBecauseTheIndexIsVolatile()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "durable words");
        var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        service.Dispose();
        service.Dispose();

        FluentActions.Invoking(service.List).Should().Throw<ObjectDisposedException>();
        using var restarted = Service(files);
        restarted.List().Should().BeEmpty();
        await FluentActions.Awaiting(() => restarted.SearchAsync(id, "durable", () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        var again = await restarted.RegisterAsync("Notes", Root, () => true, Token);
        (await restarted.ReconcileAsync(again.Id, InPlaceReconcileMode.Incremental, () => true, Token)).Added.Should().Be(1);
    }

    [Fact]
    public async Task PartialFailuresAreReportedBoundedAndNeverIndexed()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("good.md", "good words");
        files.Write("large.md", "large words", reportedLength: LocalFilePolicy.MaximumBytes + 1);
        files.WriteBytes("binary.md", [0xff, 0xfe, 0x00]);
        for (var index = 0; index < 40; index++) { files.Write($"z{index:00}.md", "x"); files.FailRead($"z{index:00}.md"); }
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;

        var result = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        result.Added.Should().Be(1);
        result.TotalIssues.Should().Be(42);
        result.Issues.Should().HaveCount(InPlaceKnowledgeLimits.MaximumReportedIssues);
        result.Issues.Should().Contain(new InPlaceKnowledgeIssue("binary.md", InPlaceKnowledgeIssueKind.NotText));
        result.Issues.Should().Contain(new InPlaceKnowledgeIssue("large.md", InPlaceKnowledgeIssueKind.TooLarge));
        result.Source.Coverage.Should().Be(InPlaceCoverage.Partial);
        (await service.SearchAsync(id, "large", () => true, Token)).TotalMatches.Should().Be(0);
        files.ReadPaths.Should().NotContain(Root + @"\large.md", "oversized files are skipped from metadata");
    }

    [Fact]
    public async Task AnAdmittedEntryThatLosesAccessIsAnIssueWhileADeliberateExclusionStaysASkip()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("kept.md", "kept words");
        files.Write("private.md", "private words");
        files.Write("excluded.md", "excluded words");
        files.Exclude("excluded.md");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;

        var first = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        first.Should().BeEquivalentTo(new { Added = 2, SkippedEntries = 1, TotalIssues = 0, Source = new { Coverage = InPlaceCoverage.Complete } });
        first.Issues.Should().BeEmpty("a deliberate exclusion does not reduce coverage");
        (await service.SearchAsync(id, "private", () => true, Token)).TotalMatches.Should().Be(1);
        files.Deny("private.md");

        var lost = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        lost.Should().BeEquivalentTo(new { Unchanged = 1, Removed = 1, SkippedEntries = 1, TotalIssues = 1 });
        lost.Issues.Should().Equal(new InPlaceKnowledgeIssue("private.md", InPlaceKnowledgeIssueKind.Unreadable));
        lost.Source.Should().BeEquivalentTo(new { IndexedFiles = 1, Coverage = InPlaceCoverage.Partial });
        (await service.SearchAsync(id, "private", () => true, Token)).TotalMatches.Should().Be(0, "no stale postings remain");
        (await service.SearchAsync(id, "excluded", () => true, Token)).TotalMatches.Should().Be(0);
        files.ReadPaths.Should().NotContain(Root + @"\excluded.md");
    }

    [Fact]
    public async Task ManyUnavailableListingEntriesKeepTheReportedIssueCapAndTheFullCount()
    {
        using var host = Host();
        var files = new FakeFiles();
        for (var index = 0; index < 40; index++) { files.Write($"d{index:00}.md", "x"); files.Deny($"d{index:00}.md"); }
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;

        var result = await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);

        result.Should().BeEquivalentTo(new { Added = 0, SkippedEntries = 0, TotalIssues = 40, Source = new { Coverage = InPlaceCoverage.Partial } });
        result.Issues.Should().HaveCount(InPlaceKnowledgeLimits.MaximumReportedIssues)
            .And.OnlyContain(issue => issue.Kind == InPlaceKnowledgeIssueKind.Unreadable);
    }

    [Fact]
    public async Task SwappedRootDuringReconcileRevokesTheRegistrationAndKeepsNothing()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "words");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        files.ReplaceDirectory("");

        await FluentActions.Awaiting(() => service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token))
            .Should().ThrowAsync<InPlaceRootChangedException>();
        service.List().Should().BeEmpty();
        await FluentActions.Awaiting(() => service.SearchAsync(id, "words", () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SwappedRootWithTheSameFileMetadataNeverDisclosesAnExcerpt(bool swapDuringRead)
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "moved secret");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        if (swapDuringRead)
        {
            files.OnRead = _ =>
            {
                files.ReplaceDirectory("");
                return Task.CompletedTask;
            };
        }
        else { files.ReplaceDirectory(""); }

        await FluentActions.Awaiting(() => service.SearchAsync(id, "secret", () => true, Token))
            .Should().ThrowAsync<InPlaceRootChangedException>();
        service.List().Should().BeEmpty("a replaced folder removes every derived entry");
        files.Audit.Where(item => string.Equals(item.ActionId, "knowledge.in-place.read", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
    }

    [Fact]
    public async Task ListingsThatDescribeAnotherFolderOrIdentityAreRejected()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write(@"sub\a.md", "words");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        files.ListingOverride = path => string.Equals(path, Root + @"\sub", StringComparison.Ordinal) ? new(Root + @"\other", "dir:other", [], [], [], 0, false) : null;
        await FluentActions.Awaiting(() => service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        service.List().Single().Generation.Should().Be(0);
        files.ListingOverride = path => string.Equals(path, Root, StringComparison.Ordinal) ? new(Root, "dir:other", [], [], [], 0, false) : null;
        await FluentActions.Awaiting(() => service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token))
            .Should().ThrowAsync<InPlaceRootChangedException>();
        service.List().Should().BeEmpty();
    }

    [Fact]
    public async Task SearchStraddlingAConcurrentReconcileCommitIsSupersededAndShowsNothing()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "shared words");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.OnRead = async _ =>
        {
            started.TrySetResult();
            await release.Task;
        };

        var search = service.SearchAsync(id, "shared", () => true, Token);
        await started.Task.WaitAsync(Token);
        (await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token)).Source.Generation.Should().Be(2);
        release.SetResult();

        await FluentActions.Awaiting(() => search).Should().ThrowAsync<InvalidOperationException>().WithMessage("*search again*");
        files.Audit.Where(item => string.Equals(item.ActionId, "knowledge.in-place.read", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
        files.OnRead = null;
        (await service.SearchAsync(id, "shared", () => true, Token)).Citations.Single().Generation.Should().Be(2);
    }

    [Fact]
    public async Task AnExcerptVerifiedBeforeALaterReadEvictsItsFileIsWithdrawn()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("doc.md", "# One\nshared first\n# Two\nshared other\n");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        var reads = 0;
        files.OnRead = _ =>
        {
            if (++reads == 2) { files.Write("doc.md", "# One\nshared FIRST\n# Two\nshared other\n", preserveMetadata: true); }
            return Task.CompletedTask;
        };

        var result = await service.SearchAsync(id, "shared", () => true, Token);

        reads.Should().Be(2);
        result.Citations.Should().HaveCount(2).And.AllSatisfy(citation => citation.Should().BeEquivalentTo(new
        {
            Status = InPlaceCitationStatus.Changed, Heading = (string?)null, Excerpt = (string?)null, StartLine = (int?)null,
            EndLine = (int?)null,
        }));
        (await service.SearchAsync(id, "shared", () => true, Token)).TotalMatches.Should().Be(0);
    }

    [Fact]
    public async Task RankingRunsInsideTheAuditedRead()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "shared words");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        Task<InPlaceReconcileResult>? reconcile = null;
        files.OnAudit = item =>
        {
            if (reconcile is not null || item is not { ActionId: "knowledge.in-place.read", Outcome: SecurityAuditOutcome.Requested }) { return; }
            files.Write("a.md", "moved words");
            reconcile = service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        };

        var result = await service.SearchAsync(id, "shared", () => true, Token);

        reconcile.Should().NotBeNull();
        reconcile!.IsCompletedSuccessfully.Should().BeTrue("the fake file system completes the reconcile before ranking");
        (await reconcile).Source.Generation.Should().Be(2);
        result.Should().BeEquivalentTo(new { TotalMatches = 0, Source = new { Generation = 2 } });
        result.Citations.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadTimeEvictionDuringAReconcileIsNotRestoredByItsCommit()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "alpha beta");
        files.Write("b.md", "bravo");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        files.Write("a.md", "gamma beta", preserveMetadata: true);
        files.Write("b.md", "bravo changed");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.OnRead = async file =>
        {
            if (!string.Equals(file.CanonicalPath, Root + @"\b.md", StringComparison.Ordinal)) { return; }
            started.TrySetResult();
            await release.Task;
        };

        var reconcile = service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        await started.Task.WaitAsync(Token);
        (await service.SearchAsync(id, "alpha", () => true, Token)).Citations.Single().Status.Should().Be(InPlaceCitationStatus.Changed);
        release.SetResult();
        var result = await reconcile;

        result.Should().BeEquivalentTo(new { Added = 0, Updated = 1, Unchanged = 0, Removed = 0 });
        result.Issues.Should().Equal(new InPlaceKnowledgeIssue("a.md", InPlaceKnowledgeIssueKind.ChangedDuringIndexing));
        result.Source.Coverage.Should().Be(InPlaceCoverage.Partial);
        (await service.SearchAsync(id, "alpha", () => true, Token)).TotalMatches.Should().Be(0);
        files.OnRead = null;
        (await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token)).Added.Should().Be(1);
        (await service.SearchAsync(id, "gamma", () => true, Token)).Citations.Single().Excerpt.Should().Be("gamma beta");
    }

    [Fact]
    public async Task RevocationWaitsForAnInProgressPublicationAndItsAuditThenWins()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "published words");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        Task? revoking = null;
        var completedDuringPublication = true;
        files.OnAudit = item =>
        {
            if (item is not { ActionId: "knowledge.in-place.read", Outcome: SecurityAuditOutcome.Succeeded }) { return; }
            revoking = Task.Run(() => service.RevokeAsync(id, () => true, Token), Token);
            completedDuringPublication = SpinWait.SpinUntil(() => revoking.IsCompleted, TimeSpan.FromMilliseconds(200));
        };

        var result = await service.SearchAsync(id, "published", () => true, Token);
        await revoking!.WaitAsync(Token);

        completedDuringPublication.Should().BeFalse("revocation is serialized behind the publication and its audit");
        result.Citations.Single().Status.Should().Be(InPlaceCitationStatus.Verified);
        service.List().Should().BeEmpty();
        await FluentActions.Awaiting(() => service.SearchAsync(id, "published", () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task OnlyOneReconcileRunsPerSource()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "words");
        using var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        files.OnRead = async _ =>
        {
            started.TrySetResult();
            await release.Task;
        };
        var first = service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        await started.Task.WaitAsync(Token);

        await FluentActions.Awaiting(() => service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        release.SetResult();
        (await first).Added.Should().Be(1);
    }

    [Fact]
    public async Task InvalidRequestsFailClosed()
    {
        var files = new FakeFiles();
        files.Write("a.md", "words");
        using var service = Service(files);
        await FluentActions.Awaiting(() => service.RegisterAsync("Notes", Root, () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>("a host request is required");
        using (Host(RequestOrigin.ActivatedVoice))
        {
            await FluentActions.Awaiting(() => service.RegisterAsync("Notes", Root, () => true, Token))
                .Should().ThrowAsync<InvalidOperationException>();
        }
        using var host = Host();
        await FluentActions.Awaiting(() => service.RegisterAsync("Notes", Root, () => false, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        foreach (var name in new[] { " ", new string('n', 81), "bad\nname" })
        {
            await FluentActions.Awaiting(() => service.RegisterAsync(name, Root, () => true, Token))
                .Should().ThrowAsync<InvalidDataException>();
        }
        await FluentActions.Awaiting(() => service.RegisterAsync("Notes", @"C:\", () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        var eligible = true;
        files.OnList = () => eligible = false;
        await FluentActions.Awaiting(() => service.RegisterAsync("Notes", Root, () => eligible, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        files.OnList = null;
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        await FluentActions.Awaiting(() => service.RegisterAsync("Other", Root.ToUpperInvariant(), () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => service.ReconcileAsync(id, (InPlaceReconcileMode)9, () => true, Token))
            .Should().ThrowAsync<ArgumentOutOfRangeException>();
        await FluentActions.Awaiting(() => service.ReconcileAsync(Guid.NewGuid(), InPlaceReconcileMode.Incremental, () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => service.SearchAsync(id, "   ", () => true, Token))
            .Should().ThrowAsync<InvalidDataException>();
        await FluentActions.Awaiting(() => service.RevokeAsync(Guid.NewGuid(), () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        files.Audit.Where(item => string.Equals(item.ActionId, "knowledge.in-place.revoke", StringComparison.Ordinal)).Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
        service.Dispose();
        await FluentActions.Awaiting(() => service.RegisterAsync("Later", Root + "2", () => true, Token))
            .Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task InvocationScopedLocalRequestCannotRegisterAFolder()
    {
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            RequestOrigin.LocalUi, new(Guid.NewGuid()));
        using var host = HostActivity.BeginRoot(request,
            HostActivityLayer.Application, HostOperation.Tool);
        await AssertRegistrationDeniedBeforeFileAccess();
    }

    [Fact]
    public async Task CompletedLocalRequestCannotRegisterAFolder()
    {
        using var host = Host();
        host.Complete(HostOperationOutcome.Completed);
        await AssertRegistrationDeniedBeforeFileAccess();
    }

    private static async Task AssertRegistrationDeniedBeforeFileAccess()
    {
        var files = new FakeFiles();
        var fileSystemAccessed = false;
        files.OnList = () => fileSystemAccessed = true;
        using var service = Service(files);

        await FluentActions.Awaiting(() => service.RegisterAsync("Notes", Root, () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Local source indexing is available only for a current local request.");

        fileSystemAccessed.Should().BeFalse();
        files.Audit.Should().BeEmpty();
        service.List().Should().BeEmpty();
    }

    [Fact]
    public async Task DisposalDuringAReconcileOrSearchKeepsAndShowsNothing()
    {
        using var host = Host();
        var files = new FakeFiles();
        files.Write("a.md", "words");
        var service = Service(files);
        var id = (await service.RegisterAsync("Notes", Root, () => true, Token)).Id;
        files.OnRead = _ =>
        {
            service.Dispose();
            return Task.CompletedTask;
        };
        await FluentActions.Awaiting(() => service.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token))
            .Should().ThrowAsync<ObjectDisposedException>();

        var other = Service(files);
        id = (await other.RegisterAsync("Notes", Root, () => true, Token)).Id;
        files.OnRead = null;
        await other.ReconcileAsync(id, InPlaceReconcileMode.Incremental, () => true, Token);
        files.OnRead = _ =>
        {
            other.Dispose();
            return Task.CompletedTask;
        };
        await FluentActions.Awaiting(() => other.SearchAsync(id, "words", () => true, Token))
            .Should().ThrowAsync<ObjectDisposedException>();
    }

    private static InPlaceKnowledgeSourceService Service(FakeFiles files, InPlaceKnowledgeLimits? limits = null) =>
        new(files, files, TimeProvider.System, limits);

    private sealed class FakeFiles : IInPlaceKnowledgeFileSystem, ISecurityAuditLog
    {
        private readonly Dictionary<string, string> directories = new(StringComparer.Ordinal) { [Root] = "dir:root" };
        private readonly Dictionary<string, (byte[] Bytes, string Identity, DateTimeOffset LastWrite, long? Length)> files =
            new(StringComparer.Ordinal);
        private readonly HashSet<string> denied = new(StringComparer.Ordinal);
        private readonly HashSet<string> excluded = new(StringComparer.Ordinal);
        private readonly HashSet<string> failing = new(StringComparer.Ordinal);
        private readonly HashSet<string> unavailable = new(StringComparer.Ordinal);
        private readonly Lock gate = new();
        private DateTimeOffset clock = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        private int identities;

        public List<SecurityAuditEvent> Audit { get; } = [];
        public List<string> ReadPaths { get; } = [];
        public int Reads => ReadPaths.Count;
        public Func<LocalFileMetadata, Task>? OnRead { get; set; }
        public Action? OnList { get; set; }
        public Func<string, InPlaceDirectoryListing?>? ListingOverride { get; set; }

        public void Write(string relative, string text, bool preserveMetadata = false, long? reportedLength = null) =>
            WriteBytes(relative, Encoding.UTF8.GetBytes(text), preserveMetadata, reportedLength);

        public void WriteBytes(string relative, byte[] bytes, bool preserveMetadata = false, long? reportedLength = null)
        {
            var path = Root + '\\' + relative;
            for (var parent = path[..path.LastIndexOf('\\')]; parent.Length > Root.Length; parent = parent[..parent.LastIndexOf('\\')])
            { directories.TryAdd(parent, "dir:" + parent); }
            var existing = files.GetValueOrDefault(path);
            files[path] = preserveMetadata
                ? (bytes, existing.Identity, existing.LastWrite, existing.Length)
                : (bytes, existing.Identity ?? $"file:{++identities}", clock = clock.AddMinutes(1), reportedLength);
        }

        public void Delete(string relative) => files.Remove(Root + '\\' + relative);
        public void Deny(string relative) => denied.Add(Root + '\\' + relative);
        public void Exclude(string relative) => excluded.Add(Root + '\\' + relative);
        public void FailRead(string relative) => failing.Add(Root + '\\' + relative);
        public void MakeUnavailable(string relative) => unavailable.Add(relative.Length == 0 ? Root : Root + '\\' + relative);
        public void ReplaceDirectory(string relative) => directories[relative.Length == 0 ? Root : Root + '\\' + relative] = "dir:replaced";
        public byte[] Bytes(string path) => files[path].Bytes;

        public LocalFileMetadata Metadata(string path)
        {
            var file = files[path];
            return new(path, file.Identity, file.Length ?? file.Bytes.Length, file.LastWrite);
        }

        public Task<string> IdentifyRootAsync(string canonicalPath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OnList?.Invoke();
            foreach (var directory in directories)
            {
                if (string.Equals(directory.Key, canonicalPath, StringComparison.OrdinalIgnoreCase)) { return Task.FromResult(directory.Value); }
            }
            throw new IOException("Unavailable.");
        }

        public Task<InPlaceDirectoryListing> ListDirectoryAsync(InPlaceRoot root, string canonicalPath, int maximumEntries,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OnList?.Invoke();
            if (unavailable.Contains(canonicalPath) || !directories.TryGetValue(canonicalPath, out var identity))
            { throw new IOException("Unavailable."); }
            RequireRoot(root);
            if (ListingOverride?.Invoke(canonicalPath) is { } replaced) { return Task.FromResult(replaced); }
            var entries = directories.Keys.Where(path => string.Equals(Parent(path), canonicalPath, StringComparison.Ordinal)).Select(path => (Path: path, File: false))
                .Concat(files.Keys.Where(path => string.Equals(Parent(path), canonicalPath, StringComparison.Ordinal)).Select(path => (Path: path, File: true)))
                .OrderBy(entry => entry.Path, StringComparer.Ordinal).ToList();
            var taken = entries.Take(maximumEntries).ToList();
            return Task.FromResult(new InPlaceDirectoryListing(canonicalPath, identity,
                taken.Where(entry => !entry.File).Select(entry => entry.Path),
                taken.Where(entry => entry.File && !denied.Contains(entry.Path) && !excluded.Contains(entry.Path)).Select(entry => Metadata(entry.Path)),
                taken.Where(entry => entry.File && denied.Contains(entry.Path) && !excluded.Contains(entry.Path)).Select(entry => entry.Path),
                taken.Count(entry => entry.File && excluded.Contains(entry.Path)), entries.Count > maximumEntries));
        }

        public async Task<byte[]> ReadFileAsync(InPlaceRoot root, LocalFileMetadata expected, CancellationToken cancellationToken)
        {
            lock (gate) { ReadPaths.Add(expected.CanonicalPath); }
            if (OnRead is { } hook) { await hook(expected); }
            cancellationToken.ThrowIfCancellationRequested();
            RequireRoot(root);
            if (denied.Contains(expected.CanonicalPath)) { throw new UnauthorizedAccessException("Denied."); }
            if (failing.Contains(expected.CanonicalPath) || !files.TryGetValue(expected.CanonicalPath, out var file))
            { throw new IOException("Unreadable."); }
            if (Metadata(expected.CanonicalPath) != expected) { throw new InvalidDataException("Changed."); }
            return file.Bytes.ToArray();
        }

        public Action<SecurityAuditEvent>? OnAudit { get; set; }

        public void Write(SecurityAuditEvent auditEvent)
        {
            lock (gate) { Audit.Add(auditEvent); }
            OnAudit?.Invoke(auditEvent);
        }

        private void RequireRoot(InPlaceRoot root)
        {
            root.CanonicalPath.Should().Be(Root);
            if (!string.Equals(directories[Root], root.DirectoryIdentity, StringComparison.Ordinal)) { throw new InPlaceRootChangedException(); }
        }

        private static string Parent(string path) => path[..path.LastIndexOf('\\')];
    }
}
