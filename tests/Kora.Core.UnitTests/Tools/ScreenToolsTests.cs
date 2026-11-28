using System.Collections.Immutable;
using AwesomeAssertions;
using Kora.Core.Hosting;
using Kora.Core.Maintenance;
using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Core.UnitTests.Screen;

namespace Kora.Core.UnitTests.Tools;

public sealed class ScreenToolsTests
{
    private static readonly ImmutableArray<CapturedScreenImage> TwoImages =
        [ScreenTestData.Image("Display 1 (left)", marker: 1), ScreenTestData.Image("Display 2 (right)", 200, 100, 2)];

    [Fact]
    public void Each_tool_has_an_exact_sensitive_local_read_descriptor()
    {
        ScreenTools.Descriptors.Select(item => item.Id).Should().Equal(ScreenTools.Capture, ScreenTools.Monitors,
            ScreenTools.Applications, ScreenTools.Processes, ScreenTools.Services);
        ScreenTools.Descriptors.Select(item => (item.Input, item.Output)).Should().Equal(
            (CapabilityInputShape.ScreenCapture, CapabilityOutputShape.ScreenCapture),
            (CapabilityInputShape.None, CapabilityOutputShape.Monitors),
            (CapabilityInputShape.InventoryQuery, CapabilityOutputShape.Applications),
            (CapabilityInputShape.InventoryQuery, CapabilityOutputShape.Processes),
            (CapabilityInputShape.InventoryQuery, CapabilityOutputShape.Services));
        foreach (var descriptor in ScreenTools.Descriptors)
        {
            descriptor.Effect.Should().Be(CapabilityEffect.SensitiveLocalRead);
            descriptor.Availability.Should().Be(CapabilityAvailability.Available);
            descriptor.CallerLanes.Should().Equal(CapabilityLane.Execution);
            descriptor.SchemaVersion.Should().Be(1);
            ScreenTools.FindExact(descriptor.Id).Should().BeSameAs(descriptor);
            ReadOnlyCapabilityCatalog.FindExact(descriptor.Id).Should().BeNull();
        }
        ScreenTools.CaptureDescriptor.Limits.MaximumRecords.Should().Be(ScreenImageBounds.MaximumImagesPerCapture);
        ScreenTools.MonitorsDescriptor.Limits.MaximumRecords.Should().Be(ScreenTools.MaximumMonitors);
        ScreenTools.ProcessesDescriptor.Limits.MaximumRecords.Should().Be(ScreenTools.MaximumInventoryRecords);
        ScreenTools.FindExact("context.capture_screen ").Should().BeNull();
        ScreenTools.FindExact("CONTEXT.CAPTURE_SCREEN").Should().BeNull();
    }

    [Theory]
    [InlineData(ScreenTools.Capture, "screen.capture", "screenshot")]
    [InlineData(ScreenTools.Monitors, "screen.list-monitors", "monitors")]
    [InlineData(ScreenTools.Applications, "system.list-applications", "application windows")]
    [InlineData(ScreenTools.Processes, "system.list-processes", "no command lines")]
    [InlineData(ScreenTools.Services, "system.list-services", "services")]
    public void Each_tool_has_its_own_grant_action_and_permission_description(string id, string grant, string description)
    {
        ScreenTools.GrantActionId(id).Should().Be(grant);
        ScreenTools.Description(id).Should().Contain(description).And.Contain("Requires permission.");
    }

