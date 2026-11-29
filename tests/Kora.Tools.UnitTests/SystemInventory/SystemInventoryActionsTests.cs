using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Tools.SystemInventory;

namespace Kora.Tools.UnitTests.SystemInventory;

public sealed class SystemInventoryActionsTests
{
    private static readonly ApplicationWindowRecord[] Applications =
    [
        new("Beta", "proc-one", 1, "Doc", 1, false),
        new("alpha", "proc-two", 2, "Sheet", 1, false),
        new("Zed", "proc-three", 3, "Editor", null, true),
    ];

    private static readonly ProcessRecord[] Processes =
    [
        new("svchost", 8, "Host Process", null, 10, null),
        new("svchost", 4, "Host Process", null, 12, null),
        new("Code", 100, "Visual Studio Code", "Readme - VS Code", 500, DateTimeOffset.UnixEpoch),
        new("audiodg", 50, null, null, 3, DateTimeOffset.UnixEpoch.AddHours(1)),
    ];

    private static readonly ServiceRecord[] Services =
    [
        new("wuauserv", "Windows Update", "Running", "Manual"),
        new("a-svc", "print spooler", "Running", "Disabled"),
        new("Spooler", "Print Spooler", "Stopped", "Automatic"),
    ];

    [Fact]
    public async Task Applications_list_foreground_first_then_by_name_and_page_exactly()
    {
        var action = new SystemListApplications(new FakeSystemInventorySource { Applications = Applications });

        var first = await action.ExecuteAsync(new(0, 2, null), TestContext.Current.CancellationToken);
        var second = await action.ExecuteAsync(new(2, 2, null), TestContext.Current.CancellationToken);

        first.Screen!.Applications.Should().BeEquivalentTo(
            new InventoryPage<ApplicationWindowRecord>([Applications[2], Applications[1]], 3, 2));
        second.Screen!.Applications!.Records.Should().Equal(Applications[0]);
        second.Screen.Applications.NextOffset.Should().BeNull();
        ShouldMatch(first, ScreenTools.Applications, new(0, 2, null));
        ShouldMatch(second, ScreenTools.Applications, new(2, 2, null));
    }

    [Theory]
    [InlineData("ZED", 2)]
    [InlineData("PROC-TWO", 1)]
    [InlineData("sheet", 1)]
    public async Task Application_filter_matches_name_process_or_title_case_insensitively(string filter, int expected)
    {
        var action = new SystemListApplications(new FakeSystemInventorySource { Applications = Applications });

        var reply = await action.ExecuteAsync(new(0, 12, filter), TestContext.Current.CancellationToken);

        reply.Screen!.Applications!.Records.Should().Equal(Applications[expected]);
        reply.Screen.Applications.TotalRecords.Should().Be(1);
        ShouldMatch(reply, ScreenTools.Applications, new(0, 12, filter));
    }

    [Fact]
    public async Task Processes_order_by_name_then_id_and_filter_optional_detail()
    {
        var action = new SystemListProcesses(new FakeSystemInventorySource { Processes = Processes });

        var all = await action.ExecuteAsync(new(0, 12, null), TestContext.Current.CancellationToken);
        var described = await action.ExecuteAsync(new(0, 12, "studio"), TestContext.Current.CancellationToken);
        var titled = await action.ExecuteAsync(new(0, 12, "README"), TestContext.Current.CancellationToken);
        var named = await action.ExecuteAsync(new(0, 12, "Audio"), TestContext.Current.CancellationToken);

        all.Screen!.Processes!.Records.Select(record => record.ProcessId).Should().Equal(50, 100, 4, 8);
        described.Screen!.Processes!.Records.Should().Equal(Processes[2]);
        titled.Screen!.Processes!.Records.Should().Equal(Processes[2]);
        named.Screen!.Processes!.Records.Should().Equal(Processes[3]);
        ShouldMatch(all, ScreenTools.Processes, new(0, 12, null));
        ShouldMatch(described, ScreenTools.Processes, new(0, 12, "studio"));
    }

    [Fact]
    public async Task Services_order_by_display_name_then_exact_name_and_filter_both_names()
    {
        var action = new SystemListServices(new FakeSystemInventorySource { Services = Services });

        var all = await action.ExecuteAsync(new(0, 12, null), TestContext.Current.CancellationToken);
        var spooler = await action.ExecuteAsync(new(0, 12, "SPOOL"), TestContext.Current.CancellationToken);
        var update = await action.ExecuteAsync(new(0, 12, "wuau"), TestContext.Current.CancellationToken);

        all.Screen!.Services!.Records.Select(record => record.Name).Should().Equal("Spooler", "a-svc", "wuauserv");
        spooler.Screen!.Services!.Records.Select(record => record.Name).Should().Equal("Spooler", "a-svc");
        update.Screen!.Services!.Records.Should().Equal(Services[0]);
        ShouldMatch(all, ScreenTools.Services, new(0, 12, null));
        ShouldMatch(spooler, ScreenTools.Services, new(0, 12, "SPOOL"));
    }

