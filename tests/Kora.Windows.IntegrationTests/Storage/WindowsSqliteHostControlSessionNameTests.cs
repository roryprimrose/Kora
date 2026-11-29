using AwesomeAssertions;

using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

[Collection("Host tracing")]
public sealed class WindowsSqliteHostControlSessionNameTests
{
    public static readonly TheoryData<string, string> Creators = new()
    {
        { "routing", "Session routing" },
        { "shared-skill", "Shared skills" },
        { "owned-skill", "Skill control" },
        { "manual-call", "Call control" },
        { "maintenance", "Maintenance" },
        { "logon-startup", "Startup at sign-in" },
        { "instruction", "Instructions" },
        { "audio", "Audio control" },
        { "diagnostic-retention", "Diagnostic retention" },
        { "audit-retention", "Audit retention" },
        { "exact-grant", "Permission grants" },
        { "bundled", "Computer control" },
        { "version", "Kora version" },
    };

    [Theory]
    [MemberData(nameof(Creators))]
    public async Task Host_control_sessions_commit_a_fixed_name_atomically_and_are_never_listed_unnamed(string creator, string name)
    {
        using var f = new InteractionStorageFixture();
        await f.Tasks.InitializeAsync(f.Token);
        await f.Store.InitializeAsync(f.Token);
        await f.RunAsync(() => f.Store.RecordControlIntentAsync(f.Request, f.Token));
        var authority = await f.RunAsync(() => Create(f.Store, creator, f.Request, f.Token));
        f.Reopen();
        var entry = await f.RunAsync(() => f.Store.ReadMetadataAsync(authority.SessionId, f.Token));
        entry.Authority.Should().Be(authority);
        entry.Metadata!.Name.Value.Should().Be(name);
        entry.Metadata.Revision.Value.Should().Be(1);
        (await f.RunAsync(() => f.Store.ReadMetadataPageAsync(null, 50, f.Token))).Records
            .Should().ContainSingle().Which.Metadata.Should().Be(entry.Metadata);
    }

    private static ValueTask<WorkSessionAuthorization> Create(WindowsSqliteHostInteractionStore store, string creator,
        HostRequest request, CancellationToken token) => creator switch
    {
        "routing" => store.CreateRoutingControlSessionAsync(request, static () => true, token),
        "shared-skill" => store.CreateSharedSkillSessionAsync(request, static () => true, token),
        "owned-skill" => store.CreateOwnedSkillSession(request, static () => true, token),
        "manual-call" => store.CreateManualCallControlSessionAsync(request, static () => true, token),
        "maintenance" => store.CreateMaintenanceControlSessionAsync(request, static () => true, token),
        "logon-startup" => store.CreateLogonStartupSession(request, static () => true, token),
        "instruction" => store.CreateInstructionSession(request, static () => true, token),
        "audio" => store.CreateAudioControlSessionAsync(request, static () => true, token),
        "diagnostic-retention" => store.CreateDiagnosticRetentionSessionAsync(request, static () => true, token),
        "audit-retention" => store.CreateAuditRetentionSessionAsync(request, static () => true, token),
        "exact-grant" => store.CreateExactGrantControlSessionAsync(request, static () => true, token),
        "bundled" => store.CreateBundledControlSessionAsync(request, static () => true, token),
        _ => store.CreateSessionAsync(request, new("Kora version"), token),
    };
}
