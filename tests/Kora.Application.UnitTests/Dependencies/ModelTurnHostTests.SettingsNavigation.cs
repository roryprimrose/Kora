using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private const string HideWindowCall =
        """{"kind":"toolCalls","calls":[{"callId":"hide_1","capabilityId":"presentation.visibility","input":{"action":"hide-window"}}]}""";

    [Theory]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    [InlineData(RequestOrigin.LocalUi, true)]
    [InlineData(RequestOrigin.HostSystem, false)]
    public async Task Visibility_is_an_original_interactive_request_not_a_replay(RequestOrigin origin, bool allowed)
    {
        using var f = new Fixture(origin);
        using var root = f.Root();
        var transport = new ToolTransport(HideWindowCall, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop);
        var calls = 0;
        host.BindVisibility((action, current, token) =>
        {
            token.ThrowIfCancellationRequested();
            current().Should().BeTrue();
            action.Should().Be(Kora.Core.Commands.SurfaceVisibility.HideWindow);
            HostActivity.RequireCurrent().Request.Should().BeSameAs(f.Request);
            calls++;
            return Task.FromResult(true);
        });
        var admission = await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token);
        var result = admission.Turn is { } turn ? await host.RunAsync(turn, Token) : admission.Result;
        calls.Should().Be(allowed ? 1 : 0);
        (result.Outcome == ModelTurnOutcome.Succeeded).Should().Be(allowed);
        transport.Requests.Should().HaveCount(allowed ? 2 : 1);
        if (!allowed) { return; }
        admission.Turn!.ConsequentialToolDispatched.Should().BeTrue();
        using var json = JsonDocument.Parse(((ModelToolResultMessage)transport.Requests[1].Messages[1]).Result.ToArray());
        json.RootElement.GetProperty("reason").GetString().Should().Be("hide-window");
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("unavailable")]
    [InlineData("changed")]
    [InlineData("read-only")]
    [InlineData("unbound")]
    public async Task Visibility_proposals_fail_closed_without_a_second_effect(string boundary)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var transport = new ToolTransport(HideWindowCall, HideWindowCall.Replace("hide_1", "hide_2", StringComparison.Ordinal));
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop);
        var calls = 0;
        if (boundary is not "unbound")
        {
            host.BindVisibility((_, current, _) =>
            {
                if (boundary is "changed") { f.ControlRevision++; }
                if (!current() || boundary is "unavailable") { return Task.FromResult(false); }
                calls++;
                return Task.FromResult(true);
            });
        }
        var mode = boundary is "read-only" ? ModelToolMode.ReadOnly : ModelToolMode.InteractiveConversation;
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(toolMode: mode), Token)).Turn!;
        var result = await host.RunAsync(turn, Token);
        result.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        calls.Should().Be(boundary is "duplicate" ? 1 : 0);
    }

    [Theory]
    [InlineData("""{"action":"hide-all"}""", CapabilityOutcome.Denied, "invalid-visibility-action")]
    [InlineData("""{"action":"hide-window"}""", CapabilityOutcome.Unavailable, "visibility-not-confirmed")]
    public async Task Visibility_reports_invalid_input_and_unconfirmed_presentation(
        string input, CapabilityOutcome expected, string reason)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.Host.BindVisibility((_, _, _) => Task.FromException<bool>(new IOException("Synthetic window failure.")));
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token)).Turn!;
        CapabilityReply? reply = null;
        f.Adapter.OnTool = async invoke => reply = await invoke(SurfaceVisibilityTool.Id, input, Token);
        await f.Host.RunAsync(turn, Token);
        reply!.Outcome.Should().Be(expected);
        reply.Reason.Should().Be(reason);
    }

    private const string ViewSettingCall =
        """{"kind":"toolCalls","calls":[{"callId":"view_1","capabilityId":"settings.view","input":{"query":"settings.speech-audio.output.windows-rate"}}]}""";

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task ConversationalSettingsNavigationUsesTheOriginalHostAndReturnsNoSettingValues(RequestOrigin origin)
    {
        using var f = new Fixture(origin);
        using var root = f.Root();
        var transport = new ToolTransport(ViewSettingCall, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop);
        var queries = new List<string>();
        host.BindSettingsNavigation((query, admitted, token) =>
        {
            admitted().Should().BeTrue();
            token.IsCancellationRequested.Should().BeFalse();
            HostActivity.RequireCurrent().Request.Should().BeSameAs(f.Request);
            queries.Add(query);
            return Task.CompletedTask;
        });
        var admission = await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token);
        var result = admission.Turn is { } turn ? await host.RunAsync(turn, Token) : admission.Result;
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        queries.Should().Equal("settings.speech-audio.output.windows-rate");
        transport.Requests.Should().HaveCount(2);
        var receipt = (ModelToolResultMessage)transport.Requests[1].Messages[1];
        using var json = JsonDocument.Parse(receipt.Result.ToArray());
        json.RootElement.GetProperty("reason").GetString().Should().Be(SettingsNavigationTool.ResultReason);
        json.RootElement.TryGetProperty("settings", out _).Should().BeFalse();
        json.RootElement.TryGetProperty("providerSettings", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("system")]
    [InlineData("invocation")]
    [InlineData("revoked")]
    [InlineData("rebound")]
    [InlineData("host")]
    [InlineData("inspect")]
    [InlineData("revision")]
    [InlineData("expiry")]
    [InlineData("native-failure")]
    public async Task NavigationDoesNotBorrowAHostOrReviveRevokedPresentation(string loss)
    {
        using var f = new Fixture(loss is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi);
        if (loss is "invocation")
        {
            var request = f.Request;
            f.Request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid()));
            f.Task = new(new(f.Request, new(1), HostTaskState.IntentRecorded), new(1), "host", true, null);
        }
        using var root = f.Root();
        var transport = new ToolTransport(ViewSettingCall, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop);
        var calls = 0;
        if (loss is not "unbound")
        {
            host.BindSettingsNavigation((_, admitted, _) =>
            {
                if (loss is "revoked") { f.CanControl = false; }
                if (loss is "rebound") { host.BindSettingsNavigation(null); }
                if (loss is "host") { f.Current = false; }
                if (loss is "inspect") { f.Inspect = false; }
                if (loss is "revision") { f.ControlRevision++; }
                if (loss is "expiry") { f.Time.Now += TimeSpan.FromMinutes(1); }
                if (loss is "native-failure") { throw new InvalidOperationException("Native presenter unavailable."); }
                if (!admitted()) { throw new OperationCanceledException("Navigation retired."); }
                calls++;
                return Task.CompletedTask;
            });
        }
        var admission = await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.InteractiveConversation), Token);
        var result = admission.Turn is { } turn ? await host.RunAsync(turn, Token) : admission.Result;
        result.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        result.Response.Should().BeNull();
        calls.Should().Be(0);
        transport.Requests.Should().ContainSingle();
    }

    [Theory]
    [InlineData(ModelToolMode.ReadOnly)]
    [InlineData(ModelToolMode.None)]
    public async Task ReadOnlyAndToolFreeRequestsNeverAcquireNativeSettingsNavigation(ModelToolMode mode)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var transport = new ToolTransport(ViewSettingCall);
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop);
        var calls = 0;
        host.BindSettingsNavigation((_, _, _) => { calls++; return Task.CompletedTask; });
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate, f.Context(toolMode: mode), Token)).Turn!;
        var result = await host.RunAsync(turn, Token);
        result.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        calls.Should().Be(0);
    }
}
