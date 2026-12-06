using System.Diagnostics;
using System.Security.Principal;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.Hosting;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Commands;
using Kora.Windows.Artifacts;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed class OwnedInstructionEditorCompositionTests : IDisposable
{
    private readonly string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
        ".net-test-artifacts", "instruction-composition", Guid.NewGuid().ToString("N")));
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };

    public OwnedInstructionEditorCompositionTests()
    {
        ActivitySource.AddActivityListener(listener);
        using var identity = WindowsIdentity.GetCurrent();
        Directory.CreateDirectory(Path.GetDirectoryName(root)!);
        RestrictedStorageDirectory.CreateRestrictedDirectory(root, identity.User!);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, ArtifactKind.Instruction)]
    [InlineData(RequestOrigin.ActivatedVoice, ArtifactKind.Instruction)]
    [InlineData(RequestOrigin.LocalUi, ArtifactKind.Prompt)]
    [InlineData(RequestOrigin.ActivatedVoice, ArtifactKind.Prompt)]
    public async Task ReviewedSaveUsesTheDurableWriterAndTheSavedItemIsUsableWhileItsSwitchIsOn(RequestOrigin origin, ArtifactKind kind)
    {
        var paths = new Paths(root);
        Directory.CreateDirectory(paths.RoamingRoot);
        var tasks = new WindowsSqliteHostTaskStore(paths);
        await tasks.InitializeAsync(TestContext.Current.CancellationToken);
        var interactions = new WindowsSqliteHostInteractionStore(paths, tasks, new Clock());
        await interactions.InitializeAsync(TestContext.Current.CancellationToken);
        await using var admission = new InstructionControlAdmission(interactions, interactions, new HostTaskCoordinator(tasks));
        var store = new WindowsOwnedInstructionStore(paths, kind);
        var revisions = new InstructionRevisionCatalogue(paths, kind);
        var preferences = new Preferences();
        var audit = new Audit();
        var use = new ArtifactUsePreferences(paths);
        var bundled = new ArtifactDefinition("bundled.test", ArtifactKind.Prompt, "Bundled", "Read only", "test",
            ["test"], "bundled", "1", new string('a', 64), "Body");
        var catalogue = new ArtifactCatalogue(revisions.Reconcile([bundled]), use);
        var actions = new OwnedInstructionEditorActions(store, admission, revisions, catalogue, audit,
            new BuiltInCommandRouter(new BuiltInCommandCatalog()), kind);
        using var reload = new ArtifactCatalogueReloadService(catalogue, paths, preferences,
            new ArtifactDirectoryConfigurationService(preferences, audit),
            new McpServerConfigurationService(paths, preferences, Path.Combine(root, "no-profile")),
            NullLogger<ArtifactCatalogueReloadService>.Instance,
            kind == ArtifactKind.Instruction ? revisions : new InstructionRevisionCatalogue(paths),
            kind == ArtifactKind.Instruction ? store : new WindowsOwnedInstructionStore(paths), Path.Combine(root, "no-profile"),
            kind == ArtifactKind.Prompt ? revisions : new InstructionRevisionCatalogue(paths, ArtifactKind.Prompt),
            kind == ArtifactKind.Prompt ? store : new WindowsOwnedInstructionStore(paths, ArtifactKind.Prompt));
        var text = "---\r\nkora-format: 1\r\nname: example\r\ndescription: Test\r\n---\r\nNative draft.\r\n";
        using var originalInput = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Desktop, HostOperation.Request);
        var review = new Review(text);
        var proposed = actions.PrepareSave("example", null, text);
        var saved = await actions.Save("example", null, proposed,
            admitted => review.Confirm("example", null, proposed, admitted), () => true, TestContext.Current.CancellationToken);
        saved.Published.Should().BeTrue();
        review.Reviews.Should().Be(1);
        audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        audit.Events.Should().OnlyContain(item => string.Equals(item.TargetId,
            kind == ArtifactKind.Instruction ? "definition.owned-instruction" : "definition.owned-prompt", StringComparison.Ordinal));
        var router = new ArtifactCommandRouter(catalogue);
        var command = "/" + kind.ToString().ToLowerInvariant() + " example";
        router.Match(command, "Kora").Invocation.Should().BeNull("the save holds the item until the catalogue reloads");
        reload.ReloadNow().Should().BeTrue();
        router.Match(command, "Kora").Invocation!.Artifact.Digest.Should().Be(saved.Current!.Document.Definition.Digest);
        var usable = router.Match(command, "Kora").Invocation!.Artifact;
        (await actions.IsCurrent(usable, () => true, TestContext.Current.CancellationToken)).Should().BeTrue();
        var useControl = usable.UseControlId ?? usable.Id;
        use.SetDisabled(useControl, true);
        router.Match(command, "Kora").Invocation.Should().BeNull("an item that is switched off is never used");
        reload.ReloadNow().Should().BeTrue();
        router.Match(command, "Kora").Invocation.Should().BeNull("reloading keeps the switch off");
        use.SetDisabled(useControl, false);
        router.Match(command, "Kora").Invocation.Should().NotBeNull();
        actions.RetireCapturedUse();
        router.Match(command, "Kora").Invocation.Should().NotBeNull("privacy closure retires captured use, not the switch");
        var target = Path.Combine(paths.RoamingRoot, OwnedDefinitionKind.DirectoryName(kind), "example" + OwnedDefinitionKind.Extension(kind));
        (await actions.IsCurrent(usable, () => true, TestContext.Current.CancellationToken)).Should().BeTrue();
        File.WriteAllText(target, text + "External edit.");
        (await actions.IsCurrent(usable, () => true, TestContext.Current.CancellationToken)).Should().BeFalse("a changed file is held");
        router.Match(command, "Kora").Invocation.Should().BeNull();
        reload.ReloadNow().Should().BeTrue();
        router.Match(command, "Kora").Invocation!.Artifact.Content.Should().Contain("External edit.");
        File.WriteAllText(target, "invalid");
        reload.ReloadNow().Should().BeFalse();
        catalogue.Artifacts.Should().NotContain(item => item.OwnedInstructionName != null);
    }
    public void Dispose()
    {
        listener.Dispose();
        if (Directory.Exists(root)) { Directory.Delete(root, recursive: true); }
    }

    private sealed record Paths(string LocalRoot) : IApplicationDataPaths
    {
        public string RoamingRoot => Path.Combine(LocalRoot, "Roaming");
    }
    private sealed class Preferences : IArtifactDirectoryPreferences
    {
        public ArtifactDirectorySettings Load() => ArtifactDirectorySettings.Empty;
        public void Save(ArtifactDirectorySettings settings) => throw new NotSupportedException();
    }
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 10, 11, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class Audit : ISecurityAuditLog
    {
        internal readonly List<SecurityAuditEvent> Events = [];
        public void Write(SecurityAuditEvent auditEvent) => Events.Add(auditEvent);
    }
    private sealed class Review(string expected) : IInstructionMutationReview
    {
        internal int Reviews;
        public Task<bool> Confirm(string name, OwnedInstructionSnapshot? original, ArtifactFileDocument? proposed, CancellationToken token)
        {
            proposed!.Text.Should().Be(expected);
            original.Should().BeNull();
            Reviews++;
            return Task.FromResult(true);
        }
    }
}
