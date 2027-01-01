using System.Text;
using AwesomeAssertions;
using Kora.Core.Context;
using Kora.Core.KnowledgeSources.InPlace;

namespace Kora.Core.UnitTests.KnowledgeSources.InPlace;

public sealed class InPlaceKnowledgeCoreTests
{
    private const string Root = @"C:\Synthetic\Notes";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static (InPlaceIndexedFile File, byte[] Bytes) Build(string name, string text, string identity = "id")
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var metadata = new LocalFileMetadata(Root + '\\' + name, identity, bytes.Length, DateTimeOffset.UnixEpoch);
        return (InPlaceIndexedFile.Build(metadata, bytes, Token), bytes);
    }

    private static HashSet<string> Terms(params string[] terms) => new(terms.Select(term => term.ToUpperInvariant()), StringComparer.Ordinal);

    [Fact]
    public void RootValidatesItsPathAndIdentityAndResolvesOnlyContainedPaths()
    {
        var root = new InPlaceRoot(Root, "dir:1");

        root.Relative(Root).Should().BeEmpty();
        root.Relative(Root + @"\sub\a.md").Should().Be(@"sub\a.md");
        foreach (var outside in new[] { Root + "Other\\a.md", Root + "\\", @"C:\Synthetic\a.md", Root.ToUpperInvariant() + @"\a.md" })
        { FluentActions.Invoking(() => root.Relative(outside)).Should().Throw<InvalidDataException>(); }
        FluentActions.Invoking(() => root.Relative(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new InPlaceRoot(Root, " ")).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => new InPlaceRoot(@"C:\", "dir:1")).Should().Throw<InvalidDataException>();
        new InPlaceRoot(Root, "dir:1").Should().Be(root);
        new InPlaceRoot(Root, "dir:2").Should().NotBe(root, "a replaced folder is a different root");
    }

    [Fact]
    public void RootChangedExceptionKeepsItsMessageAndCause()
    {
        var cause = new IOException("cause");

        new InPlaceRootChangedException().Message.Should().Contain("replaced");
        new InPlaceRootChangedException("message").Message.Should().Be("message");
        new InPlaceRootChangedException("message", cause).InnerException.Should().BeSameAs(cause);
    }

    [Fact]
    public void ListingsSortImmediateEntriesAndRejectAnythingElse()
    {
        var b = new LocalFileMetadata(Root + @"\b.md", "f:b", 1, DateTimeOffset.UnixEpoch);
        var a = new LocalFileMetadata(Root + @"\a.md", "f:a", 1, DateTimeOffset.UnixEpoch);

        var listing = new InPlaceDirectoryListing(Root, "dir:1", [Root + @"\z", Root + @"\m"], [b, a], [Root + @"\y.md", Root + @"\x"], 2, true);

        listing.Directories.Should().Equal(Root + @"\m", Root + @"\z");
        listing.Files.Should().Equal(a, b);
        listing.UnavailableEntries.Should().Equal(Root + @"\x", Root + @"\y.md");
        listing.Should().BeEquivalentTo(new { CanonicalPath = Root, DirectoryIdentity = "dir:1", SkippedEntries = 2, Truncated = true });
        Reject(() => new(Root, " ", [], [], [], 0, false));
        Reject(() => new(Root, "dir:1", [], [], [], -1, false));
        Reject(() => new(Root, "dir:1", [Root + @"\sub\deeper"], [], [], 0, false));
        Reject(() => new(Root, "dir:1", [], [b with { CanonicalPath = Root + @"\sub\b.md" }], [], 0, false));
        Reject(() => new(Root, "dir:1", [], [null!], [], 0, false));
        Reject(() => new(Root, "dir:1", [], [b with { FileIdentity = " " }], [], 0, false));
        Reject(() => new(Root, "dir:1", [], [b with { ByteLength = -1 }], [], 0, false));
        Reject(() => new(Root, "dir:1", [], [b with { CanonicalPath = Root + @"\b.exe" }], [], 0, false));
        Reject(() => new(Root, "dir:1", [], [], [null!], 0, false));
        Reject(() => new(Root, "dir:1", [], [], [Root + @"\.git"], 0, false));
        Reject(() => new(Root, "dir:1", [], [], [Root + @"\sub\c.md"], 0, false));
        FluentActions.Invoking(() => new InPlaceDirectoryListing(Root, "dir:1", null!, [], [], 0, false)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new InPlaceDirectoryListing(Root, "dir:1", [], null!, [], 0, false)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new InPlaceDirectoryListing(Root, "dir:1", [], [], null!, 0, false)).Should().Throw<ArgumentNullException>();

        static void Reject(Func<InPlaceDirectoryListing> create) => FluentActions.Invoking(create).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void AdmissibilityAppliesFileRulesOnlyToKnownFilesAndFolderRulesOtherwise()
    {
        InPlaceDirectoryListing.IsAdmissible(Root + @"\a.md", directory: false).Should().BeTrue();
        InPlaceDirectoryListing.IsAdmissible(Root + @"\a.exe", directory: false).Should().BeFalse();
        InPlaceDirectoryListing.IsAdmissible(Root + @"\a.exe", directory: true).Should().BeTrue();
        InPlaceDirectoryListing.IsAdmissible(Root + @"\a.exe", directory: null).Should().BeTrue();
        InPlaceDirectoryListing.IsAdmissible(Root + @"\node_modules", directory: true).Should().BeFalse();
        InPlaceDirectoryListing.IsAdmissible(Root + @"\.git", directory: null).Should().BeFalse();
    }

    [Fact]
    public void IndexedFilesKeepDerivedTermsAndRereadExactExcerptsAcrossLineEndings()
    {
        var (file, bytes) = Build("a.md", "alpha\r\nbeta\rgamma\n# Section\ndelta delta\n");

        file.Terms.Keys.Should().Contain(["ALPHA", "BETA", "GAMMA", "DELTA", "SECTION"]);
        file.PostingCount.Should().Be(file.Terms.Values.Sum(postings => postings.Length));
        file.Digest.Should().Be(LocalFilePolicy.Digest(bytes));
        var posting = file.Terms["DELTA"].Single();
        posting.Frequency.Should().Be(2);
        var chunk = file.Chunks[posting.Chunk];
        file.ReadExcerpt(bytes, posting.Chunk, Token).Should().Be(new InPlaceExcerpt("# Section\ndelta delta\n", 4, 5, "# Section"));
        file.ReadExcerpt(bytes, file.Terms["ALPHA"].Single().Chunk, Token).Should().BeEquivalentTo(new { StartLine = 1, Heading = (string?)null });
        chunk.Should().Be(new InPlaceChunk(chunk.Start, chunk.Length));
    }

    [Fact]
    public void HeadingTextIsNotRetainedAndIsDerivedOnlyFromTheVerifiedOriginal()
    {
        const string heading = "# Quarterly Plan Zeta";
        var (only, onlyBytes) = Build("only.md", heading);

        only.Chunks.Should().Equal(new InPlaceChunk(0, heading.Length));
        only.Terms.Keys.Should().BeEquivalentTo(["QUARTERLY", "PLAN", "ZETA"]);
        only.Terms.Keys.Should().NotContain(key => key.Contains('#') || key.Contains(' '), "only single derived terms are kept");
        only.ReadExcerpt(onlyBytes, 0, Token).Heading.Should().Be(heading);

        var (carried, carriedBytes) = Build("carried.md", "# Plan\nalpha\n\nbeta\n");
        var beta = carried.Terms["BETA"].Single().Chunk;
        carried.ReadExcerpt(carriedBytes, beta, Token).Should().Be(new InPlaceExcerpt("beta\n", 4, 4, "# Plan"),
            "a later chunk takes the heading before it from the same verified text");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        FluentActions.Invoking(() => carried.ReadExcerpt(carriedBytes, beta, cancelled.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void ExcerptsAreRefusedWhenTheOriginalChangedEvenWithTheSameLength()
    {
        var (file, _) = Build("a.md", "alpha beta");

        FluentActions.Invoking(() => file.ReadExcerpt(Encoding.UTF8.GetBytes("gamma beta"), 0, Token)).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void BuildRejectsMismatchedLengthsUnsupportedPathsAndBinaryContent()
    {
        var metadata = new LocalFileMetadata(Root + @"\a.md", "id", 3, DateTimeOffset.UnixEpoch);

        FluentActions.Invoking(() => InPlaceIndexedFile.Build(metadata, "ab"u8, Token)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => InPlaceIndexedFile.Build(metadata with { CanonicalPath = Root + @"\a.exe" }, "abc"u8, Token))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => InPlaceIndexedFile.Build(metadata, "a\0c"u8, Token)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => InPlaceIndexedFile.Build(null!, "abc"u8, Token)).Should().Throw<ArgumentNullException>();
        InPlaceIndexedFile.Build(metadata with { ByteLength = 0 }, [], Token).PostingCount.Should().Be(0);
    }

    [Fact]
    public void SearchRanksByMatchedTermsThenFrequencyThenPathAndReportsEveryMatch()
    {
        var index = new InPlaceKnowledgeIndex();
        var both = Build("both.md", "alpha beta").File;
        var frequent = Build("frequent.md", "alpha alpha alpha").File;
        var b = Build("b.md", "alpha").File;
        var a = Build("a.md", "alpha").File;

        index.Commit([both, frequent, b, a]).Should().Be(0);
        var matches = index.Search(Terms("alpha", "beta", "absent"), 3, Token);

        matches.TotalMatches.Should().Be(4);
        matches.Hits.Select(hit => hit.File).Should().Equal(both, frequent, a);
        index.FileCount.Should().Be(4);
        index.PostingCount.Should().Be(5);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        FluentActions.Invoking(() => index.Search(Terms("alpha"), 3, cancelled.Token)).Should().Throw<OperationCanceledException>();
        index.Search(Terms("absent"), 3, Token).Should().BeEquivalentTo(new { Hits = Array.Empty<InPlaceSearchHit>(), TotalMatches = 0 });
    }

    [Fact]
    public void CommitReplacesEntriesCountsRemovedPathsAndLeavesNoStalePostings()
    {
        var index = new InPlaceKnowledgeIndex();
        var old = Build("a.md", "alpha").File;
        var gone = Build("gone.md", "omega").File;
        var kept = Build("kept.md", "kept").File;
        index.Commit([old, gone, kept]);
        var updated = Build("a.md", "gamma", "id2").File;

        index.Commit([updated, kept]).Should().Be(1);

        index.Find(Root + @"\A.MD").Should().BeSameAs(updated);
        index.Find(Root + @"\gone.md").Should().BeNull();
        index.Search(Terms("alpha", "omega"), 8, Token).TotalMatches.Should().Be(0);
        index.Search(Terms("gamma", "kept"), 8, Token).TotalMatches.Should().Be(2);
        index.PostingCount.Should().Be(2);
    }

    [Fact]
    public void EvictionRemovesOnlyTheExactIndexedEntryAndClearRemovesEverything()
    {
        var index = new InPlaceKnowledgeIndex();
        var current = Build("a.md", "alpha shared").File;
        var other = Build("b.md", "shared").File;
        index.Commit([current, other]);

        index.Evict(Build("a.md", "alpha shared").File).Should().BeFalse("a different build of the path is not the indexed entry");
        index.Evict(Build("missing.md", "alpha").File).Should().BeFalse();
        index.Evict(current).Should().BeTrue();

        index.Search(Terms("alpha"), 8, Token).TotalMatches.Should().Be(0);
        index.Search(Terms("shared"), 8, Token).Hits.Single().File.Should().BeSameAs(other);
        index.Clear();
        index.FileCount.Should().Be(0);
        index.PostingCount.Should().Be(0);
        index.Search(Terms("shared"), 8, Token).TotalMatches.Should().Be(0);
    }
}
