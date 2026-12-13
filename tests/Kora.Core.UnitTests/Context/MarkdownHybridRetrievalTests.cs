using System.Text;
using AwesomeAssertions;
using Kora.Core.Context;
using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Context;

public sealed class MarkdownHybridRetrievalTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void HybridSearchFindsMeaningWithoutLosingLexicalEvidenceOrOriginalImageAndFenceText()
    {
        var source = Source("# Login\r\nUse credentials.\r\n![Authored caption](diagram.png)\r\n\r\n"
            + "# Errors\r\n```text\r\nE1234\r\n# not a heading\r\n```\r\n");
        var candidates = LocalFileLexicalRetrieval.MarkdownCandidates(source, "guide.md", "E1234", Token);
        candidates.Should().HaveCount(2);
        var result = MarkdownHybridRetrieval.Rank(candidates, new ReadOnlyMemory<float>[] { new float[] { 1, 0 }, new float[] { 0, 1 } },
            new float[] { 1, 0 }, DateTimeOffset.UnixEpoch, Token);
        result.Citations.Should().Equal(candidates[1], candidates[0]);
        result.Mode.Should().Be(LocalFileRetrievalMode.MarkdownStructure);
        result.Citations[1].Excerpt.Should().Contain("![Authored caption](diagram.png)");
        foreach (var citation in result.Citations)
        {
            LocalFileLexicalRetrieval.ResolveCitation(source, citation, result.Mode).Text.Should().Be(citation.Excerpt);
        }
        var paraphrase = LocalFileLexicalRetrieval.MarkdownCandidates(source, "guide.md", "authentication", Token);
        paraphrase.Should().OnlyContain(item => item.MatchedTerms == 0);
        MarkdownHybridRetrieval.Rank(paraphrase, new ReadOnlyMemory<float>[] { new float[] { 1, 0 }, new float[] { -1, 0 } },
            new float[] { 1, 0 }, DateTimeOffset.UnixEpoch, Token).Citations.Should().Equal(paraphrase[0]);
    }

    [Theory]
    [InlineData("zero")]
    [InlineData("nan")]
    [InlineData("infinity")]
    [InlineData("dimensions")]
    [InlineData("oversized")]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("query-empty")]
    [InlineData("query-oversized")]
    [InlineData("too-many")]
    public void InvalidOrIncompatibleVectorsCannotProduceResults(string fault)
    {
        var candidates = LocalFileLexicalRetrieval.MarkdownCandidates(Source("# Heading\ncontent"), "guide.md", "unmatched", Token);
        IReadOnlyList<ReadOnlyMemory<float>> vectors = new ReadOnlyMemory<float>[]
        {
            fault switch
            {
                "zero" => new float[] { 0, 0 },
                "nan" => new float[] { float.NaN, 1 },
                "infinity" => new float[] { 1, float.PositiveInfinity },
                "dimensions" => new float[] { 1 },
                "oversized" => new float[4097],
                _ => new float[] { 1, 0 },
            },
        };
        if (fault is "missing") { vectors = []; }
        if (fault is "empty") { candidates = []; vectors = []; }
        if (fault is "too-many")
        {
            candidates = Enumerable.Repeat(candidates[0], 257).ToArray();
            vectors = Enumerable.Repeat(vectors[0], 257).ToArray();
        }
        ReadOnlyMemory<float> query = fault switch
        {
            "query-empty" => Array.Empty<float>(), "query-oversized" => new float[4097], _ => new float[] { 1, 0 },
        };
        FluentActions.Invoking(() => MarkdownHybridRetrieval.Rank(candidates, vectors, query,
            DateTimeOffset.UnixEpoch, Token)).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Utf8ExcerptBudgetStopsAtWholeOriginalSectionsWithoutTruncatingTheirText()
    {
        var candidates = LocalFileLexicalRetrieval.MarkdownCandidates(Source(string.Join("\n",
            Enumerable.Range(0, 8).Select(index => $"# Part {index}\n" + new string('\u4e00', 1800)))), "guide.md", "unmatched", Token);
        var vectors = candidates.Select(_ => (ReadOnlyMemory<float>)new float[] { 1, 0 }).ToArray();
        var found = MarkdownHybridRetrieval.Rank(candidates, vectors, new float[] { 1, 0 }, DateTimeOffset.UnixEpoch, Token);
        found.Citations.Should().HaveCount(3);
        found.Citations.Should().Equal(candidates.Take(3));
        found.Citations.Sum(item => Encoding.UTF8.GetByteCount(item.Excerpt)).Should().BeLessThanOrEqualTo(16 * 1024);
        found.Truncated.Should().BeTrue();
    }

    [Fact]
    public void NegativeSimilarityHasNoHitAndGlobalCitationAndByteLimitsRemainAuthoritative()
    {
        var candidates = LocalFileLexicalRetrieval.MarkdownCandidates(Source(string.Join("\n",
            Enumerable.Range(0, 12).Select(index => $"# Section {index}\n" + new string('x', 1800)))), "guide.md", "unmatched", Token);
        var vectors = candidates.Select(_ => (ReadOnlyMemory<float>)new float[] { 1, 0 }).ToArray();
        var found = MarkdownHybridRetrieval.Rank(candidates, vectors, new float[] { 1, 0 }, DateTimeOffset.UnixEpoch, Token);
        found.Citations.Should().HaveCount(8);
        found.Citations.Should().Equal(candidates.Take(8));
        found.Truncated.Should().BeTrue();
        found.MatchingChunks.Should().Be(12);
        MarkdownHybridRetrieval.Rank(candidates, vectors, new float[] { -1, 0 }, DateTimeOffset.UnixEpoch, Token)
            .Outcome.Should().Be(LocalFileSearchOutcome.NoMatch);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        FluentActions.Invoking(() => MarkdownHybridRetrieval.Rank(candidates, vectors, new float[] { 1, 0 },
            DateTimeOffset.UnixEpoch, cancelled.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void UnsupportedFilesAndExcessiveCandidatesFailBeforeEmbeddingAndForeignSpansDoNotResolve()
    {
        FluentActions.Invoking(() => LocalFileLexicalRetrieval.MarkdownCandidates(Source("text", ".txt"),
            "guide.txt", "query", Token)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => LocalFileLexicalRetrieval.MarkdownCandidates(Source("text"),
            "guide.md", "", Token)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => LocalFileLexicalRetrieval.MarkdownCandidates(Source(string.Join("\n",
            Enumerable.Range(0, 257).Select(index => $"# Section {index}\ncontent"))), "guide.md", "query", Token))
            .Should().Throw<InvalidDataException>();
        var source = Source("# Heading\ncontent");
        var candidate = LocalFileLexicalRetrieval.MarkdownCandidates(source, "guide.md", "query", Token)[0];
        FluentActions.Invoking(() => LocalFileLexicalRetrieval.ResolveCitation(Source(source.Text),
            candidate, LocalFileRetrievalMode.MarkdownStructure)).Should().Throw<InvalidDataException>();
    }

    private static LocalFileRevision Source(string text, string extension = ".md")
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new(new(Guid.NewGuid(), Guid.NewGuid(), HostRequest.Create(RequestOrigin.LocalUi),
            new(@"C:\Team\guide" + extension, "file", bytes.Length, DateTimeOffset.UnixEpoch)), bytes, DateTimeOffset.UnixEpoch);
    }
}
