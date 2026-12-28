using System.Buffers.Text;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Kora.Core.Mcp;
using Kora.Windows.Mcp;

namespace Kora.Windows.IntegrationTests;

public sealed class McpOAuthClientTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("127.0.0.1:50123", "state=expected", true)]
    [InlineData("127.0.0.1:50124", "state=expected", false)]
    [InlineData("127.0.0.1:50123", "state=other", false)]
    [InlineData("127.0.0.1:50123", "state=expected&state=other", false)]
    [InlineData("127.0.0.1:50123\r\nHost: other.example", "state=expected", false)]
    public async Task LoopbackRequiresExactHostAndStateAndNeverReflectsTheCode(string host, string query, bool accepted)
    {
        using var stream = new MemoryStream();
        var request = Encoding.ASCII.GetBytes($"GET /callback?code=private-code&{query} HTTP/1.1\r\nHost: {host}\r\n\r\n");
        await stream.WriteAsync(request, Token);
        stream.Position = 0;
        var callback = await McpOAuthLoopback.HandleAsync(stream, "127.0.0.1:50123", "expected", Token);
        if (accepted)
        {
            callback!.Code.Should().Be("private-code");
            callback.ToString().Should().NotContain("private-code");
        }
        else { callback.Should().BeNull(); }
        Encoding.ASCII.GetString(stream.ToArray().AsSpan(request.Length)).Should()
            .StartWith(accepted ? "HTTP/1.1 200" : "HTTP/1.1 400").And.NotContain("private-code");
    }

    [Fact]
    public async Task Pre_registered_sign_in_reviews_before_issuer_traffic_and_binds_pkce_state_and_resource()
    {
        var f = new McpOAuthFixture();
        var challenge = "Bearer resource_metadata=\"https://mcp.example.com/.well-known/oauth-protected-resource/mcp\", scope=\"files:read\"";
        var tokens = await f.Client.SignInAsync(f.Endpoint, challenge, f.Present("public-client"), f.Validate, Token);

        tokens.Should().Be(new McpOAuthTokens("access-1", "refresh-1", f.Now.AddSeconds(3600), "public-client",
            McpOAuthFixture.Issuer, new Uri("https://login.example.net/tenant/token")));
        f.Reviews.Should().ContainSingle().Which.Should().Be(new McpAccessReview(f.Endpoint, McpOAuthFixture.Issuer, "files:read"));
        f.Events.Should().Equal(
            "send GET https://mcp.example.com/.well-known/oauth-protected-resource/mcp",
            "review",
            "send GET https://login.example.net/.well-known/oauth-authorization-server/tenant",
            "browser",
            "send POST https://login.example.net/tenant/token");
        f.HandlerOrigins.Should().Equal("https://mcp.example.com/", "https://login.example.net/");
        f.Validations.Should().BeGreaterThanOrEqualTo(7);

        var authorization = McpOAuthFixture.Form(f.Browsed.Single().Query.TrimStart('?'));
        authorization["response_type"].Should().Be("code");
        authorization["client_id"].Should().Be("public-client");
        authorization["redirect_uri"].Should().Be(McpOAuthFixture.Redirect);
        authorization["code_challenge_method"].Should().Be("S256");
        authorization["resource"].Should().Be("https://mcp.example.com/mcp");
        authorization["scope"].Should().Be("files:read");
        f.Browsed.Single().GetLeftPart(UriPartial.Path).Should().Be("https://login.example.net/tenant/authorize");
        var exchange = McpOAuthFixture.Form(f.Bodies["POST https://login.example.net/tenant/token"]);
        exchange["grant_type"].Should().Be("authorization_code");
        exchange["code"].Should().Be("auth-code");
        exchange["redirect_uri"].Should().Be(McpOAuthFixture.Redirect);
        exchange["resource"].Should().Be("https://mcp.example.com/mcp");
        Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(exchange["code_verifier"])))
            .Should().Be(authorization["code_challenge"]);
        f.ListenerDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task Empty_review_answer_registers_a_public_client_with_the_exact_redirect()
    {
        var f = new McpOAuthFixture();
        var tokens = await f.Client.SignInAsync(f.Endpoint, null, f.Present(string.Empty), f.Validate, Token);

        tokens.ClientId.Should().Be("registered-client");
        f.Reviews.Should().ContainSingle().Which.Scopes.Should().Be("mcp:tools mcp:read");
        f.Events.Should().ContainInOrder("review", "send POST https://login.example.net/tenant/register", "browser");
        f.Bodies["POST https://login.example.net/tenant/register"].Should().Contain("\"token_endpoint_auth_method\":\"none\"")
            .And.Contain($"\"redirect_uris\":[\"{McpOAuthFixture.Redirect}\"]");
        McpOAuthFixture.Form(f.Browsed.Single().Query.TrimStart('?'))["client_id"].Should().Be("registered-client");
    }

    [Fact]
    public async Task Cancelled_review_stops_before_issuer_registration_or_browser()
    {
        var f = new McpOAuthFixture();
        await FluentActions.Awaiting(() => f.Client.SignInAsync(f.Endpoint, null, f.Present(null), f.Validate, Token))
            .Should().ThrowAsync<OperationCanceledException>();
        f.Events.Should().Equal("send GET https://mcp.example.com/.well-known/oauth-protected-resource/mcp", "review");
        f.HandlerOrigins.Should().Equal("https://mcp.example.com/");
        f.Browsed.Should().BeEmpty();
    }

    [Fact]
    public async Task Cross_origin_resource_metadata_is_rejected_before_any_request()
    {
        var f = new McpOAuthFixture();
        await FluentActions.Awaiting(() => f.Client.SignInAsync(f.Endpoint,
                "Bearer resource_metadata=\"https://evil.example.org/.well-known/oauth-protected-resource\"",
                f.Present("public-client"), f.Validate, Token))
            .Should().ThrowAsync<InvalidDataException>();
        f.Events.Should().BeEmpty();
        f.HandlerOrigins.Should().BeEmpty();
    }

    [Theory]
    [InlineData("resource-mismatch", typeof(InvalidDataException), false)]
    [InlineData("cross-origin-token", typeof(InvalidDataException), true)]
    [InlineData("no-pkce", typeof(InvalidOperationException), true)]
    public async Task Unsafe_metadata_fails_closed_without_opening_the_browser(string defect, Type expected, bool reviewed)
    {
        var f = new McpOAuthFixture { Defect = defect };
        var thrown = await FluentActions.Awaiting(() => f.Client.SignInAsync(f.Endpoint, null, f.Present("public-client"), f.Validate, Token))
            .Should().ThrowAsync<Exception>();
        thrown.Which.Should().BeOfType(expected);
        f.Reviews.Should().HaveCount(reviewed ? 1 : 0);
        f.Browsed.Should().BeEmpty();
        f.Events.Should().NotContain(item => item.StartsWith("send POST", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("denied", typeof(InvalidOperationException))]
    [InlineData("wrong-issuer", typeof(InvalidDataException))]
    public async Task Unsuccessful_callback_never_exchanges_a_code(string callback, Type expected)
    {
        var f = new McpOAuthFixture { Callback = callback };
        var thrown = await FluentActions.Awaiting(() => f.Client.SignInAsync(f.Endpoint, null, f.Present("public-client"), f.Validate, Token))
            .Should().ThrowAsync<Exception>();
        thrown.Which.Should().BeOfType(expected);
        f.Events.Should().Contain("browser").And.NotContain("send POST https://login.example.net/tenant/token");
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(7, true)]
    public async Task Withdrawn_authority_after_review_stops_before_issuer_resolution_or_browser(int failAt, bool issuerResolved)
    {
        var f = new McpOAuthFixture { FailValidationAt = failAt };
        await FluentActions.Awaiting(() => f.Client.SignInAsync(f.Endpoint, null, f.Present("public-client"), f.Validate, Token))
            .Should().ThrowAsync<OperationCanceledException>();
        f.Reviews.Should().ContainSingle();
        f.HandlerOrigins.Should().HaveCount(issuerResolved ? 2 : 1).And.StartWith("https://mcp.example.com/");
        f.Browsed.Should().BeEmpty();
        f.Events.Should().NotContain("send POST https://login.example.net/tenant/token");
    }

    [Fact]
    public async Task Socket_failure_while_resolving_the_issuer_becomes_a_sanitized_io_error()
    {
        var f = new McpOAuthFixture { FailHandlerFor = "https://login.example.net/" };
        var thrown = await FluentActions.Awaiting(() => f.Client.SignInAsync(f.Endpoint, null, f.Present("public-client"), f.Validate, Token))
            .Should().ThrowAsync<IOException>();
        thrown.Which.InnerException.Should().BeNull();
        thrown.Which.Message.Should().NotContain("login.example.net");
        f.Browsed.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refresh_binds_resource_and_keeps_or_rotates_the_refresh_token(bool rotates)
    {
        var f = new McpOAuthFixture { RefreshRotates = rotates };
        var refreshed = await f.Client.RefreshAsync(f.Endpoint, f.Saved, f.Validate, Token);

        refreshed.Should().Be(f.Saved with
        {
            AccessToken = "access-2",
            RefreshToken = rotates ? "refresh-2" : "refresh-1",
            ExpiresAt = f.Now.AddSeconds(600),
        });
        var form = McpOAuthFixture.Form(f.Bodies["POST https://login.example.net/tenant/token"]);
        form["grant_type"].Should().Be("refresh_token");
        form["refresh_token"].Should().Be("refresh-1");
        form["client_id"].Should().Be("public-client");
        form["resource"].Should().Be("https://mcp.example.com/mcp");
        f.Events.Should().Equal("send POST https://login.example.net/tenant/token");
        f.Validations.Should().Be(3);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, typeof(InvalidOperationException))]
    [InlineData(HttpStatusCode.ServiceUnavailable, typeof(IOException))]
    public async Task Refresh_errors_are_typed_and_sanitized(HttpStatusCode status, Type expected)
    {
        var f = new McpOAuthFixture { RefreshStatus = status };
        var thrown = await FluentActions.Awaiting(() => f.Client.RefreshAsync(f.Endpoint, f.Saved, f.Validate, Token))
            .Should().ThrowAsync<Exception>();
        thrown.Which.Should().BeOfType(expected);
        thrown.Which.Message.Should().NotContain("refresh-1").And.NotContain("secret-detail");
    }

    [Fact]
    public async Task Refresh_without_a_refresh_token_or_after_cancellation_sends_nothing()
    {
        var f = new McpOAuthFixture();
        await FluentActions.Awaiting(() => f.Client.RefreshAsync(f.Endpoint, f.Saved with { RefreshToken = null }, f.Validate, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await FluentActions.Awaiting(() => f.Client.RefreshAsync(f.Endpoint, f.Saved, f.Validate, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        f.Events.Should().BeEmpty();
        f.Validations.Should().Be(0);
    }

    private sealed class McpOAuthFixture
    {
        internal const string Redirect = "http://127.0.0.1:49152/callback";
        internal static readonly Uri Issuer = new("https://login.example.net/tenant");
        private readonly FakeTime time = new();
        private readonly TaskCompletionSource<McpOAuthCallback> callback = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal McpOAuthFixture() => Client = new McpOAuthClient(CreateHandlerAsync, OpenBrowserAsync, () => new Listener(this), time);

        internal McpOAuthClient Client { get; }
        internal McpEndpoint Endpoint { get; } = new(new Uri("https://mcp.example.com/mcp"));
        internal DateTimeOffset Now => time.GetUtcNow();
        internal string? Defect { get; init; }
        internal string? Callback { get; init; }
        internal int FailValidationAt { get; init; } = int.MaxValue;
        internal string? FailHandlerFor { get; init; }
        internal bool RefreshRotates { get; init; } = true;
        internal HttpStatusCode RefreshStatus { get; init; } = HttpStatusCode.OK;
        internal List<string> Events { get; } = [];
        internal List<string> HandlerOrigins { get; } = [];
        internal List<McpAccessReview> Reviews { get; } = [];
        internal List<Uri> Browsed { get; } = [];
        internal Dictionary<string, string> Bodies { get; } = new(StringComparer.Ordinal);
        internal int Validations { get; private set; }
        internal bool ListenerDisposed { get; private set; }

        internal McpOAuthTokens Saved => new("access-1", "refresh-1", Now, "public-client", Issuer,
            new Uri("https://login.example.net/tenant/token"));

        internal McpAccessPresenter Present(string? answer) => (review, token) =>
        {
            token.ThrowIfCancellationRequested();
            Events.Add("review");
            Reviews.Add(review);
            return Task.FromResult(answer);
        };

        internal Task Validate(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (++Validations >= FailValidationAt) { throw new OperationCanceledException("Synthetic withdrawal."); }
            return Task.CompletedTask;
        }

        internal static Dictionary<string, string> Form(string text) => text.Split('&').Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => Decode(pair[0]), pair => Decode(pair[1]), StringComparer.Ordinal);

        private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));

        private Task<HttpMessageHandler> CreateHandlerAsync(McpEndpoint origin, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            HandlerOrigins.Add(origin.Address.AbsoluteUri);
            if (string.Equals(origin.Address.AbsoluteUri, FailHandlerFor, StringComparison.Ordinal))
            { throw new SocketException((int)SocketError.HostNotFound); }
            return Task.FromResult<HttpMessageHandler>(new Handler(this));
        }

        private Task OpenBrowserAsync(Uri address, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Events.Add("browser");
            Browsed.Add(address);
            var state = Form(address.Query.TrimStart('?'))["state"];
            callback.SetResult(Callback switch
            {
                "denied" => new McpOAuthCallback(null, "access_denied", Issuer.AbsoluteUri),
                "wrong-issuer" => new McpOAuthCallback("auth-code", null, "https://other.example.net/"),
                _ => new McpOAuthCallback("auth-code", null, Issuer.AbsoluteUri),
            });
            state.Should().NotBeNullOrEmpty();
            return Task.CompletedTask;
        }

        private HttpResponseMessage Respond(string key) => key switch
        {
            "GET https://mcp.example.com/.well-known/oauth-protected-resource/mcp" => Json($$"""
                {"resource":"{{(Defect is "resource-mismatch" ? "https://mcp.example.com/other" : "https://mcp.example.com/mcp")}}",
                 "authorization_servers":["https://login.example.net/tenant"],"scopes_supported":["mcp:tools","mcp:read"]}
                """),
            "GET https://login.example.net/.well-known/oauth-authorization-server/tenant" => Json($$"""
                {"issuer":"https://login.example.net/tenant","authorization_endpoint":"https://login.example.net/tenant/authorize",
                 "token_endpoint":"{{(Defect is "cross-origin-token" ? "https://tokens.example.org/token" : "https://login.example.net/tenant/token")}}",
                 "registration_endpoint":"https://login.example.net/tenant/register","response_types_supported":["code"],
                 "code_challenge_methods_supported":{{(Defect is "no-pkce" ? "[\"plain\"]" : "[\"S256\"]")}},
                 "authorization_response_iss_parameter_supported":true}
                """),
            "POST https://login.example.net/tenant/register" => Json("""{"client_id":"registered-client","token_endpoint_auth_method":"none"}""",
                HttpStatusCode.Created),
            "POST https://login.example.net/tenant/token" when Bodies[key].Contains("grant_type=refresh_token", StringComparison.Ordinal) =>
                RefreshStatus == HttpStatusCode.OK
                    ? Json(RefreshRotates
                        ? """{"access_token":"access-2","token_type":"bearer","expires_in":600,"refresh_token":"refresh-2"}"""
                        : """{"access_token":"access-2","token_type":"Bearer","expires_in":"600"}""")
                    : Json("""{"error":"invalid_grant","error_description":"secret-detail"}""", RefreshStatus),
            "POST https://login.example.net/tenant/token" =>
                Json("""{"access_token":"access-1","token_type":"Bearer","expires_in":3600,"refresh_token":"refresh-1"}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        private sealed class Handler(McpOAuthFixture owner) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var key = $"{request.Method} {request.RequestUri!.AbsoluteUri}";
                owner.Events.Add("send " + key);
                request.Version.Should().Be(HttpVersion.Version11);
                if (request.Content is not null)
                { owner.Bodies[key] = await request.Content.ReadAsStringAsync(cancellationToken); }
                return owner.Respond(key);
            }
        }

        private sealed class Listener(McpOAuthFixture owner) : IMcpOAuthCallbackListener
        {
            public Uri RedirectUri { get; } = new(Redirect);

            public Task<McpOAuthCallback> ReceiveAsync(string state, CancellationToken token) => owner.callback.Task.WaitAsync(token);

            public void Dispose() => owner.ListenerDisposed = true;
        }

        private sealed class FakeTime : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero);
        }
    }
}
