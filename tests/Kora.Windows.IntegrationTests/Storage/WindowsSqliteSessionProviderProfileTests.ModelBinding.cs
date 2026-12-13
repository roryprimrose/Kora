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
    [Theory]
    [InlineData("system-ordinary")]
    [InlineData("wrong-reason")]
    [InlineData("invocation")]
    [InlineData("origin")]
    [InlineData("grant-fields")]
    public async Task Tampered_system_audit_shape_never_becomes_authenticated_profile_or_grant_authority(string attack)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var (previous, upgraded) = ThinkingBindings();
        var expected = await CommitAsync(f, Explicit(previous));
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(f.Request, f.Token);
            await f.Store.CommitProviderProfile(f.Request, expected, new SessionProviderProfileUpdate(Explicit(upgraded), expected.HostedProcessing),
                static () => true, null, attack is "system-ordinary" ? ProviderProfileChangeKind.UserSelection
                    : ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1, f.Token);
        }
        var payload = Scalar(f, "SELECT payload FROM session_provider_profile;");
        var mutation = attack switch
        {
            "system-ordinary" => "'$.Audit.Initiator',0",
            "wrong-reason" => "'$.Audit.ReasonCode','unknown-migration'",
            "invocation" => "'$.Request.InvocationId',json('{\"Value\":\"11111111-1111-1111-1111-111111111111\"}')",
            "origin" => "'$.Request.Origin',2",
            _ => "'$.ApprovalId',json('{\"Value\":\"11111111-1111-1111-1111-111111111111\"}'),'$.GrantRevision',json('{\"Value\":1}')",
        };
        // Attack existing authenticated evidence; never mint a replacement signature or a grant.
        f.Mutate("UPDATE security_audit_events SET envelope=json_set(envelope," + mutation
            + ") WHERE json_extract(envelope,'$.Audit.ActionId')='session.provider-profile';");
        f.Reopen();
        await f.Store.Invoking(store => store.InitializeAsync(f.Token).AsTask()).Should().ThrowAsync<InvalidDataException>();
        Scalar(f, "SELECT payload FROM session_provider_profile;").Should().Be(payload);
        f.Count("scoped_grants").Should().Be(0);
    }

    [Theory]
    [InlineData(ProviderProfileChangeKind.UserSelection)]
    [InlineData(ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1)]
    public async Task Classified_composite_commit_retains_processing_and_authoritative_migration_reason(ProviderProfileChangeKind kind)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var (previous, upgraded) = ThinkingBindings();
        var expected = await CommitAsync(f, Explicit(previous));
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(f.Request, f.Token);
        var update = new SessionProviderProfileUpdate(Explicit(upgraded), expected.HostedProcessing);
        var saved = await f.Store.CommitProviderProfile(f.Request, expected, update, static () => true, null, kind, f.Token);
        saved.HostedProcessing.Should().Be(update.HostedProcessing);
        Scalar(f, "SELECT payload FROM session_provider_profile;").Should().StartWith("{\"Schema\":3,");
        Scalar(f, "SELECT count(*) FROM security_audit_events WHERE json_extract(envelope,'$.Audit.ReasonCode')='legacy-ollama-thinking-default-v1';")
            .Should().Be(kind == ProviderProfileChangeKind.UserSelection ? "0" : "3");
        var reopened = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        reopened.Revision.Should().Be(saved.Revision);
        reopened.Session.Should().Be(saved.Session);
        reopened.HostedProcessing.Should().Be(saved.HostedProcessing);
        reopened.Desired.Serialize().Should().Be(saved.Desired.Serialize());
        reopened.Held.Should().BeFalse();
    }

    private static (ProviderProfileTuple Previous, ProviderProfileTuple Upgraded) ThinkingBindings()
    {
        var account = new ProviderAccountId("account");
        var model = new ProviderChoiceId("model");
        ProviderProfileOption[] context = [new(new("bounded"), "Host bounded", true)];
        ProviderProfileOption[] old = [new(new("off"), "Off", false)];
        var previous = new ProviderProfileTuple(ProviderService.Local, account, default, model, new("off"), context[0].Id,
            ProviderModelBinding.Compute(ProviderService.Local, account, model, old, context, ["digest=" + new string('A', 64)]),
            new string('a', 64));
        var upgraded = previous with { Reasoning = new("default"), ModelBinding = ProviderModelBinding.Compute(
            ProviderService.Local, account, model, [new(new("default"), "Model default", false, ProviderDefault: true), .. old],
            context, ["digest=" + new string('A', 64)]) };
        return (previous, upgraded);
    }

    [Theory]
    [InlineData("processing")]
    [InlineData("service")]
    [InlineData("model")]
    [InlineData("context")]
    [InlineData("invocation")]
    [InlineData("origin")]
    [InlineData("new-off")]
    public async Task System_migration_kind_cannot_change_companions_or_replace_original_native_source(string change)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var (previous, upgraded) = ThinkingBindings();
        var expected = await CommitAsync(f, Explicit(previous));
        var desired = change switch
        {
            "service" => new SessionProviderOverrides(ProviderService.Unset),
            "model" => Explicit(upgraded with { Model = new("other-model") }),
            "context" => Explicit(upgraded with { Context = new("other-context") }),
            "new-off" => Explicit(upgraded with { Reasoning = new("off") }),
            _ => Explicit(upgraded),
        };
        var update = new SessionProviderProfileUpdate(desired, change is "processing"
            ? SessionHostedProcessingAuthorization.AllowEligibleHistory : expected.HostedProcessing);
        var request = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()),
            change is "origin" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi,
            change is "invocation" ? new(Guid.NewGuid()) : null);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var audit = ReadAudit(f);
        await f.Store.Invoking(store => store.CommitProviderProfile(request, expected, update, static () => true, null,
            ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1, f.Token).AsTask()).Should().ThrowAsync<Exception>();
        var after = await f.Store.ReadProviderProfile(request.SessionId, f.Token);
        after.Desired.Serialize().Should().Be(expected.Desired.Serialize());
        after.HostedProcessing.Should().Be(expected.HostedProcessing);
        after.Revision.Should().Be(expected.Revision);
        ReadAudit(f).Should().Be(audit);
    }

    [Theory]
    [InlineData(ProviderProfileChangeKind.LegacyOllamaThinkingDefaultV1)]
    [InlineData((ProviderProfileChangeKind)99)]
    public async Task Classified_kind_cannot_supply_missing_commit_authority_or_admit_an_unknown_kind(ProviderProfileChangeKind kind)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var expected = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using var root = HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RecordControlIntentAsync(f.Request, f.Token);
        var audit = ReadAudit(f);
        await f.Store.Invoking(store => store.CommitProviderProfile(f.Request, expected,
            new SessionProviderProfileUpdate(Explicit(ModelBinding()), expected.HostedProcessing), static () => false, null, kind, f.Token).AsTask())
            .Should().ThrowAsync<Exception>();
        (await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token)).Revision.Should().Be(expected.Revision);
        ReadAudit(f).Should().Be(audit);
    }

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
