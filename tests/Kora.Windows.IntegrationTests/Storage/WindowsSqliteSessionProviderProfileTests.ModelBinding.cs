using AwesomeAssertions;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Testing;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteSessionProviderProfileTests
{
    private static ProviderProfileTuple SnapshotBinding() =>
        new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"));

    private static ProviderProfileTuple ModelBinding() => SnapshotBinding() with
    {
        CatalogueRevision = default, ModelBinding = TestModelBindings.For("model"), ChosenPresentation = new string('a', 64),
    };

    private static SessionProviderOverrides Explicit(ProviderProfileTuple binding) =>
        new(binding.Service, binding.Model, binding.Reasoning, binding.Context, binding);

    private static async Task<SessionProviderProfile> CommitAsync(InteractionStorageFixture f, SessionProviderOverrides desired)
    {
        var expected = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(f.Request, f.Token);
        return await f.Store.CommitProviderProfile(f.Request, expected, desired, static () => true, f.Token);
    }

    private static string Scalar(InteractionStorageFixture f, string sql)
    {
        using var connection = f.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    [Fact]
    public async Task VersionTwentyOneMigrationKeepsSchemaOnePolicyBytesAuditAndItsWholeRevisionBinding()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await CommitAsync(f, Explicit(SnapshotBinding()));
        var payload = Scalar(f, "SELECT payload FROM session_provider_profile;");
        payload.Should().StartWith("{\"Schema\":1,");
        var audit = ReadAudit(f);
        // A version 21 store still has the narrower conversation message table that version 23 widens.
        f.RestoreLegacyConversationMessageSchema();
        f.Mutate("PRAGMA user_version=21;");
        f.Reopen();

        await f.Store.InitializeAsync(f.Token);

        Scalar(f, "SELECT user_version FROM pragma_user_version;").Should().Be(HostInteractionSchema.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Scalar(f, "SELECT payload FROM session_provider_profile;").Should().Be(payload);
        ReadAudit(f).Should().Be(audit);
        var read = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        read.Desired.Binding.Should().Be(SnapshotBinding());
        read.Held.Should().BeFalse();
    }

    [Fact]
    public async Task ModelBoundPolicyCommitsAsSchemaTwoAndRoundTripsAcrossReload()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var saved = await CommitAsync(f, Explicit(ModelBinding()));
        saved.Desired.Binding.Should().Be(ModelBinding());
        Scalar(f, "SELECT payload FROM session_provider_profile;").Should().StartWith("{\"Schema\":2,");
        f.Reopen();

        await f.Store.InitializeAsync(f.Token);

        var read = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        read.Desired.Serialize().Should().Be(saved.Desired.Serialize());
        read.Desired.Binding.Should().Be(ModelBinding());
    }

    [Theory]
    [InlineData("downgrade")]
    [InlineData("digest")]
    public async Task DowngradedOrMalformedPerModelPolicyFailsClosed(string corruption)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await CommitAsync(f, Explicit(ModelBinding()));
        if (corruption is "downgrade") { f.RestoreLegacyConversationMessageSchema(); }
        f.Mutate(corruption is "downgrade" ? "PRAGMA user_version=21;"
            : "UPDATE session_provider_profile SET payload=replace(payload,'\"Digest\":\"','\"Digest\":\"X');");
        f.Reopen();

        await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
    }
}
