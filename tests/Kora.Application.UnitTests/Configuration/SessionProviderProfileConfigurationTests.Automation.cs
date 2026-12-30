using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Core.Automations;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Configuration;

public sealed partial class SessionProviderProfileConfigurationTests
{
    [Fact]
    public async Task AutomationModelUsesOnlyTheExactChatsBoundModelAndReleasesEachDraft()
    {
        await using var f = new Fixture(current: true);
        var resolve = AutomationConversationService.ResolveFrom(f.Service, f.Profiles.Service, f.Profiles.Time);
        var source = new SessionWorkspaceEntry(f.Session, null);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            (await resolve(source, RequestOrigin.LocalUi, static () => true, f.Token))!.Model.Value.Should().Be("exact-model");
        }
        var replaced = new SessionWorkspaceEntry(f.Session with { Generation = new(2) }, null);
        (await resolve(replaced, RequestOrigin.LocalUi, static () => true, f.Token)).Should().BeNull();
    }

    [Fact]
    public async Task AutomationModelForANewChatNeedsAConfirmedDefaultAndAPublishedCatalogue()
    {
        await using var f = new Fixture(current: true);
        (await AutomationConversationService.ResolveFrom(f.Service, f.Profiles.Service, f.Profiles.Time)(
            null, RequestOrigin.LocalUi, static () => true, f.Token)).Should().BeNull("the default isn't loaded yet");
        f.Profiles.Catalogue.OnlyService = ProviderService.Local;
        await using var cache = new ProviderCatalogueRefreshService(f.Profiles.Catalogue, f.Profiles.Time,
            NullLogger<ProviderCatalogueRefreshService>.Instance);
        cache.BindAdmission(static () => new(true, new(true, false)), static _ => true);
        await cache.StartAsync(f.Token);
        (await cache.WaitForMetadataAsync(f.Token)).Should().BeTrue();
        var defaults = new ProviderProfileConfigurationService(f.Profiles.Preferences, cache, f.Profiles.Admission,
            f.Profiles.Audit, f.Profiles.Time);
        await defaults.RefreshAsync(RequestOrigin.LocalUi, static () => true, f.Token);
        var resolve = AutomationConversationService.ResolveFrom(f.Service, defaults, f.Profiles.Time);
        (await resolve(null, RequestOrigin.LocalUi, static () => true, f.Token)).Should().BeNull("nothing is published for display");
        defaults.ObserveCachedDisplay().Should().BeTrue();
        (await resolve(null, RequestOrigin.LocalUi, static () => true, f.Token))!.Model.Value.Should().Be("exact-model");
    }

    [Fact]
    public async Task ScheduledTurnValidationUsesOnlyItsCapturedMetadataWhileTheRunRemainsCurrent()
    {
        await using var f = new Fixture(current: true);
        var tuple = new ProviderProfileTuple(ProviderService.Local, new("account"), new(1),
            new("exact-model"), new("managed-effort"), new("managed-window"));
        var owner = new ScheduleOwner();
        var scheduled = new ScheduledConversation(HostRequest.Create(RequestOrigin.HostSystem), tuple, owner);
        (await f.Profiles.Service.ValidateTurnAsync(tuple, f.Token, scheduled: scheduled)).Should().BeTrue();
        var captured = await f.Profiles.Catalogue.ObserveAsync(f.Token);
        f.Profiles.Catalogue.Status = ProviderCatalogueStatus.Unavailable;
        (await f.Profiles.Service.ValidateTurnAsync(tuple, f.Token, scheduled: scheduled)).Should().BeFalse();
        scheduled.PrivateMetadata = (captured, static () => true);
        var calls = f.Profiles.Catalogue.Calls;
        (await f.Profiles.Service.ValidateTurnAsync(tuple, f.Token, scheduled: scheduled)).Should().BeTrue();
        owner.CanDispatch = false;
        (await f.Profiles.Service.ValidateTurnAsync(tuple, f.Token, scheduled: scheduled)).Should().BeFalse();
        f.Profiles.Catalogue.Calls.Should().Be(calls, "a scheduled run never refreshes the picker catalogue");
    }

    private sealed class ScheduleOwner : IAutomationAdmission
    {
        public bool CanDispatch { get; set; } = true;
        public bool CanManage => true;
    }
}
