using AwesomeAssertions;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.IntegrationTests.Presentation;

public sealed class StartupPhaseTimingsTests
{
    [Fact]
    public void Buffered_checkpoints_retain_monotonic_durations_instead_of_the_later_emission_time()
    {
        var time = new MonotonicTime();
        var timings = new StartupPhaseTimings(time.GetTimestamp(), time);
        var logger = new CaptureLogger();
        time.Advance(TimeSpan.FromMilliseconds(15));
        timings.Mark(StartupPhase.ManagedEntryPreparation);
        time.Advance(TimeSpan.FromSeconds(2));
        timings.Mark(StartupPhase.InstanceVerification);
        logger.Entries.Should().BeEmpty();

        time.Advance(TimeSpan.FromHours(1));
        timings.WriteTo(logger);

        logger.Entries.Should().HaveCount(2);
        logger.Entries[0]["StartupPhase"].Should().Be(StartupPhase.ManagedEntryPreparation);
        logger.Entries[0]["PhaseMilliseconds"].Should().Be(15d);
        logger.Entries[0]["SinceManagedEntryMilliseconds"].Should().Be(15d);
        logger.Entries[1]["StartupPhase"].Should().Be(StartupPhase.InstanceVerification);
        logger.Entries[1]["PhaseMilliseconds"].Should().Be(2000d);
        logger.Entries[1]["SinceManagedEntryMilliseconds"].Should().Be(2015d);
        foreach (var entry in logger.Entries)
        {
            entry.Keys.Should().BeEquivalentTo(
                "StartupPhase", "PhaseMilliseconds", "SinceManagedEntryMilliseconds", "{OriginalFormat}");
        }

        timings.WriteTo(logger);
        logger.Entries.Should().HaveCount(2);
    }

    private sealed class MonotonicTime : TimeProvider
    {
        private long timestamp = 123456;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => timestamp;
        public override DateTimeOffset GetUtcNow() =>
            throw new InvalidOperationException("Startup duration capture must not read the wall clock.");
        internal void Advance(TimeSpan duration) => timestamp += (long)duration.TotalMilliseconds;
    }

    private sealed class CaptureLogger : ILogger
    {
        internal List<Dictionary<string, object?>> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var properties = state.Should().BeAssignableTo<IEnumerable<KeyValuePair<string, object?>>>().Subject;
            Entries.Add(properties.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        }
    }
}
