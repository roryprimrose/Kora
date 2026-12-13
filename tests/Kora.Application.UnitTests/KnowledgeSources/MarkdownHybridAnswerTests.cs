using System.Diagnostics;
using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.Application.UnitTests.KnowledgeSources;

[Collection("Host tracing")]
public sealed class MarkdownHybridAnswerTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public MarkdownHybridAnswerTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OrdinarySearchNeverEmbedsAndExplicitHybridSearchReturnsExactStructuralEvidenceWithoutAnswering()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var embeddings = new Embeddings();
        using var f = new KnowledgeSourceAnswerTests.Fixture(textOverride: "# Setup\nalpha local instructions\n\nnext paragraph",
            embeddings: embeddings);
        (await f.Prepare()).Review.Should().NotBeNull();
        embeddings.Inputs.Should().BeEmpty();
        var preparation = await f.Workflow.PrepareHybridAsync([f.Source], "installation", embeddings.Model, () => f.Eligible, Token);
        var review = preparation.Review!;
        review.Question.Should().Be("installation");
        review.Search.Mode.Should().Be(LocalFileRetrievalMode.MarkdownStructure);
        review.Search.Citations.Should().HaveCount(2);
        review.ResolveCitation(review.Search.Citations[0]).Text.Should().Be(f.Revision.Files[0].Text);
        embeddings.Inputs.Should().Equal("installation", f.Revision.Files[0].Text, f.Revision.Files[1].Text);
        embeddings.Disposed.Should().BeTrue();
        f.ModelCalls.Should().Be(0);
        f.OriginalReads.Should().Be(0);
        f.Mutations.Should().Be(0);
        var answered = await f.Workflow.AnswerAsync(review, () => f.Eligible, Token);
        answered.Outcome.Should().Be(LocalFileAnswerOutcome.Succeeded);
        f.ModelCalls.Should().Be(1);
        f.PolicySources.Should().HaveCount(2);
        f.Context!.UserRequest.Should().Be("installation");
        f.Context.Tools.Should().BeEmpty();
    }

    [Theory]
    [InlineData("risk")]
    [InlineData("model-failure")]
    [InlineData("revoked")]
    [InlineData("source-changed")]
    [InlineData("missing-model-service")]
    [InlineData("too-many")]
    [InlineData("combined-limit")]
    public async Task FailedHybridSearchNeverFallsBackPublishesEvidenceOrCallsTheAnswerModel(string fault)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var embeddings = new Embeddings();
        using var f = new KnowledgeSourceAnswerTests.Fixture(
            textOverride: fault is "risk" ? "# Settings\npassword=unsafe" : fault is "too-many" or "combined-limit"
                ? string.Join("\n", Enumerable.Range(0, fault is "too-many" ? 257 : 129).Select(index => $"# Part {index}\nalpha")) : "# Setup\nalpha",
            embeddings: fault is "missing-model-service" ? null : embeddings);
        embeddings.AfterGenerate = () =>
        {
            if (fault is "revoked") { f.Eligible = false; }
            if (fault is "source-changed") { f.Enabled = false; }
            if (fault is "model-failure") { throw new IOException("synthetic embedding failure"); }
        };
        var prepared = await f.Workflow.PrepareHybridAsync([f.Source], "alpha", embeddings.Model, () => f.Eligible, Token);
        prepared.Outcome.Should().Be(LocalFileAnswerOutcome.Unavailable);
        prepared.Review.Should().BeNull();
        if (fault is "risk" or "too-many" or "combined-limit" or "missing-model-service") { embeddings.Inputs.Should().BeEmpty(); }
        else { embeddings.Disposed.Should().BeTrue(); }
        f.ModelCalls.Should().Be(0);
        f.OriginalReads.Should().Be(0);
        f.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Failed);
    }

    [Fact]
    public async Task EmptyMarkdownDoesNotRunAModelAndModelChoicesAreMetadataOnly()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var embeddings = new Embeddings();
        using var f = new KnowledgeSourceAnswerTests.Fixture(textOverride: "", embeddings: embeddings);
        (await f.Workflow.ListEmbeddingModelsAsync(Token)).Should().Equal(embeddings.Model);
        f.Requests.Should().BeEmpty();
        var prepared = await f.Workflow.PrepareHybridAsync([f.Source], "alpha", embeddings.Model, () => true, Token);
        prepared.Outcome.Should().Be(LocalFileAnswerOutcome.NoEvidence);
        embeddings.Inputs.Should().BeEmpty();
        f.ModelCalls.Should().Be(0);
        using var missing = new KnowledgeSourceAnswerTests.Fixture();
        await FluentActions.Awaiting(() => missing.Workflow.ListEmbeddingModelsAsync(Token)).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => f.Workflow.PrepareHybridAsync([f.Source], "alpha", null!, () => true, Token))
            .Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task RevocationJoinsIgnoringEmbeddingWorkBeforeReleasingSourceOwnership()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var embeddings = new Embeddings { Entered = entered, Release = release };
        using var f = new KnowledgeSourceAnswerTests.Fixture(textOverride: "# Setup\nalpha", embeddings: embeddings);
        var pending = f.Workflow.PrepareHybridAsync([f.Source], "alpha", embeddings.Model, () => f.Eligible, Token);
        await entered.Task.WaitAsync(Token);
        var revocation = f.Manager.RevokeAnswerUsesAsync();
        revocation.IsCompleted.Should().BeFalse();
        f.DisposedSelections.Should().Be(0);
        release.SetResult();
        await FluentActions.Awaiting(() => pending).Should().ThrowAsync<OperationCanceledException>();
        await revocation;
        embeddings.Disposed.Should().BeTrue();
        f.DisposedSelections.Should().Be(1);
        f.ModelCalls.Should().Be(0);
    }

    private sealed class Embeddings : ILocalMarkdownEmbeddings, ILocalMarkdownEmbeddingSession
    {
        internal LocalMarkdownEmbeddingModel Model { get; } = new("synthetic-embedding", new string('a', 64));
        internal List<string> Inputs { get; } = [];
        internal bool Disposed;
        internal Action? AfterGenerate;
        internal TaskCompletionSource? Entered;
        internal TaskCompletionSource? Release;
        private Func<CancellationToken, Task>? validate;
        public Task<IReadOnlyList<LocalMarkdownEmbeddingModel>> ListAsync(CancellationToken token) =>
            Task.FromResult<IReadOnlyList<LocalMarkdownEmbeddingModel>>([Model]);
        public async Task<ILocalMarkdownEmbeddingSession> OpenAsync(LocalMarkdownEmbeddingModel model,
            Func<CancellationToken, Task> validateSource, CancellationToken token)
        {
            model.Should().BeSameAs(Model);
            validate = validateSource;
            await validate(token);
            return this;
        }
        public async Task<ReadOnlyMemory<float>> GenerateAsync(string text, CancellationToken token)
        {
            Inputs.Add(text);
            Entered?.TrySetResult();
            if (Release is not null) { await Release.Task; }
            AfterGenerate?.Invoke();
            await validate!(token);
            return new float[] { 1, 0 };
        }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }
}
