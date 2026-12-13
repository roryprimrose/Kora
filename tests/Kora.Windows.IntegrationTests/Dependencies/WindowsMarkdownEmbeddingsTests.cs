using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

[Collection("Host tracing")]
public sealed class WindowsMarkdownEmbeddingsTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public WindowsMarkdownEmbeddingsTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SelectedOwnedModelUsesBoundedSdkRequestsWithoutTruncationAndDiscardsVectorsOnDisposal()
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        using var f = new Fixture();
        var choices = await f.Service.ListAsync(Token);
        f.Wire.Paths.Should().BeEmpty();
        var session = await f.Service.OpenAsync(choices.Single(), f.Validate, Token);
        f.Wire.Paths.Should().Equal("/api/show");
        var result = await session.GenerateAsync("authored Markdown", Token);
        result.ToArray().Should().Equal(0.25f, 0.75f);
        f.Wire.Inputs.Should().Equal("authored Markdown");
        f.Validations.Should().BeGreaterThan(1);
        f.Events.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        await session.DisposeAsync();
        result.ToArray().Should().OnlyContain(value => value == 0);
    }

    [Theory]
    [InlineData("remote")]
    [InlineData("text-only")]
    [InlineData("missing-metadata")]
    [InlineData("redirect")]
    [InlineData("forged-choice")]
    [InlineData("stale-choice")]
    [InlineData("changed-runtime")]
    public async Task UnverifiedSelectionsAndCloudModelsNeverReceiveSourceText(string defect)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        using var f = new Fixture();
        var choice = (await f.Service.ListAsync(Token)).Single();
        f.Wire.Defect = defect;
        if (defect is "forged-choice") { choice = new(choice.Name, choice.Digest); }
        if (defect is "stale-choice") { await f.Service.ListAsync(Token); }
        if (defect is "changed-runtime") { f.Runtime.Runtime.Current = false; }
        await FluentActions.Awaiting(() => f.Service.OpenAsync(choice, f.Validate, Token)).Should().ThrowAsync<Exception>();
        f.Wire.Inputs.Should().BeEmpty();
        f.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("revoked-source")]
    [InlineData("changed-after-send")]
    [InlineData("wrong-model")]
    [InlineData("empty-vector")]
    [InlineData("zero-vector")]
    [InlineData("changed-dimensions")]
    [InlineData("missing-token-count")]
    [InlineData("duplicate-field")]
    public async Task FailedEmbeddingCannotReturnVectorsOrReportSuccess(string defect)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        using var f = new Fixture();
        var choice = (await f.Service.ListAsync(Token)).Single();
        await using var session = await f.Service.OpenAsync(choice, f.Validate, Token);
        if (defect is "changed-dimensions") { await session.GenerateAsync("first", Token); f.Events.Clear(); }
        f.Wire.Defect = defect;
        if (defect is "revoked-source") { f.Eligible = false; }
        if (defect is "changed-after-send") { f.Wire.AfterEmbedding = () => f.Runtime.Runtime.Current = false; }
        await FluentActions.Awaiting(() => session.GenerateAsync("second", Token)).Should().ThrowAsync<Exception>();
        f.Events.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
        if (defect is "revoked-source") { f.Wire.Inputs.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData("transport-show")]
    [InlineData("transport-embed")]
    public async Task TransportFailuresUseTheUnavailableIoContractWithoutSuccessfulAudit(string defect)
    {
        using var host = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Request, RequestOrigin.LocalUi);
        using var f = new Fixture();
        var choice = (await f.Service.ListAsync(Token)).Single();
        await using var session = await f.Service.OpenAsync(choice, f.Validate, Token);
        f.Wire.Defect = defect;
        var failure = await FluentActions.Awaiting(() => session.GenerateAsync("authored Markdown", Token))
            .Should().ThrowAsync<IOException>();
        failure.Which.InnerException.Should().BeOfType<HttpRequestException>();
        f.Events.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
        f.Wire.Inputs.Should().BeEmpty();
    }

    private sealed class Fixture : ISecurityAuditLog, IDisposable
    {
        internal WindowsOllamaModelSourceTests.Fixture Runtime { get; } = new();
        internal Wire Wire { get; } = new();
        internal WindowsMarkdownEmbeddings Service { get; }
        internal List<SecurityAuditEvent> Events { get; } = [];
        internal bool Eligible = true;
        internal int Validations;
        internal Fixture()
        {
            Service = new(Runtime.Source, Runtime.Runtime, this, Runtime.Time, () => new HttpClient(Wire, disposeHandler: false));
        }
        internal Task Validate(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Validations++;
            if (!Eligible) { throw new InvalidOperationException("Synthetic source revoked."); }
            return Task.CompletedTask;
        }
        public void Write(SecurityAuditEvent auditEvent) => Events.Add(auditEvent);
        public void Dispose() { Wire.Dispose(); Runtime.Dispose(); }
    }

    private sealed class Wire : HttpMessageHandler
    {
        internal string? Defect;
        internal List<string> Paths { get; } = [];
        internal List<string> Inputs { get; } = [];
        internal Action? AfterEmbedding;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            request.RequestUri!.Host.Should().Be("127.0.0.1");
            request.RequestUri.Port.Should().Be(11434);
            request.Method.Should().Be(HttpMethod.Post);
            request.Headers.Should().BeEmpty();
            var path = request.RequestUri.AbsolutePath;
            Paths.Add(path);
            if (Defect is "transport-show" && path is "/api/show"
                || Defect is "transport-embed" && path is "/api/embed")
            { throw new HttpRequestException("Synthetic transport failure."); }
            using var body = JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(token));
            body.RootElement.GetProperty("model").GetString().Should().Be(WindowsOllamaModelSourceTests.Model);
            string response;
            if (path is "/api/show")
            {
                response = Defect switch
                {
                    "remote" => """{"remote_host":"https://cloud.invalid","details":{"format":"gguf"},"model_info":{"general.architecture":"bert"},"capabilities":["embedding"]}""",
                    "text-only" => """{"details":{"format":"gguf"},"model_info":{"general.architecture":"llama"},"capabilities":["completion"]}""",
                    "missing-metadata" => "{}",
                    _ => """{"details":{"format":"gguf"},"model_info":{"general.architecture":"bert"},"capabilities":["embedding"]}""",
                };
            }
            else
            {
                path.Should().Be("/api/embed");
                body.RootElement.GetProperty("truncate").GetBoolean().Should().BeFalse();
                body.RootElement.GetProperty("keep_alive").GetInt32().Should().Be(0);
                Inputs.Add(body.RootElement.GetProperty("input")[0].GetString()!);
                var name = Defect is "wrong-model" ? "another-model" : WindowsOllamaModelSourceTests.Model;
                var vector = Defect switch
                {
                    "empty-vector" => "[]", "zero-vector" => "[0,0]", "changed-dimensions" => "[1]", _ => "[0.25,0.75]",
                };
                response = $$"""{"model":"{{name}}","embeddings":[{{vector}}],"prompt_eval_count":{{(Defect is "missing-token-count" ? "0" : "4")}}}""";
                if (Defect is "duplicate-field") { response = response[..^1] + ",\"prompt_eval_count\":4}"; }
                AfterEmbedding?.Invoke();
            }
            return new(Defect is "redirect" ? HttpStatusCode.TemporaryRedirect : HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes(response))
                { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } },
            };
        }
    }
}
