using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteSessionProviderProfileTests
{
    [Fact]
    public async Task LegacySparseChoiceAndNewCapturedUnsetSurvivePreferenceChangesAndRestart()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var local = SnapshotBinding();
        var sparse = new SessionProviderOverrides(ProviderService.Local, reasoning: local.Reasoning, binding: local);
        var old = await CommitAsync(f, sparse);
        var preferences = new LocalProviderProfilePreferences(f.Paths);
        preferences.Save(new(ProviderService.Claude, [local]));
        f.RestoreVersion25ProviderProfileSchema();
        f.Mutate("PRAGMA user_version=25;");
        f.Reopen();
        f.Store.BindProviderProfilePreferences(preferences);
        await f.Store.InitializeAsync(f.Token);

        preferences.Save(new(ProviderService.Unset, []));
        var fresh = InteractionStorageFixture.OriginalUserRequest(new(Guid.NewGuid()));
        using (var root = HostActivity.BeginRoot(fresh, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(fresh, f.Token);
            await f.Store.CreateNamedSessionAsync(fresh, new("New chat"), static () => true, f.Token);
        }
        preferences.Save(new(ProviderService.Copilot, []));
        f.Reopen();
        f.Store.BindProviderProfilePreferences(preferences);
        await f.Store.InitializeAsync(f.Token);

        var migrated = await f.Store.ReadProviderProfile(old.Session.SessionId, f.Token);
        migrated.Revision.Should().Be(old.Revision);
        migrated.Desired.Serialize().Should().Be(sparse.Serialize());
        migrated.Desired.ResolveDesired(migrated.Baseline!.Read()).Should().Be(local);
        var unstampedByLaterSettings = await f.Store.ReadProviderProfile(fresh.SessionId, f.Token);
        unstampedByLaterSettings.Baseline.Should().Be(SessionProviderBaseline.Capture(null));
        unstampedByLaterSettings.Desired.ResolveDesired(unstampedByLaterSettings.Baseline!.Read()).Should().BeNull();
    }

    [Fact]
    public async Task UnconfirmedPreferencesRollbackLegacyCaptureInsteadOfFreezingAnUnconfirmedValue()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        f.RestoreVersion25ProviderProfileSchema();
        f.Mutate("PRAGMA user_version=25;");
        var preferences = new LocalProviderProfilePreferences(f.Paths);
        preferences.BeginWrite();
        preferences.Save(new(ProviderService.Copilot, []));
        f.Reopen();
        f.Store.BindProviderProfilePreferences(preferences);

        await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();

        Scalar(f, "SELECT user_version FROM pragma_user_version;").Should().Be("25");
        Scalar(f, "SELECT count(*) FROM sqlite_schema WHERE name='session_provider_baseline';").Should().Be("0");
    }
}
