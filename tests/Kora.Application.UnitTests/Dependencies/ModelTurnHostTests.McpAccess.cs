using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.Mcp;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Mcp;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("public")]
    [InlineData("sign-in")]
    [InlineData("invalid-action")]
    [InlineData("decline")]
    [InlineData("source-change")]
    [InlineData("privacy")]
    [InlineData("voice")]
    [InlineData("audit")]
    [InlineData("disabled-sign-out")]
    [InlineData("local-program")]
    public async Task McpAccessRequiresCurrentNativeConsentAndAudit(string scenario)
    {
        using var f = new Fixture(scenario is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        using var activity = f.Root();
        using var source = new McpSource();
        using var policy = new McpReadOnlyPolicy([]);
        var broker = new AccessBroker();
        await using var service = McpService(f, f.Host, source, broker, new(f), policy);
        var action = scenario switch
        {
            "sign-in" => McpAccessAction.SignIn,
            "invalid-action" => (McpAccessAction)int.MaxValue,
            "disabled-sign-out" => McpAccessAction.SignOut,
            _ => McpAccessAction.Check,
        };
        if (scenario is "disabled-sign-out")
        {
            source.Settings = new([], [], [], [], [source.File], []);
        }
        if (scenario is "audit") { f.CancelAudit.FailAt = 0; }
        if (scenario is "local-program")
        { File.WriteAllText(source.File, """{"servers":{"reference":{"command":"local.exe"}}}"""); }
        var prompts = 0;
        Task<string?> Review(McpAccessReview review, CancellationToken token)
        {
            review.Endpoint.Should().Be(source.Account.Destination);
            review.Issuer.Should().BeNull();
            prompts++;
            if (scenario is "source-change") { File.AppendAllText(source.File, " "); }
            if (scenario is "privacy") { f.CanControl = false; }
            return Task.FromResult<string?>(scenario is "decline" ? null : string.Empty);
        }
        var run = () => service.ChangeMcpAccessAsync(source.ServerId, action, Review, () => true, Token);
        switch (scenario)
        {
            case "public":
                (await run()).Should().Be(McpAccessStatus.Public);
                service.ReadMcpAccess(source.ServerId).Should().Be(McpAccessStatus.Public);
                break;
            case "sign-in":
                (await run()).Should().Be(McpAccessStatus.SignedIn);
                f.CancelAudit.Events.Should().OnlyContain(item => item.ActionId == "mcp.access.sign-in");
                break;
            case "invalid-action":
                await run.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("action");
                break;
            case "disabled-sign-out":
                (await run()).Should().Be(McpAccessStatus.Unknown);
                break;
            case "voice": await run.Should().ThrowAsync<McpUnavailableException>(); break;
            case "audit": await run.Should().ThrowAsync<IOException>(); break;
            case "privacy":
            case "decline": await run.Should().ThrowAsync<OperationCanceledException>(); break;
            default: await run.Should().ThrowAsync<InvalidOperationException>(); break;
        }
        prompts.Should().Be(scenario is "public" or "source-change" or "privacy" or "decline" ? 1 : 0);
        broker.Sends.Should().Be(scenario is "public" or "sign-in" ? 1 : 0);
        broker.Deletions.Should().Be(scenario is "disabled-sign-out" ? 1 : 0);
        if (scenario is "voice" or "audit" or "invalid-action") { f.CancelAudit.Events.Should().BeEmpty(); return; }
        f.CancelAudit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, scenario switch
        {
            "public" or "sign-in" or "disabled-sign-out" => SecurityAuditOutcome.Succeeded,
            "privacy" or "decline" => SecurityAuditOutcome.Cancelled,
            _ => SecurityAuditOutcome.Failed,
        });
        f.CancelAudit.Events.Select(item => item.CorrelationId).Distinct().Should().ContainSingle();
        f.CancelAudit.Events.Should().OnlyContain(item => item.TargetId == source.ServerId);
    }

    [Theory]
    [InlineData("inspect")]
    [InlineData("control")]
    [InlineData("configuration")]
    [InlineData("broker")]
    [InlineData("access-management")]
    public async Task McpAccessDoesNotReadOrChangeBrokerStateWithoutItsPrerequisites(string missing)
    {
        using var f = new Fixture
        {
            InspectOverride = missing is not "inspect",
            CanControl = missing is not "control",
        };
        using var activity = f.Root();
        using var source = new McpSource();
        var broker = new AccessBroker { ManagementAvailable = missing is not "access-management" };
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, f.Host, f.Time,
            NullLogger<SessionConversationService>.Instance, cancellationAudit: f.CancelAudit,
            mcpConfiguration: missing is "configuration" ? null : source.Configuration,
            mcpBroker: missing is "broker" ? null : broker);

        service.ReadMcpAccess(source.ServerId).Should().Be(McpAccessStatus.Unavailable);
        var prompts = 0;
        var change = () => service.ChangeMcpAccessAsync(source.ServerId, McpAccessAction.Check, (_, _) =>
        {
            prompts++;
            return Task.FromResult<string?>(string.Empty);
        }, static () => true, Token);
        if (missing is "inspect" or "control")
        {
            await change.Should().ThrowAsync<OperationCanceledException>();
        }
        else
        {
            await change.Should().ThrowAsync<McpUnavailableException>();
        }

        prompts.Should().Be(0);
        broker.StatusReads.Should().Be(0);
        broker.Sends.Should().Be(0);
        broker.Deletions.Should().Be(0);
        f.CancelAudit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task PublicSelectionCannotSubstituteAnotherServerOrReuseASignedInReview()
    {
        using var source = new McpSource();
        var access = McpAccountReference.Public(source.ServerId, source.Account.Destination);
        var descriptor = await source.Configuration.ResolveHttpsAsync(source.ServerId, access, Token);
        descriptor.Identity.Should().NotBe(new McpConnectionIdentity(source.Account));
        var review = new McpReview(McpReviewStage.Connection, descriptor.Identity, "Public access", null, null, null);
        review.NativeText.Should().Contain("Credential-free profile: Public access").And.NotContain("Delegated account:");
        var changedEndpoint = new Uri("https://other.example.com/mcp");
        var changedReview = review with { Endpoint = changedEndpoint };
        changedReview.Account.Should().Be(McpAccountReference.Public(source.ServerId, new(changedEndpoint)));
        changedReview.Identity.Should().NotBe(review.Identity);
        var foreign = McpAccountReference.Public(new string('a', 64), source.Account.Destination);
        await FluentActions.Awaiting(() => source.Configuration.ResolveHttpsAsync(source.ServerId, foreign, Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task McpDiscoveryRechecksServerBoundAccessBeforeSavingChoices(bool isPublic)
    {
        using var f = new Fixture();
        using var activity = f.Root();
        using var source = new McpSource();
        var account = isPublic ? McpAccountReference.Public(source.ServerId, source.Account.Destination)
            : new McpAccountReference(Guid.NewGuid(), new(1), Guid.NewGuid(), source.Account.Destination, source.ServerId);
        var access = new AccessBroker();
        var broker = new CapabilityBroker(account) { Access = access };
        var approvals = new McpApprovals(f);
        await using var service = CapabilityService(f, f.Host, source, broker, approvals);
        var discovery = await service.DiscoverMcpCapabilitiesAsync(new(f.Session, null), source.ServerId,
            account, approvals.Present, static () => true, Token);
        discovery.Items.Should().NotBeEmpty();
        access.Refreshes.Should().Be(isPublic ? 0 : 1);
        broker.Methods.Should().Contain("initialize").And.NotContain("tools/call");
        broker.SignedOut = true;
        await FluentActions.Awaiting(() => service.SaveMcpCapabilitiesAsync(discovery, discovery.Selection,
            false, static () => true, Token)).Should().ThrowAsync<InvalidOperationException>();
        source.Settings.IncludedMcpServerIds.Should().Contain(source.ServerId);
    }

    private sealed class AccessBroker : IMcpConnectionBroker, IMcpAccessBroker
    {
        public IMcpAccessBroker? Access => ManagementAvailable ? this : null;
        internal bool ManagementAvailable { get; init; } = true;
        internal int StatusReads { get; private set; }
        internal int Sends { get; private set; }
        internal int Deletions { get; private set; }
        internal int Refreshes { get; private set; }
        public McpAccessStatus ReadStatus(string serverId, long sourceRevision)
        {
            StatusReads++;
            return McpAccessStatus.Public;
        }
        public async Task<McpAccessStatus> AuthorizeAsync(string serverId, long sourceRevision, McpEndpoint endpoint,
            McpAccessAction action, McpAccessPresenter present, Func<CancellationToken, Task> validate, CancellationToken token)
        {
            await validate(token);
            Sends++;
            return action == McpAccessAction.SignIn ? McpAccessStatus.SignedIn : McpAccessStatus.Public;
        }
        public Task<McpAccessStatus> SignOutAsync(string serverId, CancellationToken token)
        {
            Deletions++;
            return Task.FromResult(McpAccessStatus.Unknown);
        }
        public async Task RefreshAsync(McpAccountReference account, Func<CancellationToken, Task> validate, CancellationToken token)
        {
            await validate(token);
            Refreshes++;
        }
        public Task<IReadOnlyList<McpAccountChoice>> ReadAccountsAsync(CancellationToken token) =>
            throw new InvalidOperationException();
        public Task<IMcpConnection> ConnectAsync(McpAccountReference account, CancellationToken token) =>
            throw new InvalidOperationException();
    }
}
