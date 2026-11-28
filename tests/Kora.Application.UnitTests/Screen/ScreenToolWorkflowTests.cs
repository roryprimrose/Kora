using AwesomeAssertions;

using Kora.Application.Screen;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Screen;

[Collection("Host tracing")]
public sealed class ScreenToolWorkflowTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<CapabilityReply> Invoke(ScreenToolHarness h, string id, string input = "{}",
        Func<bool>? current = null, HostRequest? provenance = null, CancellationToken? token = null,
        ModelTurnLifetime? lifetime = null) =>
        h.Workflow.InvokeAsync(h.Provenance(request: provenance), lifetime ?? h.Lifetime, id, input, current ?? (() => true),
            token ?? Token).AsTask();

    private static void AssertAudits(ScreenToolHarness h, string id, SecurityAuditOutcome terminal,
        SecurityAuditInitiator initiator = SecurityAuditInitiator.LocalUser)
    {
        h.Audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, terminal);
        h.Audits.Should().OnlyContain(item => item.CorrelationId == h.Audits[0].CorrelationId
            && item.Category == SecurityAuditCategory.ProtectedOperation && item.ActionId == ScreenTools.GrantActionId(id)
            && item.TargetId == h.Request.TaskId.Value.ToString("D") && item.Initiator == initiator);
    }

    [Fact]
    public async Task UnknownToolIsDeniedWithoutAuditOrPermission()
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        var reply = await Invoke(h, ReadOnlyCapabilityCatalog.Version);
        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Denied, "screen-tool-unknown"));
        h.Audits.Should().BeEmpty();
        h.Proposals.Should().BeEmpty();
    }

    [Theory]
    [InlineData(ScreenTools.Capture, """{"target":"desktop"}""", "invalid-screen-capture-target")]
    [InlineData(ScreenTools.Applications, """{"count":0}""", "invalid-inventory-query")]
    [InlineData(ScreenTools.Monitors, """{"x":1}""", "unknown-input-field")]
    [InlineData(ScreenTools.Processes, "[]", "invalid-input")]
    [InlineData(ScreenTools.Services, """{"offset":1,"offset":2}""", "duplicate-input-field")]
    public async Task InvalidInputIsDeniedBeforeAuditPermissionOrNativeAccess(string id, string input, string reason)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.UseMonitors();
        h.UseInventory();
        var reply = await Invoke(h, id, input);
        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Denied, reason));
        h.Audits.Should().BeEmpty();
        h.Proposals.Should().BeEmpty();
        h.Capture.Calls.Should().Be(0);
        h.Inventory.Reads.Should().Be(0);
    }

    [Theory]
    [InlineData("system")]
    [InlineData("provenance")]
    [InlineData("current")]
    [InlineData("lifetime")]
    public async Task OnlyTheOriginalDeliberateCurrentTurnIsAdmitted(string loss)
    {
        using var h = new ScreenToolHarness(loss is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi);
        using var root = h.Root();
        h.UseMonitors();
        var reply = await Invoke(h, ScreenTools.Monitors, current: () => loss is not "current",
            provenance: loss is "provenance" ? h.Request with { } : null,
            lifetime: loss is "lifetime" ? new(HostRequest.Create(RequestOrigin.LocalUi), h.Time) : null);
        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Denied, "screen-tool-origin-not-admitted"));
        h.Audits.Should().BeEmpty();
        h.Proposals.Should().BeEmpty();
        h.Capture.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(ScreenTools.Capture, RequestOrigin.LocalUi)]
    [InlineData(ScreenTools.Monitors, RequestOrigin.LocalUi)]
    [InlineData(ScreenTools.Applications, RequestOrigin.ActivatedVoice)]
    [InlineData(ScreenTools.Processes, RequestOrigin.LocalUi)]
    [InlineData(ScreenTools.Services, RequestOrigin.LocalUi)]
    public async Task DeniedPermissionNeverTouchesNativeSources(string id, RequestOrigin origin)
    {
        using var h = new ScreenToolHarness(origin);
        using var root = h.Root();
        h.UseMonitors();
        h.UseInventory();
        h.GrantChoice = null;
        var reply = await Invoke(h, id);
        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Denied, "screen-tool-permission-denied"));
        AssertAudits(h, id, SecurityAuditOutcome.Denied,
            origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser);
        h.Questions.Should().Be(1);
        h.Capture.Calls.Should().Be(0);
        h.Inventory.Reads.Should().Be(0);
        h.Screenshots.Retained.Should().BeEmpty();
    }

    [Fact]
    public async Task PermissionCardPausesEveryClockOfTheOwningTurnUntilDecidedWithoutATimeLimit()
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.UseMonitors();
        var started = h.Time.Now;
        var fixedExpiry = started + TimeSpan.FromSeconds(15);
        var waiting = false;
        h.BeforeResult = () =>
        {
            waiting = h.Lifetime.IsWaitingForHost;
            h.Time.Now += TimeSpan.FromHours(3);
        };
        var reply = await Invoke(h, ScreenTools.Monitors);
        reply.Outcome.Should().Be(CapabilityOutcome.Succeeded, "an open card has no time limit");
        waiting.Should().BeTrue("the owning turn waits for the host while the card is open");
        h.Lifetime.IsWaitingForHost.Should().BeFalse("clocks resume once the card is decided");
        h.Lifetime.PausedDuration.Should().Be(TimeSpan.FromHours(3));
        h.Lifetime.Extend(fixedExpiry).Should().Be(fixedExpiry + TimeSpan.FromHours(3));
        h.Lifetime.Remaining(fixedExpiry, h.Time.Now).Should().Be(TimeSpan.FromSeconds(15));
        h.Proposals.Should().ContainSingle().Which.Proposal.ExpiresAt.Should().Be(Kora.Core.Interaction.HostInteractionLifetime.UntilAnswered);
        AssertAudits(h, ScreenTools.Monitors, SecurityAuditOutcome.Succeeded);
    }

    [Theory]
    [InlineData(ScreenTools.Capture, "{}", false)]
    [InlineData(ScreenTools.Capture, """{"target":"monitor","monitor":"right"}""", true)]
    [InlineData(ScreenTools.Monitors, "{}", false)]
    [InlineData(ScreenTools.Applications, """{"query":"editor"}""", true)]
    [InlineData(ScreenTools.Processes, "{}", false)]
    [InlineData(ScreenTools.Services, """{"count":1}""", false)]
    public async Task AdmittedToolReturnsItsActualReplyAndAuditsSuccess(string id, string input, bool automatic)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.UseMonitors();
        h.UseInventory();
        if (automatic) { h.Level = SessionPermissionLevel.ApproveAll; }
        var reply = await Invoke(h, id, input);
        reply.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        ScreenTools.Matches(reply, id, CapabilityInputPolicy.Read(ScreenTools.FindExact(id)!, input)).Should().BeTrue();
        AssertAudits(h, id, SecurityAuditOutcome.Succeeded);
        h.Questions.Should().Be(automatic ? 0 : 1);
        h.Proposals.Should().ContainSingle().Which.Proposal.Binding
            .Should().Be(ScreenToolPermissionPolicy.CreateBinding(id, Kora.Core.Dependencies.ModelProviderIdentity.Ollama));
        var screen = reply.Screen!;
        switch (id)
        {
            case ScreenTools.Capture:
                var retained = h.Screenshots.Retained.Should().ContainSingle().Subject;
                retained.Request.Should().BeSameAs(h.Request);
                retained.Images.Should().Equal(reply.Images);
                retained.CapturedAt.Should().Be(h.Time.Now);
                reply.Images.Should().HaveCount(automatic ? 1 : 2);
                screen.Capture!.Images.Select(item => item.Digest).Should().Equal(reply.Images.Select(image => image.Digest));
                break;
            case ScreenTools.Monitors:
                screen.Monitors!.Select(item => item.Number).Should().Equal(1, 2);
                break;
            case ScreenTools.Applications:
                screen.Applications!.Records.Should().ContainSingle().Which.Title.Should().Be("Notes");
                break;
            case ScreenTools.Processes:
                screen.Processes!.Records.Should().ContainSingle().Which.ProcessId.Should().Be(10);
                break;
            default:
                screen.Services!.Records.Should().ContainSingle().Which.Name.Should().Be("Spooler");
                screen.Services.TotalRecords.Should().Be(2);
                screen.Services.NextOffset.Should().Be(1);
                break;
        }
        if (id is not ScreenTools.Capture)
        {
            reply.Images.IsDefaultOrEmpty.Should().BeTrue();
            h.Screenshots.Retained.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(ScreenTools.Monitors, "{}", "no-monitors")]
    [InlineData(ScreenTools.Capture, """{"target":"window","window":"missing"}""", "window-not-found")]
    [InlineData(ScreenTools.Processes, "{}", "inventory-unavailable")]
    public async Task UnsuccessfulToolReplyPassesThroughWithAFailedAudit(string id, string input, string reason)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        if (id is ScreenTools.Processes) { h.Inventory.Failure = new InvalidOperationException("synthetic inventory failure"); }
        var reply = await Invoke(h, id, input);
        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, reason));
        AssertAudits(h, id, SecurityAuditOutcome.Failed);
        h.Screenshots.Retained.Should().BeEmpty();
    }

    [Theory]
    [InlineData("revoked", "screen-tool-permission-revoked")]
    [InlineData("retired", "screen-tool-turn-retired")]
    public async Task AuthorityLostDuringNativeReadCannotDiscloseOrRetainTheResult(string loss, string reason)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.UseMonitors();
        h.GrantChoice = "session";
        var current = true;
        h.Capture.AfterRead = loss is "revoked" ? h.RevokeGrants : () => current = false;
        var reply = await Invoke(h, ScreenTools.Capture, current: () => current);
        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Denied, reason));
        reply.Images.IsDefaultOrEmpty.Should().BeTrue();
        h.Capture.Calls.Should().Be(3);
        h.Screenshots.Retained.Should().BeEmpty();
        AssertAudits(h, ScreenTools.Capture, SecurityAuditOutcome.Denied);
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(InvalidDataException))]
    [InlineData(typeof(IOException))]
    public async Task RetentionFailureDisclosesNoImage(Type failure)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.UseMonitors();
        h.Screenshots.Failure = (Exception)Activator.CreateInstance(failure, "synthetic retention failure")!;
        var reply = await Invoke(h, ScreenTools.Capture);
        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "screenshot-retention-failed"));
        reply.Images.IsDefaultOrEmpty.Should().BeTrue();
        h.Screenshots.Retained.Should().BeEmpty();
        AssertAudits(h, ScreenTools.Capture, SecurityAuditOutcome.Failed);
        h.Messages.Should().Contain($"Screenshot retention failed with {failure.Name}; no image was disclosed")
            .And.NotContain(message => message.Contains("synthetic", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("native")]
    [InlineData("after-native")]
    [InlineData("retention")]
    public async Task CancellationIsAuditedAndPropagatedWithoutRetention(string stage)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.UseMonitors();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        switch (stage)
        {
            case "permission": h.BeforeResult = cancellation.Cancel; break;
            case "native": h.Capture.OnRead = cancellation.Cancel; break;
            case "after-native": h.Capture.AfterRead = cancellation.Cancel; break;
            default: h.Screenshots.OnRetain = cancellation.Cancel; break;
        }
        var invoke = () => Invoke(h, stage is "after-native" ? ScreenTools.Monitors : ScreenTools.Capture,
            token: cancellation.Token);
        await invoke.Should().ThrowAsync<OperationCanceledException>();
        AssertAudits(h, stage is "after-native" ? ScreenTools.Monitors : ScreenTools.Capture, SecurityAuditOutcome.Cancelled);
        h.Screenshots.Retained.Should().BeEmpty();
        h.Capture.Calls.Should().Be(stage is "permission" ? 0 : stage is "retention" ? 3 : 1);
    }

    [Fact]
    public async Task AlreadyCancelledInvocationWritesNoAudit()
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        var invoke = () => Invoke(h, ScreenTools.Monitors, token: new CancellationToken(true));
        await invoke.Should().ThrowAsync<OperationCanceledException>();
        h.Audits.Should().BeEmpty();
        h.Proposals.Should().BeEmpty();
    }

    [Theory]
    [InlineData("native")]
    [InlineData("uncancelled")]
    [InlineData("retention")]
    public async Task UnexpectedFailureIsAuditedUnknownAndRethrown(string fault)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.UseMonitors();
        Exception failure = fault switch
        {
            "native" => new NotSupportedException("synthetic native defect"),
            "uncancelled" => new OperationCanceledException("synthetic unrelated cancellation"),
            _ => new UnauthorizedAccessException("synthetic retention defect"),
        };
        if (fault is "retention") { h.Screenshots.Failure = failure; }
        else { h.Capture.Failure = failure; }
        var invoke = () => Invoke(h, ScreenTools.Capture);
        (await invoke.Should().ThrowAsync<Exception>()).Which.Should().BeSameAs(failure);
        AssertAudits(h, ScreenTools.Capture, SecurityAuditOutcome.Unknown);
        h.Screenshots.Retained.Should().BeEmpty();
        h.Messages.Should().Contain($"Screen tool failed with {failure.GetType().Name}")
            .And.NotContain(message => message.Contains("synthetic", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvocationRequiresProvenanceTurnLifetimeAndCurrentAdmission()
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        var provenance = () => h.Workflow.InvokeAsync(null!, h.Lifetime, ScreenTools.Monitors, "{}", () => true, Token).AsTask();
        await provenance.Should().ThrowAsync<ArgumentNullException>();
        var lifetime = () => h.Workflow.InvokeAsync(h.Provenance(), null!, ScreenTools.Monitors, "{}", () => true, Token).AsTask();
        await lifetime.Should().ThrowAsync<ArgumentNullException>();
        var current = () => h.Workflow.InvokeAsync(h.Provenance(), h.Lifetime, ScreenTools.Monitors, "{}", null!, Token).AsTask();
        await current.Should().ThrowAsync<ArgumentNullException>();
        h.Audits.Should().BeEmpty();
    }
}
