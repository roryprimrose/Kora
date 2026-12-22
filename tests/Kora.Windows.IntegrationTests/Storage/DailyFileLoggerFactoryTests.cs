using System.Diagnostics;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Auditing;
using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Kora.Windows.IntegrationTests.Storage;

[Collection(nameof(ProcessGlobalEvidenceTestGroup))]
public sealed class DailyFileLoggerFactoryTests
{
    [Fact]
    public void Production_calendar_configuration_explicitly_disables_size_cutoff_without_new_roll_names()
    {
        var root = SourceRoot();
        File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"))
            .Should().Contain("DailyFileLoggerFactory.Create(paths, fileHealth)")
            .And.Contain("services.AddSingleton<ILoggerProvider>(provider => new EvidenceLoggerProvider(")
            .And.Contain("provider.GetRequiredService<WindowsSegmentedEvidenceSink>()")
            .And.Contain("requiredOrdinaryCopy: fileSink");
        // The 1 GiB boundary is checked at the production configuration seam, not with a huge file.
        File.ReadAllText(Path.Combine(root, "src", "Kora", "DailyFileLoggerFactory.cs"))
            .Should().Contain("fileSizeLimitBytes: null")
            .And.Contain("rollingInterval: RollingInterval.Day")
            .And.Contain("retainedFileCountLimit: 30")
            .And.Contain("retainedFileTimeLimit: TimeSpan.FromDays(30)")
            .And.Contain("rollOnFileSizeLimit: false")
            .And.Contain("shared: false")
            .And.Contain("DailyLogFilePolicy.RollingName");
    }

    [Fact]
    public void Production_logging_is_activated_before_the_startup_root_is_created()
    {
        var source = File.ReadAllText(Path.Combine(SourceRoot(), "src", "Kora", "Program.cs"));
        var startup = source.IndexOf("using (var startup = HostActivity.BeginRoot(", StringComparison.Ordinal);
        startup.Should().BeGreaterThan(0);
        source.IndexOf("provider = services.BuildServiceProvider();", StringComparison.Ordinal)
            .Should().BeGreaterThan(0).And.BeLessThan(startup);
        source.IndexOf("var startupLogger = provider.GetRequiredService<ILoggerFactory>()", StringComparison.Ordinal)
            .Should().BeGreaterThan(0).And.BeLessThan(startup,
                "DI must install the evidence listener before ActivitySource attempts the startup root");
    }

