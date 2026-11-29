using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Screen;
using Kora.Application.UnitTests.Screen;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Mcp;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private static McpCapabilityPreferences ScreenCapabilities(Fixture f)
    {
        var store = new Tools.KoraMcpServerTests.MemoryStore();
        var directories = new LocalArtifactDirectoryPreferences(store);
        return new(new ArtifactUsePreferences(store), directories, new ArtifactDirectoryConfigurationService(directories, f));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConversationalScreenToolCallReachesTheExactPermissionWorkflow(bool builtInServer)
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var screen = new ScreenToolHarness(request: f.Request);
        screen.UseMonitors();
        screen.Level = SessionPermissionLevel.ApproveAll;
        var host = f.Qualified(ModelProviderSelection.OllamaCandidate,
            capabilities: builtInServer ? ScreenCapabilities(f) : null, screenTools: screen.Workflow);
        CapabilityReply? observed = null;
        f.Adapter.OnTool = async invoke => observed = await invoke(ScreenTools.Monitors, "{}", Token);
        var admission = await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token);
        var result = await host.RunAsync(admission.Turn!, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        observed!.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        observed.Screen!.Monitors!.Select(item => item.Number).Should().Equal(1, 2);
        screen.Proposals.Should().ContainSingle().Which.Proposal.Binding
            .Should().Be(ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Monitors, ModelProviderIdentity.Ollama));
        screen.Audits.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task OpenScreenPermissionCardPausesEveryClockOfTheOwningTurnBeyondItsFixedLimits()
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var screen = new ScreenToolHarness(request: f.Request);
        screen.UseMonitors();
        // Qualification freshness is an independent gate that host waits never pause.
        var host = f.Qualified(ModelProviderSelection.OllamaCandidate, screenTools: screen.Workflow,
            qualifiedFor: TimeSpan.FromMinutes(5));
        var context = f.Context(toolMode: ModelToolMode.InteractiveConversation);
        var admission = await host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token);
        var turn = admission.Turn!;
        var waiting = false;
        screen.BeforeResult = () =>
        {
            waiting = ModelTurnLifetime.Current is { IsWaitingForHost: true } current
                && ReferenceEquals(current, ModelTurnLifetime.For(turn.Provenance.Request));
            // Beyond the fixed context expiry and runtime deadline of this local turn.
            f.Time.Now += TimeSpan.FromMinutes(2);
        };
        CapabilityReply? observed = null;
        f.Adapter.OnTool = async invoke => observed = await invoke(ScreenTools.Monitors, "{}", Token);
        var result = await host.RunAsync(turn, Token);
        waiting.Should().BeTrue("the screen permission card pauses the owning turn, not a detached clock");
        observed!.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded, "time spent on an open permission card never expires the turn");
        turn.Lifetime.IsWaitingForHost.Should().BeFalse();
        f.Time.Now.Should().BeAfter(context.ExpiresAt);
        turn.Lifetime.PausedDuration.Should().Be(TimeSpan.FromMinutes(2));
        turn.Lifetime.UsesCheckIns.Should().BeFalse();
        screen.Questions.Should().Be(1);
    }

    [Theory]
    [InlineData(ScreenTools.Capture)]
    [InlineData(ScreenTools.Monitors)]
    [InlineData(ScreenTools.Applications)]
    [InlineData(ScreenTools.Processes)]
    [InlineData(ScreenTools.Services)]
    public async Task UncomposedScreenToolsAreUnavailableRatherThanRoutedElsewhere(string id)
    {
        using var f = new Fixture();
        using var root = f.Root();
        CapabilityReply? observed = null;
        f.Adapter.OnTool = async invoke => observed = await invoke(id, "{}", Token);
        var admission = await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token);
        await f.Host.RunAsync(admission.Turn!, Token);
        observed.Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "screen-tools-unavailable"));
    }

    [Fact]
    public async Task DisabledBuiltInScreenToolIsDeniedBeforeThePermissionWorkflow()
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var screen = new ScreenToolHarness(request: f.Request);
        screen.UseMonitors();
        screen.Level = SessionPermissionLevel.ApproveAll;
        var capabilities = ScreenCapabilities(f);
        capabilities.SetToolEnabled(KoraMcpCatalog.ServerId, ScreenTools.Capture, false);
        var host = f.Qualified(ModelProviderSelection.OllamaCandidate, capabilities: capabilities, screenTools: screen.Workflow);
        CapabilityReply? enabled = null;
        CapabilityReply? disabled = null;
        f.Adapter.OnTool = async invoke =>
        {
            enabled = await invoke(ScreenTools.Monitors, "{}", Token);
            disabled = await invoke(ScreenTools.Capture, "{}", Token);
        };
        var admission = await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token);
        var result = await host.RunAsync(admission.Turn!, Token);
        enabled!.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        disabled.Should().Be(new CapabilityReply(CapabilityOutcome.Denied, "mcp-capability-disabled"));
        result.Outcome.Should().Be(ModelTurnOutcome.Denied);
        result.Reason.Should().Be(ModelTurnReason.ToolUseNotPermitted);
        screen.Proposals.Should().ContainSingle().Which.Proposal.Binding.ActionId.Should().Be("screen.list-monitors");
        screen.Audits.Should().OnlyContain(item => item.ActionId == "screen.list-monitors");
        screen.Capture.Calls.Should().Be(1);
        screen.Screenshots.Retained.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScreenToolResultsAreNeverCapturedAsRetainedLocalObservations(bool alsoReadVersion)
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var screen = new ScreenToolHarness(request: f.Request);
        screen.UseMonitors();
        screen.Level = SessionPermissionLevel.ApproveAll;
        f.Adapter.Vision = new TestVision(true);
        var host = f.Qualified(ModelProviderSelection.OllamaCandidate, screenTools: screen.Workflow);
        var replies = new List<CapabilityReply>();
        f.Adapter.OnTool = async invoke =>
        {
            replies.Add(await invoke(ScreenTools.Capture, "{}", Token));
            replies.Add(await invoke(ScreenTools.Monitors, "{}", Token));
            if (alsoReadVersion) { replies.Add(await invoke(ReadOnlyCapabilityCatalog.Version, "{}", Token)); }
        };
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token)).Turn!;
        turn.ConversationTarget = new(f.Session, null);
        turn.RetainLocalObservations = true;
        turn.RetainsLocalObservations.Should().BeTrue();
        var result = await host.RunAsync(turn, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        replies.Should().OnlyContain(reply => reply.Outcome == CapabilityOutcome.Succeeded);
        replies[0].Images.Should().HaveCount(2);
        screen.Screenshots.Retained.Should().ContainSingle();
        if (alsoReadVersion)
        {
            result.Observations!.Items.Should().ContainSingle().Which.CapabilityId.Should().Be(ReadOnlyCapabilityCatalog.Version);
        }
        else { result.Observations.Should().BeNull(); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public async Task ScreenCaptureIsRefusedBeforePermissionCaptureOrRetentionUnlessTheModelObservedVision(bool? vision)
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var screen = new ScreenToolHarness(request: f.Request);
        screen.UseMonitors();
        screen.Level = SessionPermissionLevel.ApproveAll;
        var capability = vision is { } supported ? new TestVision(supported) : null;
        f.Adapter.Vision = capability;
        var host = f.Qualified(ModelProviderSelection.OllamaCandidate, screenTools: screen.Workflow);
        CapabilityReply? capture = null;
        CapabilityReply? monitors = null;
        var readsBeforeCapture = -1;
        f.Adapter.OnTool = async invoke =>
        {
            readsBeforeCapture = screen.Capture.Calls;
            capture = await invoke(ScreenTools.Capture, "{}", Token);
            monitors = await invoke(ScreenTools.Monitors, "{}", Token);
        };
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token)).Turn!;
        var result = await host.RunAsync(turn, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        monitors!.Outcome.Should().Be(CapabilityOutcome.Succeeded, "only image-bearing capture requires model vision");
        capability?.Calls.Should().ContainSingle().Which.Should().Be((turn.Provenance, turn.Profile));
        if (vision == true)
        {
            capture!.Outcome.Should().Be(CapabilityOutcome.Succeeded);
            capture.Images.Should().HaveCount(2);
            screen.Screenshots.Retained.Should().ContainSingle();
            screen.Proposals.Select(item => item.Proposal.Binding.ActionId).Should().Equal("screen.capture", "screen.list-monitors");
            return;
        }
        capture.Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, ModelTurnHost.ModelVisionUnavailable));
        capture!.Images.Should().BeEmpty();
        screen.Proposals.Should().ContainSingle().Which.Proposal.Binding.ActionId.Should().Be("screen.list-monitors",
            "no permission proposal is presented for a capture the model cannot receive");
        screen.Audits.Should().OnlyContain(item => item.ActionId == "screen.list-monitors");
        screen.Questions.Should().Be(0);
        screen.Screenshots.Retained.Should().BeEmpty();
        screen.Capture.Calls.Should().Be(readsBeforeCapture + 1, "only the monitor listing reads the screen source");
    }

    [Fact]
    public async Task VisionObservationEndsWithTheProviderRunAndCannotBeReusedByALaterTurn()
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.Adapter.Vision = new TestVision(true);
        var host = f.Qualified(ModelProviderSelection.OllamaCandidate);
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token)).Turn!;
        bool? during = null;
        f.Adapter.OnTool = async _ => during = await ModelTurnVision.SupportsAsync(turn.Provenance, turn.Profile, Token);
        (await host.RunAsync(turn, Token)).Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        during.Should().BeTrue();
        (await ModelTurnVision.SupportsAsync(turn.Provenance, turn.Profile, Token)).Should().BeFalse();
    }

    private sealed class TestVision(bool supported) : IModelVisionCapability
    {
        internal List<(ModelTurnProvenance Provenance, Kora.Core.Providers.ProviderProfileTuple? Profile)> Calls { get; } = [];
        public ValueTask<bool> SupportsVisionAsync(ModelTurnProvenance provenance, Kora.Core.Providers.ProviderProfileTuple? profile,
            CancellationToken token)
        {
            Calls.Add((provenance, profile));
            return ValueTask.FromResult(supported);
        }
    }
}
