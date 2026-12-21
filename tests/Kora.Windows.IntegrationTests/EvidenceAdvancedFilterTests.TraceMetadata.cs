using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class EvidenceAdvancedFilterTests
{
    private static async Task<EvidencePage> ReadPageAsync(IEvidenceReader reader, EvidenceQuery query)
    {
        using var inspection = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Evidence);
        return await WindowsDailyEvidenceReaderTests.Service(reader).QueryAsync(query, null, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(EvidenceSource.All)]
    [InlineData(EvidenceSource.Log)]
    [InlineData(EvidenceSource.DailyLog)]
    [InlineData(EvidenceSource.CombinedLog)]
    public async Task ObservedParentKindUsesOnlyValidatedRetainedTraceAndComposesWithExactParent(EvidenceSource source)
    {
        using var fixture = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var sink = new WindowsSqliteEvidenceSink(fixture, timeProvider: new Clock());
        var owner = HostRequest.Create(RequestOrigin.LocalUi);
        var envelopes = new List<DiagnosticEnvelope>();
        string parentId;
        using (var producer = HostActivity.BeginRoot(owner, HostActivityLayer.Application, HostOperation.Request))
        {
            parentId = TraceSnapshot.Capture(producer.Activity)!.SpanId;
            var templates = WindowsDailyEvidenceReaderTests.Produce(owner, 3);
            for (var index = 0; index < templates.Length; index++)
            {
                using var child = index == 2 ? HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Request) : null;
                var envelope = templates[index] with
                {
                    Trace = index == 0 ? null : TraceSnapshot.Capture(child?.Activity ?? producer.Activity),
                    Host = index == 0 ? null : owner,
                    Properties = index == 0 ? new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                    {
                        ["kora.bootstrap"] = new(EvidenceValueKind.Boolean, "false"),
                        ["kora.evidence.gap"] = new(EvidenceValueKind.Text, "MissingHostContext"),
                    } : templates[index].Properties,
                };
                envelopes.Add(envelope);
                sink.WriteDiagnostic(envelope);
            }
        }
        WindowsDailyEvidenceReaderTests.Write(fixture, "kora-20261010.log", envelopes);
        var reader = new WindowsEvidenceReader(new(sink), new(fixture));
        foreach (var kind in Enum.GetValues<TraceParentKind>())
        {
            var query = new EvidenceQuery { Source = source, TraceParentKind = kind };
            var page = await ReadPageAsync(reader, query);
            var copies = source == EvidenceSource.CombinedLog ? 2 : 1;
            page.Records.Should().HaveCount((kind == TraceParentKind.Any ? 3 : 1) * copies);
            page.Records.Should().OnlyContain(record => kind == TraceParentKind.Any
                || record.Trace != null && (kind == TraceParentKind.ObservedRoot) == (record.Trace.ParentSpanId == null));
            var exact = await ReadPageAsync(reader, query with { ParentSpanId = parentId });
            exact.Records.Should().HaveCount(kind == TraceParentKind.ObservedRoot ? 0 : copies);
        }
    }

    [WindowsFact]
    public async Task SqliteSpansMatchExactVersionAvailabilityNameKindAndFlagsWithoutInventingAuthority()
    {
        using var fixture = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var sink = new WindowsSqliteEvidenceSink(fixture, timeProvider: new Clock());
        var owner = HostRequest.Create(RequestOrigin.LocalUi);
        var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
            ActivityTraceFlags.None, "Kora.Core", null, "request", ActivityKind.Client);
        foreach (var version in new[] { null, "1", "2" })
        foreach (var kind in Enum.GetValues<ActivityKind>())
        foreach (var flags in new[] { ActivityTraceFlags.None, ActivityTraceFlags.Recorded })
        {
            sink.WriteActivity(new(new(Guid.NewGuid()), trace with { SourceVersion = version, Kind = kind, Flags = flags },
                owner, Edge, Edge, HostOperationOutcome.Completed, []));
        }
        var reader = new WindowsSqliteEvidenceReader(sink);
        var query = new EvidenceQuery
        {
            Source = EvidenceSource.Span, TraceSource = trace.Source, ActivityName = trace.Name,
            ActivityKind = trace.Kind, TraceFlags = trace.Flags,
        };
        foreach (var availability in Enum.GetValues<TraceSourceVersionAvailability>())
        {
            var page = await ReadPageAsync(reader, query with
            {
                TraceSourceVersionAvailability = availability,
                TraceSourceVersion = availability == TraceSourceVersionAvailability.Exact ? "1" : null,
            });
            page.Records.Should().HaveCount(availability == TraceSourceVersionAvailability.Any ? 3
                : availability == TraceSourceVersionAvailability.Present ? 2 : 1);
            page.Records.Should().OnlyContain(record => record.Trace!.Kind == trace.Kind && record.Trace.Flags == trace.Flags);
            Encoding.UTF8.GetString(DurableEvidenceQuery.Serialize(page)).Should().NotContain("Baggage").And.NotContain("Tags").And.NotContain("Credentials");
        }
        var different = await ReadPageAsync(reader, query with
        {
            TraceSourceVersionAvailability = TraceSourceVersionAvailability.Exact, TraceSourceVersion = "01",
        });
        different.Records.Should().BeEmpty();
        (await ReadPageAsync(reader, new() { Source = EvidenceSource.Span })).Records.Should().HaveCount(30);
    }

    [Theory]
    [InlineData(EvidenceSource.All)]
    [InlineData(EvidenceSource.Log)]
    [InlineData(EvidenceSource.DailyLog)]
    [InlineData(EvidenceSource.CombinedLog)]
    public async Task DiagnosticSourcesUseTheSameTraceMatcherAndExactCase(EvidenceSource source)
    {
        using var fixture = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var sink = new WindowsSqliteEvidenceSink(fixture, timeProvider: new Clock());
        var owner = HostRequest.Create(RequestOrigin.LocalUi);
        DiagnosticEnvelope envelope;
        using (var producer = HostActivity.BeginRoot(owner, HostActivityLayer.Application, HostOperation.Request))
        {
            envelope = WindowsDailyEvidenceReaderTests.Produce(owner, 1)[0] with { Trace = TraceSnapshot.Capture(producer.Activity) };
            sink.WriteDiagnostic(envelope);
        }
        WindowsDailyEvidenceReaderTests.Write(fixture, "kora-20261010.log", [envelope]);
        var reader = new WindowsEvidenceReader(new(sink), new(fixture));
        var trace = envelope.Trace!;
        var query = new EvidenceQuery
        {
            Source = source, TraceSource = trace.Source, TraceSourceVersion = trace.SourceVersion,
            TraceSourceVersionAvailability = TraceSourceVersionAvailability.Exact,
            ActivityName = trace.Name, ActivityKind = trace.Kind, TraceFlags = trace.Flags, SpanId = trace.SpanId,
        };
        (await ReadPageAsync(reader, query)).Records.Should().HaveCount(source == EvidenceSource.CombinedLog ? 2 : 1);
        (await ReadPageAsync(reader, query with { TraceSource = trace.Source.ToLowerInvariant() })).Records.Should().BeEmpty();
        (await ReadPageAsync(reader, query with { SpanId = new string('f', 16) })).Records.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Source", "Other")]
    [InlineData("SourceVersion", "")]
    [InlineData("SourceVersion", " 1")]
    [InlineData("Name", "request ")]
    [InlineData("Kind", "Unknown")]
    [InlineData("Flags", "2")]
    [InlineData("SourceVersion", null)]
    [InlineData("Flags", null)]
    [InlineData("Kind", null)]
    [InlineData("ParentSpanId", null)]
    public async Task DailyInvalidCompleteTraceFailsBeforeNonmatchingMetadataCanHideIt(string field, string? value)
    {
        using var fixture = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var envelope = WindowsDailyEvidenceReaderTests.Produce(HostRequest.Create(RequestOrigin.LocalUi), 1)[0];
        var payload = JsonNode.Parse(WindowsSqliteEvidenceSink.EncodeDailyDiagnostic(envelope))!;
        if (value is null) { payload["Trace"]!.AsObject().Remove(field); }
        else { payload["Trace"]![field] = value; }
        WindowsDailyEvidenceReaderTests.Write(fixture, "kora-20261010.log", [envelope]);
        var outer = JsonNode.Parse(WindowsDailyEvidenceReaderTests.Line(envelope))!;
        outer["Properties"]!["EvidenceEnvelope"] = payload.ToJsonString();
        await File.WriteAllTextAsync(Path.Combine(fixture.LocalRoot, "Logs", "kora-20261010.log"),
            outer.ToJsonString() + "\n", new UTF8Encoding(false), TestContext.Current.CancellationToken);
        var page = await ReadPageAsync(new WindowsDailyEvidenceReader(fixture), new()
        {
            Source = EvidenceSource.DailyLog, TraceParentKind = TraceParentKind.ObservedChild, TraceSource = "nonmatching",
        });
        page.Status.Should().Be(EvidencePageStatus.Corrupt);
        page.Records.Should().BeEmpty();
        page.Cursor.Should().BeNull();
    }
}
