using System.Net;
using AwesomeAssertions;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed class CopilotSetupRequestHandlerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("https://api.githubcopilot.com/models")]
    [InlineData("https://api.githubcopilot.com/models/")]
    [InlineData("https://api.githubcopilot.com/v1/models")]
    [InlineData("https://api.enterprise.githubcopilot.com/meta")]
    [InlineData("https://api.enterprise.githubcopilot.com/models")]
    [InlineData("https://API.business.githubcopilot.com/models")]
    public async Task Only_the_model_catalogue_is_forwarded_during_account_setup(string url)
    {
        using var network = new Network();
        using var http = new HttpClient(network);
        var refusals = new List<string>();
        var handler = new CopilotSetupRequestHandler(http, (method, host, reason) => refusals.Add(method + " " + host + " " + reason));
        using var request = Catalogue(url);

        using var response = await handler.SendSetupAsync(request, request.RequestUri!.AbsoluteUri, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        network.Sent.Should().ContainSingle().Which.Should().Be("GET " + new Uri(url).AbsoluteUri + " close=True auth=Bearer");
        refusals.Should().BeEmpty();
    }

    [Theory]
    [InlineData("POST", "https://api.githubcopilot.com/chat/completions", "POST api.githubcopilot.com method")]
    [InlineData("POST", "https://api.githubcopilot.com/responses", "POST api.githubcopilot.com method")]
    [InlineData("GET", "https://api.githubcopilot.com/models?filter=x", "GET api.githubcopilot.com query")]
    [InlineData("GET", "https://api.githubcopilot.com/models#x", "GET api.githubcopilot.com query")]
    [InlineData("GET", "https://evil.example/models", "GET evil.example host")]
    [InlineData("GET", "http://api.githubcopilot.com/models", "GET api.githubcopilot.com scheme")]
    [InlineData("GET", "https://api.githubcopilot.com:8443/models", "GET api.githubcopilot.com port")]
    [InlineData("GET", "https://user@api.githubcopilot.com/models", "GET api.githubcopilot.com user-info")]
    [InlineData("GET", "https://api.githubcopilot.com/models/gpt-4", "GET api.githubcopilot.com path /models/{x}")]
    [InlineData("GET", "https://api.githubcopilot.com/v1/models/extra", "GET api.githubcopilot.com path /v1/models/extra")]
    [InlineData("GET", "https://api.githubcopilot.com/modelsx", "GET api.githubcopilot.com path /modelsx")]
    [InlineData("GET", "https://api.githubcopilot.com/meta/", "GET api.githubcopilot.com path /meta/")]
    [InlineData("GET", "https://api.githubcopilot.com/v1/meta", "GET api.githubcopilot.com path /v1/meta")]
    [InlineData("POST", "https://api.githubcopilot.com/meta", "POST api.githubcopilot.com method")]
    public async Task Inference_and_any_other_request_is_refused_without_a_network_send(string method, string url, string logged)
    {
        using var network = new Network();
        using var http = new HttpClient(network);
        var refusals = new List<string>();
        var handler = new CopilotSetupRequestHandler(http, (verb, host, reason) => refusals.Add(verb + " " + host + " " + reason));
        using var request = Catalogue(url);
        request.Method = new HttpMethod(method);

        var send = () => handler.SendSetupAsync(request, request.RequestUri!.AbsoluteUri, Token);

        await send.Should().ThrowAsync<NotSupportedException>();
        network.Sent.Should().BeEmpty();
        refusals.Should().Equal(logged);
    }

    [Theory]
    [InlineData("body", "body")]
    [InlineData("cookie", "credential-header")]
    [InlineData("proxy", "credential-header")]
    [InlineData("no-auth", "authorization")]
    [InlineData("basic-auth", "authorization")]
    [InlineData("url-mismatch", "url-mismatch")]
    [InlineData("relative", "uri")]
    public async Task Catalogue_shaped_requests_that_carry_more_than_a_bearer_token_are_refused(string variant, string reason)
    {
        using var network = new Network();
        using var http = new HttpClient(network);
        var refusals = new List<string>();
        var handler = new CopilotSetupRequestHandler(http, (_, _, refusal) => refusals.Add(refusal));
        using var request = Catalogue("https://api.githubcopilot.com/models");
        var url = request.RequestUri!.AbsoluteUri;
        switch (variant)
        {
            case "body": request.Content = new StringContent("{}"); break;
            case "cookie": request.Headers.Add("Cookie", "session=1"); break;
            case "proxy": request.Headers.Add("Proxy-Authorization", "Basic x"); break;
            case "no-auth": request.Headers.Authorization = null; break;
            case "basic-auth": request.Headers.Authorization = new("Basic", "x"); break;
            case "relative": request.RequestUri = new Uri("/models", UriKind.Relative); break;
            default: url = "https://api.githubcopilot.com/other"; break;
        }

        await FluentActions.Awaiting(() => handler.SendSetupAsync(request, url, Token)).Should().ThrowAsync<NotSupportedException>();
        network.Sent.Should().BeEmpty();
        refusals.Should().Equal(reason);
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/v2/Models/", "/v2/models/")]
    [InlineData("/models/gpt-4.1/policy", "/models/{x}/policy")]
    [InlineData("/copilot_internal/user", "/copilot_internal/user")]
    [InlineData("/users/octocat2_contoso/models", "/users/{x}/models")]
    [InlineData("/a1/b.c/d/e/f/g/h/i/j", "/{x}/{x}/d/e/f/g/h/i/…")]
    public void Route_template_keeps_api_words_and_drops_identifiers(string path, string template) =>
        CopilotSetupRequestHandler.RouteTemplate(path).Should().Be(template);

    [Fact]
    public async Task Empty_body_is_allowed_but_cancelled_setup_sends_nothing()
    {
        using var network = new Network();
        using var http = new HttpClient(network);
        var handler = new CopilotSetupRequestHandler(http);
        using var empty = Catalogue("https://api.githubcopilot.com/models");
        empty.Content = new ByteArrayContent([]);
        using var response = await handler.SendSetupAsync(empty, empty.RequestUri!.AbsoluteUri, Token);
        network.Sent.Should().ContainSingle();

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var request = Catalogue("https://api.githubcopilot.com/models");
        await FluentActions.Awaiting(() => handler.SendSetupAsync(request, request.RequestUri!.AbsoluteUri, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        network.Sent.Should().ContainSingle();
    }

    private static HttpRequestMessage Catalogue(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new("Bearer", "synthetic-credential");
        return request;
    }

    private sealed class Network : HttpMessageHandler
    {
        public List<string> Sent { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Add(request.Method + " " + request.RequestUri!.AbsoluteUri + " close=" + request.Headers.ConnectionClose
                + " auth=" + request.Headers.Authorization?.Scheme);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":[]}") });
        }
    }
}
