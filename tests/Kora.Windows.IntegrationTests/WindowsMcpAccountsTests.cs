using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Auditing;
using Kora.Core.Mcp;
using Kora.Windows.Mcp;

namespace Kora.Windows.IntegrationTests;

public sealed class WindowsMcpAccountsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly string Id = new('a', 64);
    private static readonly string Other = new('b', 64);
    private static readonly McpEndpoint Endpoint = new(new("https://server.example/mcp"));
    private static Task Validate(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task OnlyValidatedInitializationOffersPublicAccessAndLaterChallengeStopsWithoutRetry()
    {
        var f = new Fixture();
        (await f.Accounts.ReadAccountsAsync(Token)).Should().BeEmpty();
        f.Sent.Should().BeEmpty();
        (await f.Check()).Should().Be(McpAccessStatus.Public);
        f.Sent.Should().Equal(("initialize", (string?)null));
        f.Accounts.ReadStatus(Id, 2).Should().Be(McpAccessStatus.Unknown);
        var choice = (await f.Accounts.ReadAccountsAsync(Token)).Should().ContainSingle().Which;
        choice.Reference.IsPublic.Should().BeTrue();
        (await f.Broker.ReadServerAccountsAsync(Other, Token)).Should().BeEmpty();
        await using var connection = await f.Broker.ConnectAsync(choice.Reference, Token);
        await connection.InitializeAsync(Token);
        f.Sent.Should().Equal(("initialize", (string?)null), ("initialize", null), ("notifications/initialized", null));
        f.Reply = HttpStatusCode.Unauthorized;
        await FluentActions.Awaiting(() => connection.ListAsync(McpCapabilityKind.Tool, null, Token))
            .Should().ThrowAsync<InvalidDataException>();
        f.Sent.Should().HaveCount(4);
        f.Sent.Last().Should().Be(("tools/list", (string?)null));
        f.Accounts.ReadStatus(Id, 1).Should().Be(McpAccessStatus.SignInRequired);
        (await f.Accounts.ReadAccountsAsync(Token)).Should().BeEmpty();
        f.SignIns.Should().Be(0);
        await FluentActions.Awaiting(() => f.Broker.ConnectAsync(choice.Reference, Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("invalid-initialization")]
    [InlineData("redirect")]
    [InlineData("basic")]
    [InlineData("forbidden")]
    public async Task UnverifiedResponsesNeverProducePublicAccess(string scenario)
    {
        var f = new Fixture();
        if (scenario is "invalid-initialization") { f.Initialization = "{}"; }
        if (scenario is "redirect") { f.Reply = HttpStatusCode.Redirect; }
        if (scenario is "basic" or "forbidden")
        {
            f.Reply = scenario is "basic" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
            f.Challenge = scenario is "basic" ? "Basic" : null;
            (await f.Check()).Should().Be(McpAccessStatus.Unsupported);
        }
        else { await FluentActions.Awaiting(() => f.Check()).Should().ThrowAsync<InvalidDataException>(); }
        (await f.Accounts.ReadAccountsAsync(Token)).Should().BeEmpty();
        await FluentActions.Awaiting(() => f.SignIn()).Should().ThrowAsync<InvalidOperationException>();
        f.Sent.Should().ContainSingle();
        f.SignIns.Should().Be(0);
    }

    [Fact]
    public async Task StoredSignInIsBoundToServerAndDestinationAndReplacedOnlyByExplicitNewConsent()
    {
        var f = new Fixture { Reply = HttpStatusCode.Unauthorized };
        (await f.Check()).Should().Be(McpAccessStatus.SignInRequired);
        await FluentActions.Awaiting(() => f.SignIn(2)).Should().ThrowAsync<InvalidOperationException>();
        (await f.SignIn()).Should().Be(McpAccessStatus.SignedIn);
        var first = (await f.Accounts.ReadAccountsAsync(Token)).Single().Reference;
        var restored = f.CreateAccounts();
        (await restored.ReadAccountsAsync(Token)).Single().Reference.Should().Be(first);
        await FluentActions.Awaiting(() => f.Check()).Should().ThrowAsync<InvalidOperationException>();
        var other = new McpAccountReference(first.AccountId, first.Revision, first.SecretReference, Endpoint, Other);
        var rebound = new McpAccountReference(first.AccountId, first.Revision, first.SecretReference,
            new(new("https://server.example/other")), Id);
        foreach (var invalid in new[] { other, rebound, McpAccountReference.Public(Id, Endpoint) })
        {
            await FluentActions.Awaiting(() => f.Broker.ConnectAsync(invalid, Token)).Should().ThrowAsync<InvalidOperationException>();
        }
        await using var connection = await f.Broker.ConnectAsync(first, Token);
        await FluentActions.Awaiting(() => connection.InitializeAsync(Token)).Should().ThrowAsync<InvalidDataException>();
        f.Sent.Should().Equal(("initialize", (string?)null), ("initialize", "Bearer access"));
        f.Accounts.ReadStatus(Id, 1).Should().Be(McpAccessStatus.SignInExpired);
        (await f.Accounts.ReadAccountsAsync(Token)).Should().BeEmpty();
        (await f.Accounts.SignOutAsync(Id, Token)).Should().Be(McpAccessStatus.SignInRequired);
        connection.AdmissionWithdrawn.IsCancellationRequested.Should().BeTrue();
        f.Stored.Should().BeNull();
        await f.SignIn();
        (await f.Accounts.ReadAccountsAsync(Token)).Single().Reference.Should().NotBe(first);
        f.SignIns.Should().Be(2);
        f.Sent.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("rotate")]
    [InlineData("failure")]
    [InlineData("logout-during-refresh")]
    public async Task RefreshIsAuditedAndCannotRestoreSignedOutAccess(string scenario)
    {
        var f = new Fixture { Stored = new(Id, Endpoint.Address, Guid.NewGuid(), Guid.NewGuid(),
            Fixture.Tokens with { ExpiresAt = DateTimeOffset.UnixEpoch }) };
        var choice = (await f.Accounts.ReadAccountsAsync(Token)).Single().Reference;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource<McpOAuthTokens>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Refresh = () => { started.SetResult(); return finish.Task; };
        var refresh = f.Accounts.RefreshAsync(choice, Validate, Token);
        await started.Task.WaitAsync(Token);
        if (scenario is "logout-during-refresh") { await f.Accounts.SignOutAsync(Id, Token); }
        if (scenario is "failure") { finish.SetException(new IOException("Refresh refused.")); }
        else { finish.SetResult(Fixture.Tokens with { AccessToken = "new", RefreshToken = "rotated" }); }
        if (scenario is "rotate")
        {
            await refresh;
            f.Stored!.Tokens.RefreshToken.Should().Be("rotated");
            await using var connection = await f.Broker.ConnectAsync(choice, Token);
            await connection.InitializeAsync(Token);
            f.Sent.Select(item => item.Authorization).Should().Equal("Bearer new", "Bearer new");
        }
        else
        {
            if (scenario is "failure")
            {
                await FluentActions.Awaiting(() => refresh).Should().ThrowAsync<IOException>();
                f.Accounts.ReadStatus(Id, 1).Should().Be(McpAccessStatus.SignInExpired);
                await f.Accounts.SignOutAsync(Id, Token);
            }
            else { await FluentActions.Awaiting(() => refresh).Should().ThrowAsync<OperationCanceledException>(); }
            f.Stored.Should().BeNull();
            f.Writes.Should().Be(0);
            (await f.Accounts.ReadAccountsAsync(Token)).Should().BeEmpty();
            f.Sent.Should().BeEmpty();
        }
        f.Outcomes.Should().Equal(SecurityAuditOutcome.Requested, scenario switch
        {
            "rotate" => SecurityAuditOutcome.Succeeded,
            "failure" => SecurityAuditOutcome.Failed,
            _ => SecurityAuditOutcome.Cancelled,
        });
    }

    private sealed class Fixture : IMcpCredentialStore, IMcpOAuthClient, ISecurityAuditLog
    {
        internal static McpOAuthTokens Tokens => new("access", "refresh", DateTimeOffset.MaxValue,
            "public-client", new("https://auth.example"), new("https://auth.example/token"));
        internal McpStoredCredential? Stored { get; set; }
        internal int SignIns { get; private set; }
        internal int Writes { get; private set; }
        internal List<SecurityAuditOutcome> Outcomes { get; } = [];
        internal List<(string Method, string? Authorization)> Sent { get; } = [];
        internal Func<Task<McpOAuthTokens>>? Refresh { get; set; }
        internal HttpStatusCode Reply { get; set; } = HttpStatusCode.OK;
        internal string? Challenge { get; set; } = "Bearer scope=\"example.read\"";
        internal string Initialization { get; set; } = McpTransportFixture.Initialization;
        internal WindowsMcpAccounts Accounts { get; }
        internal WindowsMcpConnectionBroker Broker { get; }
        internal Fixture()
        {
            Accounts = CreateAccounts();
            Broker = new(Accounts, (_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }), (_, _) => new Handler(this));
        }
        internal WindowsMcpAccounts CreateAccounts() => new(this, this, () => [(Id, 1L), (Other, 1L)],
            (_, _) => Task.FromResult<HttpMessageHandler>(new Handler(this)), this, TimeProvider.System);
        internal Task<McpAccessStatus> Check() => Accounts.AuthorizeAsync(Id, 1, Endpoint, McpAccessAction.Check,
            (_, _) => throw new InvalidOperationException(), Validate, Token);
        internal Task<McpAccessStatus> SignIn(long revision = 1) => Accounts.AuthorizeAsync(Id, revision, Endpoint,
            McpAccessAction.SignIn, (_, _) => Task.FromResult<string?>("public-client"), Validate, Token);
        public bool Exists(string serverId) => Read(serverId) is not null;
        public McpStoredCredential? Read(string serverId) =>
            string.Equals(Stored?.ServerId, serverId, StringComparison.Ordinal) ? Stored : null;
        public void Write(McpStoredCredential credential) { Stored = credential; Writes++; }
        public void Delete(string serverId) { if (Exists(serverId)) { Stored = null; } }
        public void Write(SecurityAuditEvent auditEvent) => Outcomes.Add(auditEvent.Outcome);
        public async Task<McpOAuthTokens> SignInAsync(McpEndpoint endpoint, string? challenge, McpAccessPresenter present,
            Func<CancellationToken, Task> validate, CancellationToken token)
        {
            challenge.Should().Be(Challenge);
            (await present(new(endpoint, Tokens.Issuer), token)).Should().Be(Tokens.ClientId);
            SignIns++;
            return Tokens;
        }
        public Task<McpOAuthTokens> RefreshAsync(McpEndpoint endpoint, McpOAuthTokens previous,
            Func<CancellationToken, Task> validate, CancellationToken token) => Refresh!();

        private sealed class Handler(Fixture f) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                request.RequestUri.Should().Be(Endpoint.Address);
                using var body = JsonDocument.Parse(await request.Content!.ReadAsByteArrayAsync(cancellationToken));
                var method = body.RootElement.GetProperty("method").GetString()!;
                f.Sent.Add((method, request.Headers.Authorization?.ToString()));
                if (method is "notifications/initialized") { return new(HttpStatusCode.Accepted); }
                var response = McpTransportFixture.Json(f.Initialization, f.Reply);
                if (f.Reply == HttpStatusCode.Unauthorized && f.Challenge is not null)
                { response.Headers.WwwAuthenticate.ParseAdd(f.Challenge); }
                return response;
            }
        }
    }
}