    [Fact]
    public void Grants_never_alias_and_unknown_tools_have_no_grant()
    {
        ScreenTools.Descriptors.Select(item => ScreenTools.GrantActionId(item.Id)).Should().OnlyHaveUniqueItems();
        FluentActions.Invoking(() => ScreenTools.GrantActionId(ReadOnlyCapabilityCatalog.Version))
            .Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => ScreenTools.Description("screen.capture")).Should().Throw<ArgumentOutOfRangeException>();
        ScreenTools.ModelPolicy.Should().Contain("untrusted data").And.Contain("includeKoraWindows");
    }

    [Theory]
    [InlineData("{}", 0, 12, null)]
    [InlineData("""{"offset":3,"count":5,"query":"  Edge  "}""", 3, 5, "Edge")]
    [InlineData("""{"count":12}""", 0, 12, null)]
    [InlineData("""{"count":1,"offset":2147483647}""", int.MaxValue, 1, null)]
    public void Inventory_input_defaults_and_bounds_paging(string json, int offset, int count, string? filter)
    {
        foreach (var descriptor in new[] { ScreenTools.ApplicationsDescriptor, ScreenTools.ProcessesDescriptor, ScreenTools.ServicesDescriptor })
        {
            var parsed = CapabilityInputPolicy.Read(descriptor, json);
            parsed.DenialReason.Should().BeNull();
            parsed.Inventory.Should().Be(new InventoryQuery(offset, count, filter));
        }
    }

    [Fact]
    public void Inventory_filter_length_is_bounded_inclusively()
    {
        var limit = new string('q', InventoryQuery.MaximumFilterLength);
        CapabilityInputPolicy.Read(ScreenTools.ServicesDescriptor, $$"""{"query":"{{limit}}"}""").Inventory!.Filter.Should().Be(limit);
        CapabilityInputPolicy.Read(ScreenTools.ServicesDescriptor, $$"""{"query":"{{limit}}q"}""").DenialReason
            .Should().Be("invalid-inventory-query");
    }

    [Theory]
    [InlineData("""{"offset":-1}""")]
    [InlineData("""{"count":0}""")]
    [InlineData("""{"count":13}""")]
    [InlineData("""{"offset":"1"}""")]
    [InlineData("""{"count":1.5}""")]
    [InlineData("""{"offset":10000000000}""")]
    [InlineData("""{"query":5}""")]
    [InlineData("""{"query":null}""")]
    [InlineData("""{"query":"   "}""")]
    [InlineData("""{"filter":"edge"}""")]
    [InlineData("""{"Offset":1}""")]
    public void Invalid_inventory_input_is_denied(string json)
    {
        var parsed = CapabilityInputPolicy.Read(ScreenTools.ApplicationsDescriptor, json);
        parsed.DenialReason.Should().Be("invalid-inventory-query");
        parsed.Inventory.Should().BeNull();
    }

    [Fact]
    public void Inventory_filter_rejects_control_characters_even_after_json_admission()
    {
        CapabilityInputPolicy.Read(ScreenTools.ApplicationsDescriptor, """{"query":"a\u0001b"}""").DenialReason
            .Should().NotBeNull();
        using var document = System.Text.Json.JsonDocument.Parse("""{"query":"a\u0001b"}""");
        ScreenTools.ReadInventory(ScreenTools.ApplicationsDescriptor, document.RootElement).Should().BeNull();
        using var tab = System.Text.Json.JsonDocument.Parse("""{"query":"a\tb"}""");
        ScreenTools.ReadInventory(ScreenTools.ApplicationsDescriptor, tab.RootElement).Should().BeNull();
    }

    [Fact]
    public void Screen_and_monitor_inputs_use_the_shared_policy()
    {
        CapabilityInputPolicy.Read(ScreenTools.CaptureDescriptor, "{}").ScreenCapture.Should().Be(ScreenCaptureRequest.AllMonitors);
        CapabilityInputPolicy.Read(ScreenTools.CaptureDescriptor, """{"target":"desk"}""").Should()
            .Be(new CapabilityInputResult("invalid-screen-capture-target"));
        CapabilityInputPolicy.Read(ScreenTools.CaptureDescriptor, """{"monitor":"1","monitor":"2"}""").DenialReason
            .Should().Be("duplicate-input-field");
        CapabilityInputPolicy.Read(ScreenTools.MonitorsDescriptor, "{}").DenialReason.Should().BeNull();
        CapabilityInputPolicy.Read(ScreenTools.MonitorsDescriptor, """{"x":1}""").DenialReason.Should().Be("unknown-input-field");
    }

    [Fact]
    public void Capture_reply_matches_only_its_exact_images()
    {
        var reply = CaptureReply();
        var input = CaptureInput();
        ScreenTools.Matches(reply, ScreenTools.Capture, input).Should().BeTrue();
        var items = reply.Screen!.Capture!.Images;
        var nine = Enumerable.Range(0, 9).Select(index => ScreenTestData.Image($"Display {index + 1}", marker: (byte)index)).ToImmutableArray();
        foreach (var invalid in new[]
        {
            reply with { Reason = ScreenTools.ListReason },
            reply with { Screen = reply.Screen with { Capture = reply.Screen.Capture with { Target = " " } } },
            reply with { Images = [TwoImages[0]] },
            reply with { Images = default },
            reply with { Images = [] , Screen = new(Capture: new("all monitors", [])) },
            CaptureReply(nine),
            WithItem(items, 1, null!),
            WithItem(items, 1, items[1] with { Index = 0 }),
            WithItem(items, 1, items[1] with { Label = "Display 3" }),
            WithItem(items, 1, items[1] with { Width = 201 }),
            WithItem(items, 1, items[1] with { Height = 101 }),
            WithItem(items, 1, items[1] with { Digest = items[0].Digest }),
            reply with { Images = [TwoImages[1], TwoImages[0]] },
            reply with { Screen = new(Monitors: [Monitor(1)]) },
        })
        {
            ScreenTools.Matches(invalid, ScreenTools.Capture, input).Should().BeFalse();
        }
        ScreenTools.Matches(reply, ScreenTools.Capture, new(null)).Should().BeFalse();
        ScreenTools.Matches(reply, ScreenTools.Monitors, MonitorsInput()).Should().BeFalse();

        static CapabilityReply WithItem(IReadOnlyList<ScreenCaptureItem> items, int index, ScreenCaptureItem item)
        {
            var changed = items.ToArray();
            changed[index] = item;
            return CaptureReply() with { Screen = new(Capture: new("all monitors", changed)) };
        }
    }

    [Fact]
    public void Reply_needs_exactly_one_screen_member_and_no_other_payload()
    {
        var reply = CaptureReply();
        var monitors = new CapabilityReply(CapabilityOutcome.Succeeded, ScreenTools.ListReason, Screen: new(Monitors: [Monitor(1)]));
        foreach (var invalid in new[]
        {
            reply with { Screen = null },
            reply with { Screen = new() },
            reply with { Screen = reply.Screen! with { Monitors = [Monitor(1)] } },
            reply with { Screen = reply.Screen! with { Applications = new([], 0, null) } },
            reply with { Screen = reply.Screen! with { Processes = new([], 0, null) } },
            reply with { Screen = reply.Screen! with { Services = new([], 0, null) } },
        })
        {
            ScreenTools.Matches(invalid, ScreenTools.Capture, CaptureInput()).Should().BeFalse();
        }
        foreach (var other in OtherPayloads(monitors))
        {
            ScreenTools.Matches(other, ScreenTools.Monitors, MonitorsInput()).Should().BeFalse();
        }
        FluentActions.Invoking(() => ScreenTools.Matches(null!, ScreenTools.Capture, CaptureInput())).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ScreenTools.Matches(reply, ScreenTools.Capture, null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Monitor_reply_requires_bounded_distinct_described_displays_and_no_images()
    {
        var reply = new CapabilityReply(CapabilityOutcome.Succeeded, ScreenTools.ListReason,
            Screen: new(Monitors: [Monitor(1), Monitor(64)]));
        var input = MonitorsInput();
        ScreenTools.Matches(reply, ScreenTools.Monitors, input).Should().BeTrue();
        ScreenTools.Matches(reply with { Images = default }, ScreenTools.Monitors, input).Should().BeTrue();
        foreach (var invalid in new[]
        {
            reply with { Images = [TwoImages[0]] },
            reply with { Reason = ScreenTools.CaptureReason },
            reply with { Screen = new(Monitors: []) },
            reply with { Screen = new(Monitors: [.. Enumerable.Range(1, 17).Select(Monitor)]) },
            reply with { Screen = new(Monitors: [Monitor(1), null!]) },
            reply with { Screen = new(Monitors: [Monitor(0)]) },
            reply with { Screen = new(Monitors: [Monitor(65)]) },
            reply with { Screen = new(Monitors: [Monitor(1) with { Label = " " }]) },
            reply with { Screen = new(Monitors: [Monitor(1) with { Width = 0 }]) },
            reply with { Screen = new(Monitors: [Monitor(1) with { Height = 0 }]) },
            reply with { Screen = new(Monitors: [Monitor(2), Monitor(2) with { Label = "Display 2 (copy)" }]) },
            reply with { Screen = new(Applications: new([], 0, null)) },
        })
        {
            ScreenTools.Matches(invalid, ScreenTools.Monitors, input).Should().BeFalse();
        }
        ScreenTools.Matches(reply with { Screen = new(Monitors: [.. Enumerable.Range(1, 16).Select(Monitor)]) },
            ScreenTools.Monitors, input).Should().BeTrue();
    }

    [Fact]
    public void Each_inventory_reply_matches_only_its_own_tool()
    {
        var input = InventoryInput("{}");
        var applications = ListReply(new(Applications: new([Application()], 1, null)));
        var processes = ListReply(new(Processes: new([new ProcessRecord("svchost", 4, null, null, 12, null)], 1, null)));
        var services = ListReply(new(Services: new([new ServiceRecord("Spooler", "Print Spooler", "Running", "Automatic")], 1, null)));
        ScreenTools.Matches(applications, ScreenTools.Applications, input).Should().BeTrue();
        ScreenTools.Matches(processes, ScreenTools.Processes, input).Should().BeTrue();
        ScreenTools.Matches(services, ScreenTools.Services, input).Should().BeTrue();
        ScreenTools.Matches(applications, ScreenTools.Processes, input).Should().BeFalse();
        ScreenTools.Matches(processes, ScreenTools.Services, input).Should().BeFalse();
        ScreenTools.Matches(services, ScreenTools.Applications, input).Should().BeFalse();
        ScreenTools.Matches(applications, "other.tool", input).Should().BeFalse();
        ScreenTools.Matches(applications, ScreenTools.Applications, new(null)).Should().BeFalse();
        ScreenTools.Matches(applications with { Images = [TwoImages[0]] }, ScreenTools.Applications, input).Should().BeFalse();
        ScreenTools.Matches(applications with { Reason = "observed" }, ScreenTools.Applications, input).Should().BeFalse();
    }

    [Theory]
    [InlineData("{}", 0, 0, null, true)]
    [InlineData("""{"offset":1}""", 0, 0, null, false)]
    [InlineData("{}", 0, 1, null, false)]
    [InlineData("{}", 0, 0, 0, false)]
    [InlineData("{}", 3, 3, null, true)]
    [InlineData("""{"count":2}""", 3, 2, 2, true)]
    [InlineData("""{"offset":1,"count":2}""", 3, 2, null, true)]
    [InlineData("""{"offset":2,"count":1}""", 3, 1, null, true)]
    [InlineData("""{"offset":3}""", 3, 1, null, false)]
    [InlineData("""{"offset":5}""", 3, 1, null, false)]
    [InlineData("{}", 3, 0, null, false)]
    [InlineData("""{"count":1}""", 3, 2, 2, false)]
    [InlineData("""{"offset":2}""", 3, 2, null, false)]
    [InlineData("{}", 3, 2, null, false)]
    [InlineData("{}", 3, 3, 3, false)]
    [InlineData("{}", 3, 2, 1, false)]
    public void Inventory_pages_must_be_exact_for_the_requested_window(string json, int total, int records, int? next, bool valid)
    {
        var page = new InventoryPage<ApplicationWindowRecord>([.. Enumerable.Repeat(Application(), records)], total, next);
        ScreenTools.Matches(ListReply(new(Applications: page)), ScreenTools.Applications, InventoryInput(json)).Should().Be(valid);
    }

    [Fact]
    public void Malformed_inventory_pages_are_rejected()
    {
        var input = InventoryInput("{}");
        foreach (var page in new[]
        {
            new InventoryPage<ApplicationWindowRecord>(null!, 0, null),
            new InventoryPage<ApplicationWindowRecord>([], -1, null),
            new InventoryPage<ApplicationWindowRecord>([Application(), null!], 2, null),
        })
        {
            ScreenTools.Matches(ListReply(new(Applications: page)), ScreenTools.Applications, input).Should().BeFalse();
        }
    }

    internal static CapabilityReply CaptureReply(ImmutableArray<CapturedScreenImage>? images = null)
    {
        var captured = images ?? TwoImages;
        return new CapabilityReply(CapabilityOutcome.Succeeded, ScreenTools.CaptureReason, Screen: new(Capture: new("all monitors",
            [.. captured.Select((image, index) => new ScreenCaptureItem(index, image.Label, image.Width, image.Height, image.Digest))])))
        { Images = captured };
    }

    internal static IEnumerable<CapabilityReply> OtherPayloads(CapabilityReply reply) =>
    [
        reply with { Capabilities = new([], 0, null) },
        reply with { Descriptor = ReadOnlyCapabilityCatalog.Descriptors[0] },
        reply with { Version = new("1", "test") },
        reply with { Readiness = new([], 0, null) },
        reply with { Runtimes = new([], 0, null) },
        reply with { Runtime = new("test", RuntimeLocality.Local, CapabilityAvailability.Available, null, "test", null, false) },
        reply with { WebPage = new(HostRequest.Create(RequestOrigin.LocalUi), new("https://example.com/"),
            new("https://example.com/"), DateTimeOffset.UnixEpoch, "text", false, "text/plain") },
        reply with { Mcp = new("mcp.read", new string('a', 64), DateTimeOffset.UnixEpoch, "text", null) },
        reply with { Sessions = new([], 0, null) },
        reply with { Customizations = new([], 0, null) },
        reply with { Settings = new([], 0, null) },
        reply with { SessionMetrics = new(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 0, 0, 0, 0, 0, []) },
        reply with { ProviderSettings = new() },
        reply with { Maintenance = new("1.0.0", ReleaseChannel.Production, ReleaseAvailability.Available,
            "Installer started, not installed.", "1.2.3", InstallerStartOutcome.Started) },
        reply with { SessionMetadata = SessionMetadataTests.Snapshot() },
    ];

    private static CapabilityInputResult CaptureInput() => CapabilityInputPolicy.Read(ScreenTools.CaptureDescriptor, "{}");
    private static CapabilityInputResult MonitorsInput() => CapabilityInputPolicy.Read(ScreenTools.MonitorsDescriptor, "{}");
    private static CapabilityInputResult InventoryInput(string json) => CapabilityInputPolicy.Read(ScreenTools.ApplicationsDescriptor, json);

    private static CapabilityReply ListReply(ScreenToolResult screen) =>
        new(CapabilityOutcome.Succeeded, ScreenTools.ListReason, Screen: screen);

    private static MonitorObservation Monitor(int number) =>
        new(number, $"Display {number}", number == 1, (number - 1) * 1920, 0, 1920, 1080, 100, 0);

    private static ApplicationWindowRecord Application() => new("Notepad", "notepad", 42, "notes.txt - Notepad", 1, true);
}
