using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Configuration;

public sealed partial class ProviderCatalogueRefreshServiceTests
{
    private static readonly ProviderProfileTuple ScheduledModel = new(ProviderService.Local, new("account"), new(1),
        new("exact-model"), new("managed-effort"), new("managed-window"));

    [Fact]
    public async Task ScheduledExecutionIsKnownOnlyWhileTheCatalogueIsRunning()
    {
        await using var f = new Fixture();
        f.Service.ScheduledExecutionEnabled(ProviderService.Local).Should().BeNull("the catalogue has not started");
        await f.Start();
        f.Service.ScheduledExecutionEnabled(ProviderService.Local).Should().BeTrue();
        f.Service.ScheduledExecutionEnabled(ProviderService.Claude).Should().BeFalse();
        f.Admission = new(false, null);
        f.Service.ScheduledExecutionEnabled(ProviderService.Local).Should().BeNull("no execution settings are known");
        f.Admission = new(false, new(true, false));
        await f.Service.PauseAndJoinAsync();
        f.Service.ScheduledExecutionEnabled(ProviderService.Local).Should().BeNull();
        f.Service.Resume();
        await f.Service.StopAsync(f.Token);
        f.Service.ScheduledExecutionEnabled(ProviderService.Local).Should().BeNull();
    }

    [Theory]
    [InlineData("not-started")]
    [InlineData("paused")]
    [InlineData("stopped")]
    [InlineData("not-owned")]
    [InlineData("disabled")]
    public async Task ScheduledObservationRequiresARunningCatalogueAndEnabledService(string state)
    {
        await using var f = new Fixture();
        if (!string.Equals(state, "not-started", StringComparison.Ordinal)) { await f.Start(); }
        if (string.Equals(state, "paused", StringComparison.Ordinal)) { await f.Service.PauseAndJoinAsync(); }
        if (string.Equals(state, "stopped", StringComparison.Ordinal)) { await f.Service.StopAsync(f.Token); }
        if (string.Equals(state, "disabled", StringComparison.Ordinal)) { f.Admission = new(true, new(false, true)); }
        var owned = !string.Equals(state, "not-owned", StringComparison.Ordinal);
        var calls = f.Source.Calls;
        await f.Service.Invoking(service => service.ObserveScheduled(ScheduledModel, () => owned, f.Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("Scheduled model execution is not enabled.");
        f.Source.Calls.Should().Be(calls);
    }

    [Fact]
    public async Task ScheduledObservationReusesThePickerCacheUntilTheCapturedServiceChanges()
    {
        await using var f = new Fixture();
        await f.Start();
        var (observation, valid) = await f.Service.ObserveScheduled(ScheduledModel, static () => true, f.Token);
        f.Source.Calls.Should().Be(1, "the picker cache was admitted");
        observation.For(ProviderService.Local).Status.Should().Be(ProviderCatalogueStatus.Current);
        valid().Should().BeTrue();
        f.Current = false;
        valid().Should().BeFalse("the captured catalogue no longer remains current");
        f.Current = true;
        await f.Service.PauseAndJoinAsync();
        valid().Should().BeFalse("a paused catalogue cannot renew a scheduled lease");
    }

    [Fact]
    public async Task LockedScheduledObservationRefreshesOnlyItsServiceWithoutPublishing()
    {
        await using var f = new Fixture();
        await f.Start();
        f.Admission = new(false, new(true, false));
        var (observation, valid) = await f.Service.ObserveScheduled(ScheduledModel, static () => true, f.Token);
        f.Source.Refreshes.Should().Equal(ProviderService.Local, ProviderService.Local);
        observation.For(ProviderService.Local).Status.Should().Be(ProviderCatalogueStatus.Current);
        valid().Should().BeTrue();
    }

    [Fact]
    public async Task ScheduledObservationOfAnUnavailableServiceIsReturnedButNeverValid()
    {
        await using var f = new Fixture();
        f.Source.Status = ProviderCatalogueStatus.Unavailable;
        await f.Start();
        var (observation, valid) = await f.Service.ObserveScheduled(ScheduledModel, static () => true, f.Token);
        observation.For(ProviderService.Local).Status.Should().Be(ProviderCatalogueStatus.Unavailable);
        valid().Should().BeFalse();
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("ownership")]
    public async Task ScheduledObservationRejectsAServiceThatChangesWhileObserved(string change)
    {
        await using var f = new Fixture();
        await f.Start();
        var checks = 0;
        if (string.Equals(change, "stale", StringComparison.Ordinal))
        {
            // The locked refresh path observes the service directly, so only the remaining-current check can reject it.
            f.Admission = new(false, new(true, false));
            f.Current = false;
        }
        await f.Service.Invoking(service => service.ObserveScheduled(ScheduledModel,
                () => string.Equals(change, "stale", StringComparison.Ordinal) || ++checks == 1, f.Token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("The scheduled service changed during metadata observation.");
    }

    [Fact]
    public async Task CancelledScheduledObservationStopsBeforeReturningMetadata()
    {
        await using var f = new Fixture();
        await f.Start();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await f.Service.Invoking(service => service.ObserveScheduled(ScheduledModel, static () => true, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData("same", true)]
    [InlineData("equivalent", true)]
    [InlineData("missing", false)]
    [InlineData("rebound", false)]
    public async Task ScheduledObservationFollowsTheLiveSourceOnlyForTheSameModelBinding(string latest, bool expected)
    {
        await using var f = new Fixture();
        await f.Start();
        var equivalent = (await f.Source.ObserveAsync(f.Token)).For(ProviderService.Local);
        f.Source.Revision = 2;
        var rebound = (await f.Source.ObserveAsync(f.Token)).For(ProviderService.Local);
        f.Source.Revision = 1;
        f.Service.BindAdmission(() => f.Admission, _ => f.Current, service => latest switch
        {
            "same" => f.Service.Get().Observation.For(service),
            "equivalent" => equivalent,
            "rebound" => rebound,
            _ => null,
        });
        var observing = f.Service.Invoking(service => service.ObserveScheduled(ScheduledModel, static () => true, f.Token));
        if (expected) { (await observing.Should().NotThrowAsync()).Subject.Current().Should().BeTrue(); }
        else
        {
            await observing.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("The scheduled service changed during metadata observation.");
        }
    }

    [Fact]
    public async Task ScheduledObservationOfAnUnresolvedModelCannotFollowAnotherSource()
    {
        await using var f = new Fixture();
        await f.Start();
        var equivalent = (await f.Source.ObserveAsync(f.Token)).For(ProviderService.Local);
        f.Service.BindAdmission(() => f.Admission, _ => f.Current, _ => equivalent);
        await f.Service.Invoking(service => service.ObserveScheduled(ScheduledModel with { Model = new("missing-model") },
                static () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }
}
