using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Mcp;
using Kora.Core.Screen;
using Kora.Core.Tools;

namespace Kora.Core.UnitTests.Tools;

public sealed class ScreenToolsProtocolTests
{
    [Fact]
    public void Interactive_conversation_offers_every_screen_tool_and_read_only_mode_offers_none()
    {
        ModelToolProtocol.GetTools(ModelToolMode.InteractiveConversation).Should().Contain(ScreenTools.Descriptors);
        ModelToolProtocol.GetTools(ModelToolMode.ReadOnly).Should().NotContain(ScreenTools.Descriptors);
        ModelToolProtocol.GetTools(ModelToolMode.ProviderSettings).Should().NotContain(ScreenTools.Descriptors);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Capture_schema_is_closed_and_bounded(bool includeEmptyRequired, bool boundedOffset)
    {
        using var schema = Schema(ScreenTools.CaptureDescriptor, includeEmptyRequired, boundedOffset);
        var root = schema.RootElement;
        root.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
        var properties = root.GetProperty("properties");
        properties.EnumerateObject().Select(item => item.Name).Should().Equal("target", "monitor", "window", "includeKoraWindows");
        properties.GetProperty("target").GetProperty("enum").EnumerateArray().Select(item => item.GetString())
            .Should().Equal("all", "monitor", "window");
        properties.GetProperty("monitor").GetProperty("maxLength").GetInt32().Should().Be(32);
        properties.GetProperty("window").GetProperty("minLength").GetInt32().Should().Be(1);
        properties.GetProperty("window").GetProperty("maxLength").GetInt32().Should().Be(ScreenCaptureRequest.MaximumWindowQueryLength);
        properties.GetProperty("includeKoraWindows").GetProperty("type").GetString().Should().Be("boolean");
        root.TryGetProperty("required", out var required).Should().Be(includeEmptyRequired);
        if (includeEmptyRequired) { required.GetArrayLength().Should().Be(0); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Inventory_schema_bounds_paging_and_filter(bool boundedOffset)
    {
        foreach (var descriptor in ScreenTools.Descriptors.Where(item => item.Input == CapabilityInputShape.InventoryQuery))
        {
            using var schema = Schema(descriptor, false, boundedOffset);
            var properties = schema.RootElement.GetProperty("properties");
            properties.EnumerateObject().Select(item => item.Name).Should().Equal("offset", "count", "query");
            properties.GetProperty("offset").GetProperty("minimum").GetInt32().Should().Be(0);
            properties.GetProperty("offset").TryGetProperty("maximum", out var maximum).Should().Be(boundedOffset);
            if (boundedOffset) { maximum.GetInt32().Should().Be(int.MaxValue); }
            properties.GetProperty("count").GetProperty("minimum").GetInt32().Should().Be(1);
            properties.GetProperty("count").GetProperty("maximum").GetInt32().Should().Be(ScreenTools.MaximumInventoryRecords);
            properties.GetProperty("query").GetProperty("minLength").GetInt32().Should().Be(1);
            properties.GetProperty("query").GetProperty("maxLength").GetInt32().Should().Be(InventoryQuery.MaximumFilterLength);
            schema.RootElement.TryGetProperty("required", out _).Should().BeFalse();
        }
        using var monitors = Schema(ScreenTools.MonitorsDescriptor, false, boundedOffset);
        monitors.RootElement.GetProperty("properties").EnumerateObject().Should().BeEmpty();
    }

    [Fact]
    public void Assistant_screen_calls_are_admitted_only_with_valid_input()
    {
        var message = (ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(
            """{"kind":"toolCalls","calls":[{"callId":"cap_1","capabilityId":"context.capture_screen","input":{"target":"monitor","monitor":"2"}},{"callId":"apps_1","capabilityId":"system.list_applications","input":{"query":"edge"}},{"callId":"mon_1","capabilityId":"screen.list_monitors","input":{}}]}"""));
        message.Calls.Select(call => call.CapabilityId).Should().Equal(ScreenTools.Capture, ScreenTools.Applications, ScreenTools.Monitors);
        foreach (var invalid in new[]
        {
            """{"kind":"toolCalls","calls":[{"callId":"cap_1","capabilityId":"context.capture_screen","input":{"target":"desk"}}]}""",
            """{"kind":"toolCalls","calls":[{"callId":"ps_1","capabilityId":"system.list_processes","input":{"count":13}}]}""",
            """{"kind":"toolCalls","calls":[{"callId":"mon_1","capabilityId":"screen.list_monitors","input":{"all":true}}]}""",
        })
        {
            FluentActions.Invoking(() => ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(invalid)))
                .Should().Throw<InvalidDataException>();
        }
    }

    [Fact]
    public void Capture_result_carries_images_beside_but_not_inside_the_result_bytes()
    {
        var reply = ScreenToolsTests.CaptureReply();
        var call = new ModelToolCall("cap_1", ScreenTools.Capture, "{}");

        var result = ModelToolProtocol.CreateToolResult(call, reply);

        result.Images.Should().Equal(reply.Images);
        result.Result.Should().Equal(CapabilityReplyWire.Serialize(reply));
        var wire = Encoding.UTF8.GetString(result.Result.AsSpan());
        wire.Should().Contain(reply.Images[0].Digest).And.NotContain(Convert.ToBase64String(reply.Images[0].Png.AsSpan()));
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new("cap_1", ScreenTools.Capture, """{"target":"desk"}"""), reply))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(call, reply with { Images = [reply.Images[0]] }))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new("mon_1", ScreenTools.Monitors, "{}"), reply))
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void List_results_validate_every_untrusted_text_field()
    {
        var applications = new ApplicationWindowRecord("Edge", "msedge", 1, "Tab\twith\r\nlines", null, true);
        var process = new ProcessRecord("svchost", 4, "Host", "Window", 12, DateTimeOffset.UnixEpoch);
        var service = new ServiceRecord("Spooler", "Print Spooler", "Running", "Automatic");
        var valid = new (string Id, ScreenToolResult Screen)[]
        {
            (ScreenTools.Monitors, new(Monitors: [new(1, "Display 1", true, 0, 0, 1920, 1080, 100, 0)])),
            (ScreenTools.Applications, new(Applications: new([applications], 1, null))),
            (ScreenTools.Processes, new(Processes: new([process, process with { ProcessId = 5, Description = null, WindowTitle = null }], 2, null))),
            (ScreenTools.Services, new(Services: new([service], 1, null))),
        };
        foreach (var (id, screen) in valid)
        {
            var result = ModelToolProtocol.CreateToolResult(new("list_1", id, "{}"), List(screen));
            result.Images.Should().BeEmpty();
            result.CapabilityId.Should().Be(id);
        }
        var invalid = new (string Id, ScreenToolResult Screen)[]
        {
            (ScreenTools.Monitors, new(Monitors: [new(1, "Display\u0001", true, 0, 0, 1920, 1080, 100, 0)])),
            (ScreenTools.Applications, new(Applications: new([applications with { ApplicationName = "\u001b[31m" }], 1, null))),
            (ScreenTools.Applications, new(Applications: new([applications with { ProcessName = "\u0000" }], 1, null))),
            (ScreenTools.Applications, new(Applications: new([applications with { Title = "\ud800" }], 1, null))),
            (ScreenTools.Processes, new(Processes: new([process with { Name = "\u0007" }], 1, null))),
            (ScreenTools.Processes, new(Processes: new([process with { Description = "\u0007" }], 1, null))),
            (ScreenTools.Processes, new(Processes: new([process with { WindowTitle = "\u0007" }], 1, null))),
            (ScreenTools.Services, new(Services: new([service with { Name = "\u0007" }], 1, null))),
            (ScreenTools.Services, new(Services: new([service with { DisplayName = "\u0007" }], 1, null))),
            (ScreenTools.Services, new(Services: new([service with { Status = "\u0007" }], 1, null))),
            (ScreenTools.Services, new(Services: new([service with { StartType = "\u0007" }], 1, null))),
        };
        foreach (var (id, screen) in invalid)
        {
            FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new("list_1", id, "{}"), List(screen)))
                .Should().Throw<InvalidDataException>();
        }
        var capture = ScreenToolsTests.CaptureReply();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(new("cap_1", ScreenTools.Capture, "{}"),
                capture with { Screen = new(Capture: capture.Screen!.Capture! with { Target = "all\u0007" }) }))
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Other_host_and_external_tools_cannot_return_screen_content_or_images()
    {
        var version = new CapabilityReply(CapabilityOutcome.Succeeded, "observed", Version: new("1", "unobserved"));
        var call = new ModelToolCall("ver_1", ReadOnlyCapabilityCatalog.Version, "{}");
        var image = ScreenToolsTests.CaptureReply().Images[0];
        ModelToolProtocol.CreateToolResult(call, version).Images.Should().BeEmpty();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(call, version with { Images = [image] }))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(call,
            version with { Screen = new(Monitors: [new(1, "Display 1", true, 0, 0, 1, 1, 100, 0)]) }))
            .Should().Throw<InvalidDataException>();
        var tool = new McpModelTool("mcp.read", """{"type":"object","additionalProperties":false,"properties":{},"required":[]}""");
        var mcpCall = new ModelToolCall("read_1", tool.Id, "{}");
        var external = new CapabilityReply(CapabilityOutcome.Succeeded, "observed",
            Mcp: new(tool.Id, new string('a', 64), DateTimeOffset.UnixEpoch, "inert", null));
        ModelToolProtocol.CreateToolResult(mcpCall, external, tool).Images.Should().BeEmpty();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(mcpCall, external with { Images = [image] }, tool))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(mcpCall,
            external with { Screen = new(Services: new([], 0, null)) }, tool)).Should().Throw<InvalidDataException>();
        ModelToolProtocol.CreateToolResult(mcpCall, external with { Images = default }, tool).Images.Should().BeEmpty();
        foreach (var other in ScreenToolsTests.OtherPayloads(external).Where(item => ReferenceEquals(item.Mcp, external.Mcp)))
        {
            FluentActions.Invoking(() => ModelToolProtocol.CreateToolResult(mcpCall, other, tool)).Should().Throw<InvalidDataException>();
        }
    }

    private static CapabilityReply List(ScreenToolResult screen) =>
        new(CapabilityOutcome.Succeeded, ScreenTools.ListReason, Screen: screen);

    private static JsonDocument Schema(CapabilityDescriptor descriptor, bool includeEmptyRequired, bool boundedOffset)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        { CapabilityInputSchema.Write(writer, descriptor, includeEmptyRequired, boundedOffset); }
        return JsonDocument.Parse(buffer.ToArray());
    }
}