    [Fact]
    public async Task Untrusted_text_is_bounded_and_made_printable_before_paging()
    {
        var source = new FakeSystemInventorySource
        {
            Applications = [new(new string('A', 70), new string('p', 70), 1, "a\u0007b\ud800c" + new string('t', 130), null, false)],
            Processes = [new(new string('n', 70), 1, new string('d', 100), new string('w', 130), 1, null)],
            Services = [new(new string('s', 70), new string('S', 70), new string('r', 70), new string('m', 70))],
        };

        var application = (await new SystemListApplications(source).ExecuteAsync(new(0, 1, null), TestContext.Current.CancellationToken))
            .Screen!.Applications!.Records.Single();
        var process = (await new SystemListProcesses(source).ExecuteAsync(new(0, 1, null), TestContext.Current.CancellationToken))
            .Screen!.Processes!.Records.Single();
        var service = (await new SystemListServices(source).ExecuteAsync(new(0, 1, null), TestContext.Current.CancellationToken))
            .Screen!.Services!.Records.Single();

        application.ApplicationName.Should().HaveLength(64);
        application.ProcessName.Should().HaveLength(64);
        application.Title.Should().StartWith("a b\uFFFDc").And.HaveLength(120);
        process.Name.Should().HaveLength(64);
        process.Description.Should().HaveLength(96);
        process.WindowTitle.Should().HaveLength(120);
        new[] { service.Name, service.DisplayName, service.Status, service.StartType }.Should().OnlyContain(value => value.Length == 64);
    }

    [Fact]
    public async Task Pages_are_trimmed_to_the_reply_byte_limit_with_an_exact_continuation()
    {
        var wide = new ApplicationWindowRecord(new string('é', 80), new string('ü', 80), 7, new string('ö', 150), 1, false);
        var source = new FakeSystemInventorySource { Applications = [.. Enumerable.Repeat(wide, 12)] };
        var query = new InventoryQuery(1, 12, null);

        var reply = await new SystemListApplications(source).ExecuteAsync(query, TestContext.Current.CancellationToken);

        var page = reply.Screen!.Applications!;
        page.Records.Should().NotBeEmpty().And.HaveCountLessThan(11);
        page.TotalRecords.Should().Be(12);
        page.NextOffset.Should().Be(1 + page.Records.Count);
        CapabilityReplyWire.IsWithinLimit(reply).Should().BeTrue();
        var oneMore = reply with { Screen = new(Applications: page with { Records = [.. page.Records, page.Records[0]] }) };
        CapabilityReplyWire.IsWithinLimit(oneMore).Should().BeFalse();
        ShouldMatch(reply, ScreenTools.Applications, query);
    }

    [Fact]
    public async Task Empty_inventory_is_an_empty_first_page_and_later_offsets_are_out_of_range()
    {
        var source = new FakeSystemInventorySource { Services = Services };
        var action = new SystemListServices(source);

        var none = await action.ExecuteAsync(new(0, 12, "no such service"), TestContext.Current.CancellationToken);
        none.Screen!.Services.Should().BeEquivalentTo(new InventoryPage<ServiceRecord>([], 0, null));
        ShouldMatch(none, ScreenTools.Services, new(0, 12, "no such service"));

        (await action.ExecuteAsync(new(1, 12, "no such service"), TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "page-out-of-range"));
        (await action.ExecuteAsync(new(3, 12, null), TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "page-out-of-range"));
        var last = await action.ExecuteAsync(new(2, 12, null), TestContext.Current.CancellationToken);
        last.Screen!.Services!.Records.Should().ContainSingle();
        ShouldMatch(last, ScreenTools.Services, new(2, 12, null));
    }

    [Fact]
    public async Task Native_failures_are_unavailable_and_cancellation_propagates()
    {
        var source = new FakeSystemInventorySource { Applications = Applications, Failure = new InvalidOperationException("native") };
        (await new SystemListApplications(source).ExecuteAsync(new(0, 12, null), TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "inventory-unavailable"));
        (await new SystemListProcesses(source).ExecuteAsync(new(0, 12, null), TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "inventory-unavailable"));
        source.Failure = new ObjectDisposedException("native");
        (await new SystemListServices(source).ExecuteAsync(new(0, 12, null), TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "inventory-unavailable"));

        source.Failure = null;
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await FluentActions.Awaiting(() => new SystemListApplications(source).ExecuteAsync(new(0, 12, null), cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        source.Failure = new OperationCanceledException();
        await FluentActions.Awaiting(() => new SystemListServices(source).ExecuteAsync(new(0, 12, null), CancellationToken.None))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Queries_outside_the_admitted_bounds_are_rejected_before_reading()
    {
        var source = new FakeSystemInventorySource { Processes = Processes };
        var action = new SystemListProcesses(source);

        await FluentActions.Awaiting(() => action.ExecuteAsync(null!, CancellationToken.None)).Should().ThrowAsync<ArgumentNullException>();
        foreach (var query in new InventoryQuery[] { new(-1, 1, null), new(0, 0, null), new(0, 13, null) })
        {
            await FluentActions.Awaiting(() => action.ExecuteAsync(query, CancellationToken.None))
                .Should().ThrowAsync<ArgumentOutOfRangeException>();
        }
        source.Reads.Should().Be(0);
    }

    private static void ShouldMatch(CapabilityReply reply, string id, InventoryQuery query)
    {
        reply.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        reply.Reason.Should().Be(ScreenTools.ListReason);
        ScreenTools.Matches(reply, id, new(null, Inventory: query)).Should().BeTrue();
        var input = query.Filter is null
            ? JsonSerializer.Serialize(new { offset = query.Offset, count = query.Count })
            : JsonSerializer.Serialize(new { offset = query.Offset, count = query.Count, query = query.Filter });
        var call = ((ModelAssistantToolCalls)ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(
            $$"""{"kind":"toolCalls","calls":[{"callId":"inv_1","capabilityId":"{{id}}","input":{{input}}}]}"""))).Calls.Single();
        ModelToolProtocol.CreateToolResult(call, reply).Images.Should().BeEmpty();
    }
}
