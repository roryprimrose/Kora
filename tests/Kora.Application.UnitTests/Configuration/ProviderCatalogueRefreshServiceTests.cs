using System.Diagnostics;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Presentation;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed partial class ProviderCatalogueRefreshServiceTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public ProviderCatalogueRefreshServiceTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Theory]
    [InlineData(ProviderService.Copilot)]
    [InlineData(ProviderService.Local)]
    public async Task DiscoveryGroupsSurviveRestartAndReorderingButOnlyWhileModelsRemainListed(ProviderService service)
    {
        var store = new CommunicationActivityFixture.MemoryStore();
        var writes = 0;
        store.AfterWrite = _ => writes++;
        await using (var first = new Fixture(store))
        {
            first.Admission = new(true, new(true, true));
            first.Source.OnlyService = service;
            first.Source.ExtraModels = ["old"];
            await first.Start();
            var initial = first.Service.Get().Observation;
            initial.For(service).Models.Select(initial.FirstSeen).Should().Equal(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
            store.Values.Values.Should().ContainSingle().Which.Should().NotContain("account").And.NotContain("exact-model")
                .And.NotContain("old").And.NotContain("Advertised");
        }

        await using var f = new Fixture(store);
        f.Admission = new(true, new(true, true));
        f.Source.OnlyService = service;
        f.Source.ExtraModels = ["zulu", "old", "alpha"];
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        var added = f.Clock.GetUtcNow();
        await f.Start();
        var observation = f.Service.Get().Observation;
        var catalogue = observation.For(service);
        var selected = catalogue.Models[0];
        var tuple = new ProviderProfileTuple(service, catalogue.Account!, catalogue.Revision, selected.Id,
            selected.Reasoning[0].Id, selected.Context[0].Id);
        var snapshot = new ProviderSelectionSnapshot(new(service, [tuple]), observation, added);
        var group = ChatModelPicker.SettingsGroups(snapshot, null, null, new(), null, new(true, true), service).Single();
        group.Other.Select(row => row.Model!.Id.Value).Should().Equal("alpha", "zulu", "exact-model", "old");
        group.Other.Single(row => row.IsCurrent).Model.Should().BeSameAs(selected);
        catalogue.Models.Select(observation.FirstSeen).Should().Equal(DateTimeOffset.UnixEpoch, added, DateTimeOffset.UnixEpoch, added);
        snapshot.DefaultModel(service).Should().BeSameAs(selected);

        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        Task<ProviderCatalogueObservation> Refresh() => f.Service.RefreshAsync(service, static () => true, f.Token);
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        f.Source.ExtraModels = ["alpha", "zulu", "old"];
        f.Source.Label = "Renamed";
        f.Source.BindingVariant = "new-options";
        var reordered = await Refresh();
        reordered.For(service).Models.Select(reordered.FirstSeen).Should().Equal(DateTimeOffset.UnixEpoch, added, added, DateTimeOffset.UnixEpoch);
        f.Source.Status = ProviderCatalogueStatus.Unavailable;
        await Refresh();
        writes.Should().Be(2);

        f.Source.Status = ProviderCatalogueStatus.Current;
        f.Source.ExtraModels = ["alpha", "zulu"];
        await Refresh();
        f.Source.ExtraModels = ["old", "alpha", "zulu"];
        var returned = await Refresh();
        returned.For(service).Models.Select(returned.FirstSeen).Should().Equal(DateTimeOffset.UnixEpoch, f.Clock.GetUtcNow(), added, added);
        f.Source.Account = "another-account";
        var switched = await Refresh();
        switched.For(service).Models.Select(switched.FirstSeen).Should().OnlyContain(date => date == f.Clock.GetUtcNow());
        catalogue.Models.Select(observation.FirstSeen).Should().Equal(DateTimeOffset.UnixEpoch, added, DateTimeOffset.UnixEpoch, added);
    }

    [Fact]
    public async Task DiscoveryUsesOneBatchTimeForAdmittedSourcesAndNeverDatesDirectClaude()
    {
        var store = new CommunicationActivityFixture.MemoryStore();
        await using var f = new Fixture(store);
        f.Admission = new(true, new(true, true));
        f.Source.OnlyService = null;
        f.Source.AfterObservation = () => f.Clock.Advance(TimeSpan.FromSeconds(1));
        await f.Start();
        var result = f.Service.Get().Observation;
        var local = result.For(ProviderService.Local).Models.Single();
        result.FirstSeen(local).Should().Be(f.Clock.GetUtcNow());
        result.FirstSeen(result.For(ProviderService.Copilot).Models.Single()).Should().Be(f.Clock.GetUtcNow());
        result.FirstSeen(result.For(ProviderService.Claude).Models.Single()).Should().Be(DateTimeOffset.MinValue);
        store.Values.Should().HaveCount(2);
        f.Service.Invalidate(ProviderService.Local);
        f.Service.Get().Observation.FirstSeen(local).Should().Be(DateTimeOffset.MinValue);
    }

    [Fact]
    public async Task LosingPrivateAdmissionDuringDiscoveryReadCannotWriteOrPublishDates()
    {
        var store = new CommunicationActivityFixture.MemoryStore();
        await using var f = new Fixture(store);
        store.BeforeRead = _ => f.Admission = new(false, null);
        await f.Start();
        f.Service.Get().Observation.For(ProviderService.Local).Models.Should().BeEmpty();
        store.Values.Should().BeEmpty();
    }

    [Theory]
    [InlineData("read")]
    [InlineData("write")]
    [InlineData("invalid")]
    [InlineData("missing-installation")]
    public async Task MissingDiscoveryMetadataDoesNotInventDatesOrReplaceModels(string boundary)
    {
        var store = new CommunicationActivityFixture.MemoryStore();
        await using var f = new Fixture(store);
        if (boundary is "read") { store.BeforeRead = _ => throw new UnauthorizedAccessException(); }
        if (boundary is "write") { store.BeforeWrite = _ => throw new IOException(); }
        if (boundary is "invalid") { store.BeforeRead = file => store.Values[file] = "{"; }
        if (boundary is "missing-installation") { f.Source.Installation = LocalProviderInstallation.Unknown; }
        await f.Start();
        var result = f.Service.Get().Observation;
        var model = result.For(ProviderService.Local).Models.Single();
        result.FirstSeen(model).Should().Be(DateTimeOffset.MinValue);
        f.Service.Get().For(ProviderService.Local).LastSuccessful!.Models.Single().Should().BeSameAs(model);
        if (boundary is "invalid") { store.Values.Values.Should().Equal("{"); }
        else { store.Values.Should().BeEmpty(); }
    }

    [Fact]
    public async Task InvalidDiscoveryEntriesAreNeverReinterpretedOrOverwritten()
    {
        var store = new CommunicationActivityFixture.MemoryStore();
        await using var f = new Fixture(store);
        var catalogue = (await f.Source.ObserveAsync(f.Token)).For(ProviderService.Local);
        var discovery = new LocalModelDiscovery(store);
        var digest = new string('a', 64);
        var oversized = System.Text.Json.JsonSerializer.Serialize(Enumerable.Range(0, 65).ToDictionary(
            index => index.ToString("x64", System.Globalization.CultureInfo.InvariantCulture), _ => 1, StringComparer.Ordinal));
        foreach (var text in new[] { "null", oversized, "{\"short\":1}", $"{{\"{new string('x', 64)}\":1}}",
            $"{{\"{digest}\":0}}", $"{{\"{digest}\":9223372036854775807}}", $"{{\"{digest}\":1,\"{digest}\":2}}" })
        {
            store.BeforeRead = file => store.Values[file] = text;
            discovery.Invoking(value => value.Observe(catalogue, DateTimeOffset.UnixEpoch, static () => true))
                .Should().Throw<InvalidDataException>();
            store.Values.Values.Should().Equal(text);
        }
    }

    [Fact]
    public async Task DiscoveryChecksOnlyActiveServicesAndRetainsAnUnavailableLegacyObservation()
    {
        await using var f = new Fixture();
        f.Admission = new(true, new(true, true));
        f.Service.RevalidateAdmission();
        await f.Start();
        f.Source.Refreshes.Should().BeEquivalentTo([ProviderService.Local, ProviderService.Copilot, ProviderService.Claude]);
        var state = f.Service.Get();
        state.Services.Should().NotContain(entry => entry.Service == ProviderService.Codex);
        state.Observation.For(ProviderService.Codex).Status.Should().Be(ProviderCatalogueStatus.Unavailable);
        await f.Service.Invoking(service => service.RefreshAsync(ProviderService.Codex, static () => true, f.Token))
            .Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task PageDemandWithoutObserversStillRefreshesMissingMetadata()
    {
        await using var f = new Fixture();
        f.Source.Status = ProviderCatalogueStatus.Unavailable;
        await f.Start();
        f.Source.Status = ProviderCatalogueStatus.Current;
        f.Service.RequestMissing(ProviderService.Local);
        await f.WaitFor(state => state.Generation == 2);
        f.Service.Get().Observation.For(ProviderService.Local).Status.Should().Be(ProviderCatalogueStatus.Current);
    }

    [Fact]
    public async Task PageDemandCoalescesMissingMetadataAndDoesNotBypassAdmissionOrRefreshCurrentResults()
    {
        await using var f = new Fixture();
        f.Service.Invoking(service => service.RequestMissing(ProviderService.Codex)).Should().Throw<ArgumentOutOfRangeException>();
        f.Service.RequestMissing(ProviderService.Local);
        f.Source.Calls.Should().Be(0);
        f.Source.Status = ProviderCatalogueStatus.Unavailable;
        await f.Start();
        f.Service.RequestMissing(ProviderService.Copilot);
        f.Service.Get().For(ProviderService.Copilot).Phase.Should().Be(ProviderCatalogueRefreshPhase.WaitingForAdmission);
        await f.Service.PauseAndJoinAsync();
        f.Service.RequestMissing(ProviderService.Local);
        f.Service.Get().For(ProviderService.Local).Phase.Should().Be(ProviderCatalogueRefreshPhase.Unavailable);
        f.Service.Resume();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.Status = ProviderCatalogueStatus.Current;
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        var checking = f.WaitFor(state => state.For(ProviderService.Local).Phase == ProviderCatalogueRefreshPhase.Refreshing);
        try
        {
            f.Service.RequestMissing(ProviderService.Local);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
            await checking;
            f.Service.RequestMissing(ProviderService.Local);
            f.Source.Calls.Should().Be(2);
        }
        finally { release.TrySetResult(); }
        await f.WaitFor(state => state.Generation == 2);
        await f.Service.PauseAndJoinAsync();
        f.Service.Resume();
        var result = f.Service.Get().For(ProviderService.Local);
        result.CheckedAt.Should().Be(f.Clock.GetUtcNow());
        f.Service.RequestMissing(ProviderService.Local);
        f.Service.Get().For(ProviderService.Local).Should().BeSameAs(result);
        f.Source.Refreshes.Should().Equal(ProviderService.Local, ProviderService.Local);
    }

    [Fact]
    public async Task Initial_start_is_nonblocking_and_held_admission_resumes_without_a_menu_or_timer()
    {
        await using var f = new Fixture();
        f.Admission = new(false, new(true, false));
        f.Service.RevalidateAdmission();
        await f.Service.StartAsync(f.Token);
        f.Source.Calls.Should().Be(0);
        (await f.Service.ObserveAsync(f.Token)).For(ProviderService.Local).Models.Should().BeEmpty();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        var ready = f.WaitFor(state => state.Generation == 1);
        f.Admission = new(true, new(true, false));
        f.Service.RevalidateAdmission();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        var joined = f.Service.WaitForMetadataAsync(f.Token);
        joined.IsCompleted.Should().BeFalse();
        f.Service.Get().For(ProviderService.Local).Phase.Should().Be(ProviderCatalogueRefreshPhase.Refreshing);
        f.Source.Calls.Should().Be(1);
        release.SetResult();
        await ready;
        (await joined).Should().BeTrue();
        f.Service.Get().Observation.For(ProviderService.Local).Models.Should().ContainSingle();
    }

    [Fact]
    public async Task Exact_fifteen_minute_boundary_refreshes_once_and_cached_observation_never_fetches()
    {
        await using var f = new Fixture();
        await f.Start();
        var initial = f.Service.Get().Observation.For(ProviderService.Local);
        for (var opening = 0; opening < 10; opening++)
        {
            (await f.Service.ObserveAsync(f.Token)).For(ProviderService.Local).Should().BeSameAs(initial);
        }
        f.Clock.Advance(TimeSpan.FromMinutes(14) + TimeSpan.FromSeconds(59));
        f.Source.Calls.Should().Be(1);
        var refreshed = f.WaitFor(state => state.Generation == 2);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        await refreshed;
        f.Source.Calls.Should().Be(2);
        f.Source.Refreshes.Should().Equal(ProviderService.Local, ProviderService.Local);
    }

    [Fact]
    public async Task Manual_requests_and_timer_share_inflight_refresh_and_keep_existing_rows()
    {
        await using var f = new Fixture();
        await f.Start();
        var before = f.Service.Get().Observation.For(ProviderService.Local);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var first = f.Service.RefreshAsync(ProviderService.Local, static () => true, f.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        var second = f.Service.RefreshAsync(ProviderService.Local, static () => true, f.Token);
        f.Clock.Advance(TimeSpan.FromMinutes(15));
        (await f.Service.ObserveAsync(f.Token)).For(ProviderService.Local).Should().BeSameAs(before);
        f.Service.Get().For(ProviderService.Local).Phase.Should().Be(ProviderCatalogueRefreshPhase.Refreshing);
        f.Source.Calls.Should().Be(2);
        release.SetResult();
        await Task.WhenAll(first, second);
        f.Source.Calls.Should().Be(2);
    }

    [Fact]
    public async Task Transient_failure_keeps_valid_metadata_without_extending_it_and_expiry_removes_authority()
    {
        await using var f = new Fixture();
        await f.Start();
        var before = f.Service.Get().Observation.For(ProviderService.Local);
        f.Source.BeforeObservation = () => throw new HttpRequestException("Synthetic provider failure");
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var refresh = () => f.Service.RefreshAsync(ProviderService.Local, static () => true, f.Token);
        await refresh.Should().ThrowAsync<HttpRequestException>();
        var state = f.Service.Get();
        state.For(ProviderService.Local).Phase.Should().Be(ProviderCatalogueRefreshPhase.Failed);
        state.For(ProviderService.Local).Failure.Should().Contain("couldn't be refreshed");
        state.Observation.For(ProviderService.Local).Should().BeSameAs(before);
        state.Observation.For(ProviderService.Local).ValidUntil.Should().Be(before.ValidUntil);
        f.Clock.Advance(TimeSpan.FromHours(1));
        (await f.Service.ObserveAsync(f.Token)).For(ProviderService.Local).Models.Should().BeEmpty();
    }

    [Fact]
    public async Task Failed_manual_refresh_keeps_confirmed_settings_choices_when_the_cached_account_remains_valid()
    {
        await using var control = new ProviderProfileConfigurationFixture();
        control.Catalogue.Status = ProviderCatalogueStatus.Current;
        control.Catalogue.OnlyService = ProviderService.Local;
        control.Preferences.Value = new(ProviderService.Local,
            [new(ProviderService.Local, new("account"), new(1), new("exact-model"), new("managed-effort"), new("managed-window"))]);
        await using var cache = new ProviderCatalogueRefreshService(control.Catalogue, control.Time,
            NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, false)), static _ => true);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cache.Changed += (_, _) => { if (cache.Get().Generation == 1) { ready.TrySetResult(); } };
        await cache.StartAsync(control.Token);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), control.Token);
        var settings = new ProviderProfileConfigurationService(control.Preferences, cache, control.Admission, control.Audit, control.Time);
        await settings.RefreshAsync(RequestOrigin.LocalUi, static () => true, control.Token);
        var choices = settings.Choices;
        control.Catalogue.BeforeObservation = () => throw new HttpRequestException("Synthetic metadata failure");
        var refresh = () => settings.RefreshAsync(RequestOrigin.LocalUi, static () => true, control.Token, ProviderService.Local);
        await refresh.Should().ThrowAsync<HttpRequestException>();
        settings.Choices.Should().BeSameAs(choices);
        settings.Get().Effective.Should().Be(control.Preferences.Value.For(ProviderService.Local));
        control.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task Signed_out_metadata_keeps_its_bounded_reason_but_never_becomes_a_current_catalogue()
    {
        await using var f = new Fixture();
        f.Admission = new(true, new(true, true));
        f.Source.Status = ProviderCatalogueStatus.AuthenticationRequired;
        f.Source.OnlyService = ProviderService.Claude;
        await f.Start();

        var signedOut = f.Service.Get().Observation.For(ProviderService.Claude);
        signedOut.Status.Should().Be(ProviderCatalogueStatus.AuthenticationRequired);
        signedOut.IsCurrent(f.Clock.GetUtcNow()).Should().BeFalse();
        signedOut.Models.Should().BeEmpty();
        f.Service.Get().For(ProviderService.Claude).LastSuccessful.Should().BeNull();
        f.Clock.Advance(TimeSpan.FromHours(1));
        f.Service.Get().Observation.For(ProviderService.Claude).Status.Should().Be(ProviderCatalogueStatus.Unavailable);
        f.Admission = new(false, new(true, true));
        f.Service.RevalidateAdmission();
        f.Service.Get().Observation.For(ProviderService.Claude).Status.Should().Be(ProviderCatalogueStatus.Unavailable);
    }

    [Fact]
    public async Task A_new_cached_model_uses_the_same_catalogue_for_listing_and_atomic_default_choice()
    {
        await using var control = new ProviderProfileConfigurationFixture();
        control.Catalogue.Status = ProviderCatalogueStatus.Current;
        await using var cache = new ProviderCatalogueRefreshService(control.Catalogue, control.Time,
            NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, true)), static _ => true);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cache.Changed += (_, _) => { if (cache.Get().Generation >= 1) { ready.TrySetResult(); } };
        await cache.StartAsync(control.Token);
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), control.Token);
        var settings = new ProviderProfileConfigurationService(control.Preferences, cache, control.Admission, control.Audit, control.Time);
        await settings.RefreshAsync(RequestOrigin.LocalUi, static () => true, control.Token);
        var service = settings.Choices.Single(choice => choice.Service == ProviderService.Copilot);
        control.Catalogue.Revision = 2;
        control.Catalogue.Model = "new-model";
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        await cache.RefreshAsync(ProviderService.Copilot, static () => true, control.Token);

        var model = settings.ModelsFor(service).Single();
        var picked = settings.CreateTupleChoice(model, model.Reasoning[0], model.Context[0], service);
        (await settings.SelectAsync(picked, control.Policy.Current.Revision, RequestOrigin.LocalUi,
            Kora.Core.Auditing.SecurityAuditInitiator.LocalUser, control.Policy, static () => true, control.Token)).Should().BeTrue();

        control.Preferences.Value!.Service.Should().Be(ProviderService.Copilot);
        control.Preferences.Value.For(ProviderService.Copilot)!.Model.Value.Should().Be("new-model");
        control.Preferences.Writes.Should().Be(1);
        settings.HoldUnavailable();
        settings.Display.Should().BeNull("an uncertain preference outcome cannot label a cached choice as the confirmed current default");
    }

    [Theory]
    [InlineData("private")]
    [InlineData("off")]
    [InlineData("account")]
    public async Task Revoked_admission_clears_selectable_metadata_and_fences_a_blocked_refresh(string boundary)
    {
        await using var f = new Fixture();
        await f.Start();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var refreshing = f.Service.RefreshAsync(ProviderService.Local, static () => true, f.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        if (boundary is "account") { f.Current = false; f.Service.Invalidate(ProviderService.Local); }
        else
        {
            f.Admission = boundary is "private" ? new(false, new(true, false)) : new(true, new(false, false));
            f.Service.RevalidateAdmission();
        }
        (await f.Service.ObserveAsync(f.Token)).For(ProviderService.Local).Models.Should().BeEmpty();
        release.SetResult();
        var cancelled = () => refreshing;
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        f.Service.Get().For(ProviderService.Local).LastSuccessful.Should().BeNull();
    }

    [Fact]
    public async Task Reversible_pause_joins_cancel_resistant_io_and_resume_uses_the_same_worker()
    {
        await using var f = new Fixture();
        await f.Start();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var refreshing = f.Service.RefreshAsync(ProviderService.Local, static () => true, f.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        var pause = f.Service.PauseAndJoinAsync();
        pause.IsCompleted.Should().BeFalse();
        release.SetResult();
        await pause.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        var cancelled = () => refreshing;
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        f.Source.BeforeObservation = null;
        var resumed = f.WaitFor(state => state.Generation == 2);
        f.Service.Resume();
        f.Service.Resume();
        await resumed;
        f.Source.Calls.Should().Be(3);
        f.Clock.TimerCount.Should().Be(1);
    }

    [Fact]
    public async Task Final_stop_joins_io_and_timer_without_late_publication_or_restart()
    {
        await using var f = new Fixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        await f.Service.StartAsync(f.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        var stopping = f.Service.StopAsync(f.Token);
        stopping.IsCompleted.Should().BeFalse();
        release.SetResult();
        await stopping.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        await f.Service.StopAsync(f.Token);
        f.Service.Resume();
        f.Service.RevalidateAdmission();
        f.Clock.Advance(TimeSpan.FromMinutes(15));
        f.Service.Get().Generation.Should().Be(0);
        f.Source.Calls.Should().Be(1);
        f.Clock.AllDisposed.Should().BeTrue();
        (await f.Service.ObserveAsync(f.Token)).For(ProviderService.Local).Models.Should().BeEmpty();
    }

    [Fact]
    public async Task Preparation_cannot_wait_or_refresh_before_start_or_after_stop_and_repeated_start_keeps_one_worker()
    {
        await using var f = new Fixture();
        (await f.Service.WaitForMetadataAsync(f.Token)).Should().BeFalse();
        f.Service.Resume();
        f.Service.RecheckAfterCurrent(ProviderService.Local);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        await f.Service.Invoking(value => value.RefreshAsync(ProviderService.Local, static () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await f.Start();
        await f.Service.StartAsync(f.Token);
        f.Clock.TimerCount.Should().Be(1);
        await f.Service.StopAsync(f.Token);
        f.Service.RecheckAfterCurrent(ProviderService.Local);
        f.Service.Invalidate(ProviderService.Local);
        await f.Service.PauseAndJoinAsync();
        (await f.Service.WaitForMetadataAsync(f.Token)).Should().BeFalse();
        await f.Service.Invoking(value => value.StartAsync(f.Token)).Should().ThrowAsync<ObjectDisposedException>();
        await f.Service.Invoking(value => value.RefreshAsync(ProviderService.Local, static () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Source.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(RequestOrigin.HostSystem, false)]
    [InlineData(RequestOrigin.LocalUi, true)]
    [InlineData(RequestOrigin.LocalUi, false)]
    public async Task Manual_refresh_requires_original_admitted_input_without_starting_new_source_work(RequestOrigin origin, bool modelCallback)
    {
        await using var f = new Fixture();
        await f.Start();
        var request = HostRequest.Create(origin);
        if (modelCallback) { request = new(request.RequestId, request.SessionId, request.TaskId, request.Origin, new(Guid.NewGuid())); }
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var refresh = () => f.Service.RefreshAsync(ProviderService.Local, () => origin != RequestOrigin.LocalUi || modelCallback, f.Token);
        await refresh.Should().ThrowAsync<InvalidOperationException>();
        f.Source.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("paused")]
    [InlineData("private")]
    [InlineData("off")]
    public async Task Manual_refresh_cannot_override_a_current_admission_hold(string boundary)
    {
        await using var f = new Fixture();
        await f.Start();
        if (boundary is "paused") { await f.Service.PauseAndJoinAsync(); }
        else
        {
            f.Admission = boundary is "private" ? new(false, new(true, false)) : new(true, new(false, false));
            f.Service.RevalidateAdmission();
        }
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice), HostActivityLayer.Application, HostOperation.Request);
        await f.Service.Invoking(value => value.RefreshAsync(ProviderService.Local, static () => true, f.Token))
            .Should().ThrowAsync<InvalidOperationException>();
        f.Source.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Losing_manual_input_or_cancelling_its_wait_does_not_publish_a_success_to_the_caller(bool cancel)
    {
        await using var f = new Fixture();
        await f.Start();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        using var cancellation = new CancellationTokenSource();
        var admitted = true;
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var operation = f.Service.RefreshAsync(ProviderService.Local, () => admitted, cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        var finished = f.WaitFor(state => state.Generation == 2);
        if (cancel) { await cancellation.CancelAsync(); } else { admitted = false; }
        release.SetResult();
        var complete = () => operation;
        if (cancel) { await complete.Should().ThrowAsync<OperationCanceledException>(); }
        else { await complete.Should().ThrowAsync<InvalidOperationException>(); }
        await finished;
        f.Service.Get().Observation.For(ProviderService.Local).Models.Should().ContainSingle();
    }

    [Theory]
    [InlineData(ProviderService.Unset)]
    [InlineData((ProviderService)99)]
    public async Task Unsupported_services_and_cancelled_requests_never_touch_the_source(ProviderService service)
    {
        await using var f = new Fixture();
        f.Service.Invoking(value => value.RecheckAfterCurrent(service)).Should().Throw<ArgumentOutOfRangeException>();
        f.Service.Invoking(value => value.Invalidate(service)).Should().Throw<ArgumentOutOfRangeException>();
        await f.Service.Invoking(value => value.RefreshAsync(service, static () => true, f.Token)).Should().ThrowAsync<ArgumentOutOfRangeException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await f.Service.Invoking(value => value.StartAsync(cancellation.Token)).Should().ThrowAsync<OperationCanceledException>();
        await f.Service.Invoking(value => value.ObserveAsync(cancellation.Token)).Should().ThrowAsync<OperationCanceledException>();
        await f.Service.Invoking(value => value.RefreshAsync(ProviderService.Local, static () => true, cancellation.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        f.Source.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData("no-previous")]
    [InlineData("expired")]
    [InlineData("account")]
    public async Task A_failed_refresh_never_presents_unusable_previous_metadata_as_an_available_choice(string boundary)
    {
        await using var f = new Fixture();
        if (boundary is not "no-previous") { await f.Start(); }
        if (boundary is "account") { f.Current = false; }
        f.Source.BeforeObservation = () => throw new IOException("Synthetic metadata read failure");
        if (boundary is "no-previous")
        {
            var finished = f.WaitFor(state => state.Generation == 1);
            await f.Service.StartAsync(f.Token);
            await finished;
        }
        else if (boundary is "expired")
        {
            var finished = f.WaitFor(state => state.Generation == 2);
            f.Clock.Advance(TimeSpan.FromHours(2));
            await finished;
        }
        else
        {
            using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
            await f.Service.Invoking(value => value.RefreshAsync(ProviderService.Local, static () => true, f.Token))
                .Should().ThrowAsync<IOException>();
        }
        f.Service.Get().For(ProviderService.Local).Failure.Should().Contain("current choices are unavailable");
    }

    [Fact]
    public async Task AStartedWorkerWithNoAdmittedServiceDoesNoSourceIo()
    {
        await using var f = new Fixture();
        var evaluated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        f.Service.BindAdmission(() =>
        {
            if (++reads == 2) { evaluated.TrySetResult(); }
            return new(false, null);
        }, static _ => true);
        await f.Service.StartAsync(f.Token);
        await evaluated.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        f.Service.Get().Services.Should().OnlyContain(state => state.Phase == ProviderCatalogueRefreshPhase.WaitingForAdmission);
        f.Source.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASourceReturningAfterAdmissionOrCatalogueRevocationCannotPublishSelectableRows(bool admission)
    {
        await using var f = new Fixture();
        await f.Start();
        f.Source.RequireRefreshAdmission = false;
        f.Source.AfterObservation = () =>
        {
            if (admission) { f.Admission = new(false, null); }
            else { f.Current = false; }
        };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var refresh = () => f.Service.RefreshAsync(ProviderService.Local, static () => true, f.Token);
        if (admission) { await refresh.Should().ThrowAsync<OperationCanceledException>(); }
        else { (await refresh()).For(ProviderService.Local).Models.Should().BeEmpty(); }
        f.Service.Get().Observation.For(ProviderService.Local).Models.Should().BeEmpty();
        f.Source.Calls.Should().Be(2);
    }

    [Fact]
    public async Task StopCancelsAQueuedDifferentServiceAndJoinsTheOnlyActiveSource()
    {
        await using var f = new Fixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        await f.Service.StartAsync(f.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        f.Admission = new(true, new(true, true));
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var queued = f.Service.RefreshAsync(ProviderService.Copilot, static () => true, f.Token);
        var stopped = f.Service.StopAsync(f.Token);
        stopped.IsCompleted.Should().BeFalse();
        release.TrySetResult();
        await stopped.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        var complete = () => queued;
        await complete.Should().ThrowAsync<OperationCanceledException>();
        f.Source.Refreshes.Should().Equal(ProviderService.Local);
        f.Clock.AllDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task ARecheckQueuedBeforePauseRemainsOwnedUntilResumeWithoutRunningWhilePaused()
    {
        await using var f = new Fixture();
        await f.Start();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Application, HostOperation.Request);
        var refreshing = f.Service.RefreshAsync(ProviderService.Local, static () => true, f.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        f.Service.RecheckAfterCurrent(ProviderService.Local);
        var paused = f.Service.PauseAndJoinAsync();
        release.TrySetResult();
        await paused;
        var complete = () => refreshing;
        await complete.Should().ThrowAsync<OperationCanceledException>();
        (await f.Service.WaitForMetadataAsync(f.Token)).Should().BeFalse();
        f.Source.Calls.Should().Be(2);
        f.Source.BeforeObservation = null;
        var resumed = f.WaitFor(state => state.Generation == 2);
        f.Service.Resume();
        await resumed;
        f.Source.Calls.Should().Be(3);
    }

    [Fact]
    public async Task AnElapsedTimerDoesNotRefreshAgainWhenWallClockTimeHasNotPassedTheLastCompletion()
    {
        await using var f = new Fixture();
        await f.Start();
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Clock.OnUtcRead = () => observed.TrySetResult();
        f.Clock.FireWithoutAdvancingWallClock();
        await observed.Task.WaitAsync(TimeSpan.FromSeconds(10), f.Token);
        f.Service.Get().Generation.Should().Be(1);
        f.Clock.OnUtcRead = null;
        f.Source.Calls.Should().Be(1);
        await f.Service.StopAsync(f.Token);
        f.Clock.AllDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task UnavailableServiceInvalidationPublishesItsAdmissionHoldWithoutStartingIo()
    {
        await using var f = new Fixture();
        await f.Start();
        var changes = 0;
        EventHandler changed = (_, _) => changes++;
        f.Service.Changed += changed;
        f.Service.Invalidate(ProviderService.Copilot);
        f.Service.Get().For(ProviderService.Copilot).Phase.Should().Be(ProviderCatalogueRefreshPhase.WaitingForAdmission);
        changes.Should().Be(1);
        f.Admission = new(false, null);
        f.Service.RevalidateAdmission();
        changes.Should().Be(2);
        f.Service.RevalidateAdmission();
        changes.Should().Be(2, "unchanged admission is not a new catalogue change");
        await f.Service.PauseAndJoinAsync();
        f.Service.Changed -= changed;
        f.Service.Resume();
        f.Source.Calls.Should().Be(1);
    }

    [Fact]
    public async Task APeriodicTickDuringInitialIoDoesNotStartAnotherSourceAndStillJoinsOnStop()
    {
        await using var f = new Fixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Source.BeforeObservation = () => { entered.TrySetResult(); return release.Task; };
        await f.Service.StartAsync(f.Token);
        await entered.Task.WaitAsync(f.Token);
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Clock.OnUtcRead = () => observed.TrySetResult();
        f.Clock.FireWithoutAdvancingWallClock();
        await observed.Task.WaitAsync(f.Token);
        f.Service.Get().For(ProviderService.Local).Phase.Should().Be(ProviderCatalogueRefreshPhase.Refreshing);
        f.Source.Calls.Should().Be(1);
        f.Clock.OnUtcRead = null;
        var ready = f.WaitFor(state => state.Generation == 1);
        release.TrySetResult();
        await ready;
        await f.Service.StopAsync(f.Token);
        f.Clock.AllDisposed.Should().BeTrue();
    }

    private sealed class Fixture : IAsyncDisposable
    {
        internal Fixture(IPreferenceStore? store = null)
        {
            Service = new(Source, Clock, NullLogger<ProviderCatalogueRefreshService>.Instance)
            { Discovery = store is null ? null : new(store) };
            Service.BindAdmission(() => Admission, _ => Current);
        }
        internal ProviderProfileConfigurationFixture.ProfileCatalogue Source { get; } = new()
        {
            Status = ProviderCatalogueStatus.Current, OnlyService = ProviderService.Local,
            Expiry = DateTimeOffset.UnixEpoch.AddHours(1),
        };
        internal Clock Clock { get; } = new();
        internal ProviderCatalogueAdmission Admission { get; set; } = new(true, new(true, false));
        internal bool Current { get; set; } = true;
        internal ProviderCatalogueRefreshService Service { get; }
        internal CancellationToken Token => TestContext.Current.CancellationToken;
        internal async Task Start()
        {
            var ready = WaitFor(state => state.Generation == 1);
            await Service.StartAsync(Token);
            await ready;
            // Publication can precede batch cleanup; subsequent refreshes must not join startup.
            await Service.PauseAndJoinAsync().WaitAsync(TimeSpan.FromSeconds(10), Token);
            Service.Resume();
        }
        internal async Task WaitFor(Func<ProviderCatalogueRefreshState, bool> predicate)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Changed(object? sender, EventArgs args) { if (predicate(Service.Get())) { completion.TrySetResult(); } }
            Service.Changed += Changed;
            try { Changed(null, EventArgs.Empty); await completion.Task.WaitAsync(TimeSpan.FromSeconds(10), Token); }
            finally { Service.Changed -= Changed; }
        }
        public ValueTask DisposeAsync() => Service.DisposeAsync();
    }

    private sealed class Clock : TimeProvider
    {
        private readonly Lock gate = new();
        private readonly List<Timer> timers = [];
        private DateTimeOffset now = DateTimeOffset.UnixEpoch;
        internal int TimerCount { get { lock (gate) { return timers.Count; } } }
        internal bool AllDisposed { get { lock (gate) { return timers.All(timer => timer.Disposed); } } }
        internal Action? OnUtcRead { get; set; }
        public override DateTimeOffset GetUtcNow() { lock (gate) { OnUtcRead?.Invoke(); return now; } }
        internal void FireWithoutAdvancingWallClock()
        {
            Timer[] current;
            lock (gate) { current = timers.Where(timer => !timer.Disposed).ToArray(); }
            foreach (var timer in current) { timer.Fire(); }
        }
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (gate)
            {
                var timer = new Timer(this, callback, state);
                timers.Add(timer);
                timer.Change(dueTime, period);
                return timer;
            }
        }
        internal void Advance(TimeSpan elapsed)
        {
            Timer[] due;
            lock (gate)
            {
                now += elapsed;
                due = timers.Where(timer => !timer.Disposed && timer.Due <= now).ToArray();
                foreach (var timer in due) { timer.Due = now + timer.Period; }
            }
            foreach (var timer in due) { timer.Fire(); }
        }
        private sealed class Timer(Clock owner, TimerCallback callback, object? state) : ITimer
        {
            internal DateTimeOffset Due { get; set; }
            internal TimeSpan Period { get; private set; }
            internal bool Disposed { get; private set; }
            internal void Fire() => callback(state);
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (owner.gate)
                {
                    if (Disposed) { return false; }
                    Due = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : owner.now + dueTime;
                    Period = period;
                    return true;
                }
            }
            public void Dispose() { lock (owner.gate) { Disposed = true; } }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