    private static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Source root unavailable.");
    }

    [WindowsFact]
    public void File_log_records_every_entry_in_utc_and_keeps_its_trace_identity()
    {
        using var paths = new OwnedStorageFixture();
        var health = new FileEvidenceHealth();
        var local = new DateTimeOffset(2026, 11, 30, 22, 3, 33, TimeSpan.FromHours(11));
        var trace = ActivityTraceId.CreateRandom();
        var span = ActivitySpanId.CreateRandom();
        try
        {
            using (var logger = Kora.DailyFileLoggerFactory.Create(paths, health))
            {
                logger.Write(new Serilog.Events.LogEvent(local, Serilog.Events.LogEventLevel.Information, null,
                    new Serilog.Parsing.MessageTemplateParser().Parse("Local clock entry"), [], trace, span));
                logger.Write(new Serilog.Events.LogEvent(local.ToUniversalTime(), Serilog.Events.LogEventLevel.Information, null,
                    new Serilog.Parsing.MessageTemplateParser().Parse("UTC clock entry"), [], trace, span));
            }
            var path = Directory.GetFiles(Path.Combine(paths.LocalRoot, DailyLogFilePolicy.DirectoryName)).Single();
            var entries = File.ReadAllLines(path).Select(line => JsonElement.Parse(line)).ToArray();

            entries.Should().HaveCount(2);
            foreach (var entry in entries)
            {
                entry.GetProperty("Timestamp").GetString().Should().Be("2026-11-30T11:03:33.0000000+00:00");
                entry.GetProperty("TraceId").GetString().Should().Be(trace.ToHexString());
                entry.GetProperty("SpanId").GetString().Should().Be(span.ToHexString());
            }
        }
        finally { Serilog.Debugging.SelfLog.Disable(); }
    }

    [WindowsFact]
    public void Production_file_sink_round_trips_every_typed_pair_across_reopening_and_sticky_failure_stops_admission()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        var expected = new List<AuditEnvelope>();
        try
        {
            for (var batch = 0; batch < 2; batch++)
            {
                var health = new FileEvidenceHealth();
                using var logger = Kora.DailyFileLoggerFactory.Create(paths, health);
                var sink = new Kora.FileEvidenceSink(logger, health);
                for (var index = 0; index < 33; index++)
                {
                    var audit = Audit();
                    using var host = HostActivity.BeginAudit(HostRequest.Create(RequestOrigin.LocalUi), audit);
                    foreach (var outcome in new[] { SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded })
                    {
                        var envelope = new AuditEnvelope(Diagnostic(host), audit.WithOutcome(outcome));
                        sink.WriteAudit(envelope);
                        expected.Add(envelope);
                    }
                }
                var before = ReadCopies(paths);
                before.Should().HaveCount(expected.Count);
                health.Fail();
                var auditWrite = () => sink.WriteAudit(expected[^1]);
                auditWrite.Should().Throw<IOException>();
                var report = () => sink.Report(new(DateTimeOffset.UtcNow, sink.Name, EvidenceGapReason.SinkFailure, null, null));
                report.Should().Throw<IOException>();
                ReadCopies(paths).Should().BeEquivalentTo(before, options => options.WithStrictOrdering());
            }
            var copies = ReadCopies(paths);
            copies.Should().HaveCount(132);
            copies.Select(copy => copy.Diagnostic.EvidenceId).Should().OnlyHaveUniqueItems()
                .And.Equal(expected.Select(copy => copy.Diagnostic.EvidenceId));
            copies.Should().BeEquivalentTo(expected, options => options.WithStrictOrdering());
            Directory.GetFiles(Path.Combine(paths.LocalRoot, DailyLogFilePolicy.DirectoryName)).Should().ContainSingle();
        }
        finally { Serilog.Debugging.SelfLog.Disable(); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Required_terminal_failure_attempts_independent_real_sink_reports_gap_and_never_returns_success(bool fileFails)
    {
        using var paths = new OwnedStorageFixture();
        var health = new FileEvidenceHealth();
        var checkpoint = new FailedCommit();
        var database = new WindowsSqliteEvidenceSink(paths, null, null, checkpoint);
        var gaps = new Gaps();
        try
        {
            using var fileLogger = Kora.DailyFileLoggerFactory.Create(paths, health);
            var file = new Kora.FileEvidenceSink(fileLogger, health);
            var provider = new EvidenceLoggerProvider([file, database], gaps);
            var audit = Audit();
            IOException? denied = null;
            Exception? shutdown;
            using (var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request))
            {
                try
                {
                    using var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(provider));
                    var bridge = new LoggerSecurityAuditLog(factory.CreateLogger<LoggerSecurityAuditLog>());
                    bridge.Write(audit);
                    if (fileFails) { health.Fail(); }
                    else { checkpoint.Fail = true; }

                    var terminal = () => bridge.Write(audit.WithOutcome(SecurityAuditOutcome.Succeeded));
                    terminal.Should().Throw<IOException>();
                    var later = () => bridge.Write(Audit());
                    denied = later.Should().Throw<IOException>().Which;
                }
                finally { shutdown = Record.Exception(provider.Dispose); }
            }
            var failingSink = fileFails ? file.Name : database.Name;
            var (retained, cause) = AssertRetainedActivityFailure(shutdown, gaps.Items, failingSink);
            denied!.InnerException.Should().BeSameAs(retained);
            if (!fileFails) { checkpoint.Failures.Should().Contain(cause); }
            var copies = ReadCopies(paths);
            copies.Should().HaveCount(fileFails ? 1 : 2);
            copies[0].Audit.Should().BeEquivalentTo(audit);
            using var lease = database.AcquireReadLease(TestContext.Current.CancellationToken);
            using var connection = database.OpenReadOnly(TestContext.Current.CancellationToken);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT envelope FROM security_audit_events ORDER BY audit_sequence;";
            using var rows = command.ExecuteReader();
            var stored = new List<AuditEnvelope>();
            while (rows.Read()) { stored.Add(WindowsSqliteEvidenceSink.DecodeAudit(rows.GetString(0))); }
            stored.Should().HaveCount(fileFails ? 2 : 1);
            stored[0].Audit.Should().BeEquivalentTo(audit);
            if (fileFails)
            {
                stored[^1].Audit.Should().BeEquivalentTo(audit.WithOutcome(SecurityAuditOutcome.Succeeded));
            }
            else
            {
                copies[^1].Audit.Should().BeEquivalentTo(audit.WithOutcome(SecurityAuditOutcome.Succeeded));
            }
        }
        finally { Serilog.Debugging.SelfLog.Disable(); }
    }

    private static (IOException Retained, IOException Cause) AssertRetainedActivityFailure(Exception? shutdown,
        IReadOnlyCollection<EvidenceGap> gaps, string failingSink)
    {
        var retained = shutdown.Should().BeOfType<IOException>().Which.InnerException.Should().BeOfType<AggregateException>()
            .Which.InnerExceptions.Should().ContainSingle().Which.Should().BeOfType<IOException>().Which;
        var delivery = retained.InnerException.Should().BeOfType<AggregateException>()
            .Which.InnerExceptions.Should().ContainSingle().Which.Should().BeOfType<IOException>().Which;
        var cause = delivery.InnerException.Should().BeOfType<AggregateException>()
            .Which.InnerExceptions.Should().ContainSingle().Which;
        gaps.Should().OnlyContain(gap => gap.Reason == EvidenceGapReason.SinkFailure
            && (string.Equals(gap.Sink, failingSink, StringComparison.Ordinal)
                || string.Equals(gap.Sink, ActivityCaptureGap, StringComparison.Ordinal)));
        var capture = gaps.First(gap => string.Equals(gap.Sink, ActivityCaptureGap, StringComparison.Ordinal));
        capture.ExceptionType.Should().Be(typeof(IOException).FullName);
        gaps.Should().ContainSingle(gap => string.Equals(gap.Sink, failingSink, StringComparison.Ordinal)
            && gap.EvidenceId == capture.EvidenceId).Which.ExceptionType.Should().Be(typeof(IOException).FullName);
        return (retained, cause.Should().BeOfType<IOException>().Which);
    }

    private const string ActivityCaptureGap = "activity.capture";

    private static List<AuditEnvelope> ReadCopies(OwnedStorageFixture paths)
    {
        var result = new List<AuditEnvelope>();
        foreach (var path in Directory.GetFiles(Path.Combine(paths.LocalRoot, DailyLogFilePolicy.DirectoryName)))
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                using var json = JsonDocument.Parse(line);
                var properties = json.RootElement.GetProperty("Properties");
                if (!properties.TryGetProperty("TypedAuditEnvelope", out var audit)) { continue; }
                properties.GetProperty("EvidenceAuthority").GetString().Should().Be("TypedAuditCopy");
                var diagnostic = WindowsSqliteEvidenceSink.DecodeDiagnostic(properties.GetProperty("EvidenceEnvelope").GetString()!);
                var typed = JsonSerializer.Deserialize<SecurityAuditEvent>(audit.GetString()!)!;
                properties.GetProperty("EvidenceId").GetGuid().Should().Be(diagnostic.EvidenceId.Value);
                result.Add(new(diagnostic, typed));
            }
        }
        return result;
    }

    private static SecurityAuditEvent Audit() => new(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
        "fixture.audit", SecurityAuditOutcome.Requested, SecurityAuditInitiator.LocalUser, "application.current", Guid.NewGuid());

    private static DiagnosticEnvelope Diagnostic(HostActivity host) => new(1, new(Guid.NewGuid()), DateTimeOffset.UtcNow,
        1, "AuditFixture", "Information", "Kora.Tests", "Content-free audit fixture.",
        new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), [], TraceSnapshot.Capture(host.Activity),
        host.Request, null, host.CorrelationId, host.ApprovalId);

    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private sealed class Gaps : IEvidenceGapReporter
    {
        internal List<EvidenceGap> Items { get; } = [];
        public void Report(EvidenceGap gap) => Items.Add(gap);
    }

    private sealed class FailedCommit : ISqliteTransactionCheckpoint
    {
        internal bool Fail { get; set; }
        internal List<IOException> Failures { get; } = [];
        public void BeforeWrite(SqliteConnection connection, SqliteTransaction transaction) { }
        public void BeforeCommit(SqliteConnection connection, SqliteTransaction transaction)
        {
            if (!Fail) { return; }
            var failure = new IOException("Synthetic required audit commit failure.");
            Failures.Add(failure);
            throw failure;
        }
    }
}
