using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.Hosting;

[Collection("Host tracing")]
public sealed class DeferredStartupRetentionTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public DeferredStartupRetentionTests() => ActivitySource.AddActivityListener(listener);

    public void Dispose() => listener.Dispose();

    [Fact]
    public async Task Nothing_runs_until_started_and_each_step_runs_once_under_a_host_system_retention_owner()
    {
        var logger = new Recorder();
        var owners = new List<(RequestOrigin Origin, bool Stopped)>();
        var order = new List<DeferredStartupRetentionStep>();
        Func<CancellationToken, Task> Step(DeferredStartupRetentionStep step) => _ =>
        {
            var owner = HostActivity.RequireCurrent();
            owners.Add((owner.Request.Origin, owner.Activity!.IsStopped));
            order.Add(step);
            return Task.CompletedTask;
        };
        await using var retention = new DeferredStartupRetention([
            (DeferredStartupRetentionStep.Sessions, Step(DeferredStartupRetentionStep.Sessions)),
            (DeferredStartupRetentionStep.Diagnostics, Step(DeferredStartupRetentionStep.Diagnostics)),
            (DeferredStartupRetentionStep.Audit, Step(DeferredStartupRetentionStep.Audit)),
        ], logger);

        await retention.Completion;
        order.Should().BeEmpty();

        retention.Start();
        retention.Start();
        await retention.Completion.WaitAsync(TestContext.Current.CancellationToken);

        order.Should().Equal(DeferredStartupRetentionStep.Sessions, DeferredStartupRetentionStep.Diagnostics,
            DeferredStartupRetentionStep.Audit);
        owners.Should().AllSatisfy(owner => owner.Should().Be((RequestOrigin.HostSystem, false)));
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_step_is_logged_with_its_exception_and_later_independent_steps_still_run()
    {
        var logger = new Recorder();
        var failure = new InvalidDataException("damaged");
        var ran = new List<DeferredStartupRetentionStep>();
        await using var retention = new DeferredStartupRetention([
            (DeferredStartupRetentionStep.Sessions, _ => Task.FromException(failure)),
            // A cancellation Kora didn't request is a failure, not a shutdown.
            (DeferredStartupRetentionStep.Diagnostics, _ => throw new OperationCanceledException()),
            (DeferredStartupRetentionStep.Audit, _ =>
            {
                ran.Add(DeferredStartupRetentionStep.Audit);
                return Task.CompletedTask;
            }),
        ], logger);

        retention.Start();
        await retention.Completion.WaitAsync(TestContext.Current.CancellationToken);

        ran.Should().Equal(DeferredStartupRetentionStep.Audit);
        logger.Entries.Should().HaveCount(2).And.AllSatisfy(entry => entry.Level.Should().Be(LogLevel.Error));
        logger.Entries[0].Exception.Should().BeSameAs(failure);
        logger.Entries[0].Message.Should().Contain(nameof(DeferredStartupRetentionStep.Sessions));
        logger.Entries[1].Exception.Should().BeOfType<OperationCanceledException>();
        logger.Entries[1].Message.Should().Contain(nameof(DeferredStartupRetentionStep.Diagnostics));
    }

    [Fact]
    public async Task Preparation_failure_does_not_log_the_rejected_record_or_exception()
    {
        var logger = new Recorder();
        await using var retention = new DeferredStartupRetention([
            (DeferredStartupRetentionStep.EvidencePreparation, _ => Task.FromException(new InvalidDataException("private record"))),
        ], logger);
        retention.Start();
        await retention.Completion.WaitAsync(TestContext.Current.CancellationToken);
        var entry = logger.Entries.Should().ContainSingle().Which;
        entry.Exception.Should().BeNull();
        entry.Message.Should().Contain(nameof(InvalidDataException)).And.NotContain("private record");
    }

    [Fact]
    public async Task Disposal_cancels_and_joins_the_running_step_and_skips_the_rest()
    {
        var logger = new Recorder();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var laterRan = false;
        var retention = new DeferredStartupRetention([
            (DeferredStartupRetentionStep.Sessions, async token =>
            {
                entered.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }),
            (DeferredStartupRetentionStep.Audit, _ =>
            {
                laterRan = true;
                return Task.CompletedTask;
            }),
        ], logger);
        retention.Start();
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        var first = retention.DisposeAsync();
        var second = retention.DisposeAsync();
        await first;
        await second;

        retention.Completion.IsCompletedSuccessfully.Should().BeTrue();
        laterRan.Should().BeFalse();
        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Information);
        logger.Entries[0].Message.Should().Contain(nameof(DeferredStartupRetentionStep.Sessions));
    }

    [Fact]
    public async Task Cancellation_observed_between_steps_stops_before_the_next_step()
    {
        var logger = new Recorder();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var laterRan = false;
        var retention = new DeferredStartupRetention([
            // This step ignores its token, so the stop is observed before the following step.
            (DeferredStartupRetentionStep.Sessions, async _ =>
            {
                entered.SetResult();
                await release.Task;
            }),
            (DeferredStartupRetentionStep.Diagnostics, _ =>
            {
                laterRan = true;
                return Task.CompletedTask;
            }),
        ], logger);
        retention.Start();
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        var disposal = retention.DisposeAsync();
        release.SetResult();
        await disposal;

        laterRan.Should().BeFalse();
        logger.Entries.Should().ContainSingle().Which.Message.Should().Contain(nameof(DeferredStartupRetentionStep.Diagnostics));
    }

    [Fact]
    public async Task Disposal_before_start_never_runs_retention()
    {
        var ran = false;
        var retention = new DeferredStartupRetention([
            (DeferredStartupRetentionStep.Sessions, _ =>
            {
                ran = true;
                return Task.CompletedTask;
            }),
        ], new Recorder());

        await retention.DisposeAsync();
        retention.Start();

        await retention.Completion;
        ran.Should().BeFalse();
    }

    [Fact]
    public void Steps_and_logger_are_required()
    {
        FluentActions.Invoking(() => new DeferredStartupRetention(null!, new Recorder()))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new DeferredStartupRetention([], null!))
            .Should().Throw<ArgumentNullException>();
    }

    private sealed class Recorder : ILogger<DeferredStartupRetention>
    {
        private readonly Lock gate = new();
        private readonly List<(LogLevel Level, Exception? Exception, string Message)> entries = [];

        public IReadOnlyList<(LogLevel Level, Exception? Exception, string Message)> Entries
        {
            get { lock (gate) { return [.. entries]; } }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (gate) { entries.Add((logLevel, exception, formatter(state, exception))); }
        }
    }
}
