using AwesomeAssertions;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteSessionProviderProfileTests
{
    [Fact]
    public async Task ProcessingAndExactChoiceHaveOneRevisionAndSurviveRestart()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var saved = await CommitProcessing(f, SessionHostedProcessingAuthorization.AllowEligibleHistory);
        saved.Revision.Should().Be(1);
        saved.Desired.Service.Should().Be(ProviderService.Copilot);
        saved.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.AllowEligibleHistory);
        saved.Held.Should().BeFalse();
        Scalar(f, "SELECT payload FROM session_provider_profile;").Should().StartWith("{\"Schema\":3,");
        f.Count("session_provider_profile").Should().Be(1);
        f.Count("conversation_messages").Should().Be(0);

        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        (await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token)).Should().BeEquivalentTo(saved);
    }

    [Fact]
    public async Task VersionTwentyThreeMigrationKeepsLegacyBytesAndAuditWithoutGrantingProcessing()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await CommitAsync(f, Explicit(SnapshotBinding()));
        var payload = Scalar(f, "SELECT payload FROM session_provider_profile;");
        var audit = ReadAudit(f);
        f.RestoreLegacyProviderProfileSchema();
        f.Mutate("PRAGMA user_version=23;");
        f.Reopen();

        await f.Store.InitializeAsync(f.Token);

        Scalar(f, "SELECT payload FROM session_provider_profile;").Should().Be(payload);
        ReadAudit(f).Should().Be(audit);
        var saved = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        saved.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.ExistingSessionMode);
        saved.Desired.Binding.Should().Be(SnapshotBinding());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task AnUncertainCompositeWriteHoldsBothChoicesAndCannotClaimCompletion(int phase)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        f.Reopen(new Checkpoint(() => throw new IOException("injected composite failure"), phase));
        await f.Store.InitializeAsync(f.Token);

        await ((Func<Task>)(async () => await CommitProcessing(f, SessionHostedProcessingAuthorization.AllowEligibleHistory)))
            .Should().ThrowAsync<IOException>();
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        var saved = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        saved.Held.Should().BeTrue();
        saved.HostedProcessing.Should().Be(phase == 3 ? SessionHostedProcessingAuthorization.AllowEligibleHistory
            : SessionHostedProcessingAuthorization.ExistingSessionMode);
        saved.Desired.Service.Should().Be(phase == 3 ? ProviderService.Copilot : null);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("missing")]
    [InlineData("unaudited")]
    public async Task UnvalidatedProcessingCannotBecomeAuthority(string corruption)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await CommitProcessing(f, SessionHostedProcessingAuthorization.AllowEligibleHistory);
        f.Mutate(corruption switch
        {
            "unknown" => "UPDATE session_provider_profile SET payload=replace(payload,'\"HostedProcessing\":1','\"HostedProcessing\":9');",
            "missing" => "UPDATE session_provider_profile SET payload=json_remove(payload,'$.HostedProcessing');",
            _ => "UPDATE session_provider_profile SET payload=replace(payload,'\"HostedProcessing\":1','\"HostedProcessing\":0');",
        });
        f.Reopen();
        await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
    }

    private static async Task<SessionProviderProfile> CommitProcessing(
        InteractionStorageFixture f, SessionHostedProcessingAuthorization processing)
    {
        var expected = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(f.Request, f.Token);
        return await f.Store.CommitProviderProfile(f.Request, expected,
            new SessionProviderProfileUpdate(new(ProviderService.Copilot), processing), static () => true, null, f.Token);
    }
}
