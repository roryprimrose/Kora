using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Customizations;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Windows.Artifacts;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed partial class WindowsCustomizationStoreTests : IDisposable
{
    private readonly string fixtureDirectory = CreateFixtureDirectory();
    private string root => Path.Combine(fixtureDirectory, "storage");

    private static string CreateFixtureDirectory()
    {
        var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            ".net-test-artifacts", "customizations"));
        Directory.CreateDirectory(parent);
        var directory = Path.Combine(parent, Guid.NewGuid().ToString("N"));
        using var identity = WindowsIdentity.GetCurrent();
        RestrictedStorageDirectory.CreateRestrictedDirectory(directory,
            identity.User ?? throw new InvalidOperationException("The private fixture owner is unavailable."));
        return directory;
    }

    private WindowsCustomizationStore Create() => new(new Paths(root), Path.Combine(root, "editor-profile"), Path.Combine(root, "user-profile"));
    private sealed class DirectoryPreferences(ArtifactDirectorySettings settings) : IArtifactDirectoryPreferences
    {
        private ArtifactDirectorySettings current = settings;
        public ArtifactDirectorySettings Load() => current;
        public void Save(ArtifactDirectorySettings value) => current = value;
    }

    [Fact]
    public async Task Configured_sources_are_shared_by_native_and_metadata_inventory_and_removed_sources_cannot_be_read()
    {
        var paths = new Paths(root);
        var extra = Path.Combine(root, "custom-agents");
        Directory.CreateDirectory(root);
        using var identity = WindowsIdentity.GetCurrent();
        RestrictedStorageDirectory.CreateRestrictedDirectory(extra, identity.User!);
        var file = Path.Combine(extra, "helper.agent.md");
        WindowsOwnedInstructionStoreTests.WriteOwnedFile(file,
            Encoding.UTF8.GetBytes("---\nname: Helper\ndescription: Custom agent\n---\nCustom agent."));
        new FileInfo(file).GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier))
            .Should().Be(identity.User);
        var preferences = new DirectoryPreferences(new([], [], [], [extra], [], [], false));
        var store = new WindowsCustomizationStore(paths, Path.Combine(root, "editor-profile"),
            Path.Combine(root, "user-profile"), preferences);
        var source = (await store.List(TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;
        source.Scope.Should().Be(CustomizationScope.User);
        (await store.ListMetadataSources(TestContext.Current.CancellationToken)).Should().Equal(source);
        (await store.ReadMetadata(source, TestContext.Current.CancellationToken)).Name.Should().Be("Helper");
        preferences.Save(new([], [], [], [], [], [], false));
        (await store.List(TestContext.Current.CancellationToken)).Should().BeEmpty();
        await ((Func<Task>)(() => store.ReadMetadata(source, TestContext.Current.CancellationToken)))
            .Should().ThrowAsync<InvalidOperationException>();
        File.Exists(file).Should().BeTrue();
    }
    [Fact]
    public async Task An_unreadable_location_has_its_own_failure_without_synthetic_components_or_hiding_other_locations()
    {
        Directory.CreateDirectory(root);
        using var identity = WindowsIdentity.GetCurrent();
        var skills = Path.Combine(root, "too-many-skills");
        RestrictedStorageDirectory.CreateRestrictedDirectory(skills, identity.User!);
        for (var index = 0; index < 129; index++) { Directory.CreateDirectory(Path.Combine(skills, "skill" + index)); }
        var agents = Path.Combine(root, "custom-agents");
        RestrictedStorageDirectory.CreateRestrictedDirectory(agents, identity.User!);
        WindowsOwnedInstructionStoreTests.WriteOwnedFile(Path.Combine(agents, "helper.agent.md"),
            Encoding.UTF8.GetBytes("---\nname: Helper\ndescription: Custom agent\n---\nCustom agent."));
        var store = new WindowsCustomizationStore(new Paths(root), Path.Combine(root, "editor-profile"),
            Path.Combine(root, "user-profile"), new DirectoryPreferences(new([skills], [], [], [agents], [], [], false)));

        var listed = await store.List(TestContext.Current.CancellationToken);

        listed.Should().ContainSingle().Which.Kind.Should().Be(CustomizationKind.Agent);
        var check = () => store.CheckFolder(ArtifactSourceKind.Skill, skills, TestContext.Current.CancellationToken);
        check.Should().Throw<InvalidDataException>().WithMessage("*128 packages*");
        Directory.Delete(Path.Combine(skills, "skill128"));
        check.Should().NotThrow();
    }

    [Fact]
    public async Task Empty_User_lists_keep_fixed_locations_and_refuse_private_aliases_and_missing_destinations()
    {
        var token = TestContext.Current.CancellationToken;
        var paths = new Paths(root);
        var custom = Path.Combine(root, "outside");
        var fixedPath = Path.Combine(paths.RoamingRoot, "Instructions");
        var preferences = new DirectoryPreferences(new([], [custom], [], [], [], [], false));
        var store = new WindowsCustomizationStore(paths, Path.Combine(root, "editor-profile"),
            Path.Combine(root, "user-profile"), preferences);
        var source = await store.Create(CustomizationKind.Instruction, CustomizationScope.Kora, "fixed", token);
        await Save(store, source, null, Primary(source));
        var check = () => store.CheckFolder(ArtifactSourceKind.Instruction, custom, token);
        check.Should().Throw<FileNotFoundException>();
        using var identity = WindowsIdentity.GetCurrent();
        RestrictedStorageDirectory.CreateRestrictedDirectory(custom, identity.User!);
        check.Should().NotThrow();
        WindowsCustomizationStore.IsLocalFolder(custom).Should().BeTrue();
        WindowsCustomizationStore.IsLocalFolder(@"\\server\never").Should().BeFalse();
        WindowsCustomizationStore.IsLocalFolder(@"\\?\C:\never").Should().BeFalse();
        var destination = (await store.ListInstructionDestinations(token)).Should().ContainSingle().Subject;
        preferences.Save(new([], [fixedPath.ToUpperInvariant()], [], [fixedPath], [], [], false));
        (await store.List(token)).Should().ContainSingle().Which.Scope.Should().Be(CustomizationScope.Kora);
        (await store.ListInstructionDestinations(token)).Should().BeEmpty();
        await store.Invoking(value => value.CreateInstruction(destination, "unsaved", token))
            .Should().ThrowAsync<InvalidOperationException>();
        Directory.EnumerateFileSystemEntries(custom).Should().BeEmpty();
        preferences.Save(new([], [], [], [], [], [], false));
        (await store.List(token)).Should().ContainSingle().Which.Location.Should().Be(source.Location);
    }

    [Fact]
    public async Task Skills_in_sub_folders_and_behind_a_folder_link_are_listed_by_their_real_path()
    {
        Directory.CreateDirectory(root);
        using var identity = WindowsIdentity.GetCurrent();
        var skills = Path.Combine(root, "skills");
        var outside = Path.Combine(root, "linked-repository");
        RestrictedStorageDirectory.CreateRestrictedDirectory(skills, identity.User!);
        RestrictedStorageDirectory.CreateRestrictedDirectory(outside, identity.User!);
        var nested = Path.Combine(skills, "group", "nested");
        Directory.CreateDirectory(nested);
        Directory.CreateDirectory(Path.Combine(outside, "linked"));
        WindowsOwnedInstructionStoreTests.WriteOwnedFile(Path.Combine(nested, "SKILL.md"),
            Encoding.UTF8.GetBytes("---\nname: nested\ndescription: Nested skill\n---\nNested."));
        var linked = Path.Combine(outside, "linked", "SKILL.md");
        WindowsOwnedInstructionStoreTests.WriteOwnedFile(linked,
            Encoding.UTF8.GetBytes("---\nname: linked\ndescription: Linked skill\n---\nLinked."));
        var link = Path.Combine(skills, "repository");
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            Arguments = "/d /c mklink /J \"" + link + "\" \"" + outside + "\"",
        };
        using (var process = System.Diagnostics.Process.Start(start)!)
        {
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            process.ExitCode.Should().Be(0);
        }
        var preferences = new DirectoryPreferences(new([skills], [], [], [], [], [], false));
        var store = new WindowsCustomizationStore(new Paths(root), Path.Combine(root, "editor-profile"),
            Path.Combine(root, "user-profile"), preferences);

        var listed = await store.List(TestContext.Current.CancellationToken);

        listed.Select(source => source.Name).Should().BeEquivalentTo("nested", "linked");
        listed.Should().OnlyContain(source => source.UnavailableReason == null);
        var fromLink = listed.Single(source => string.Equals(source.Name, "linked", StringComparison.Ordinal));
        fromLink.Location.Should().Be(linked, "the link is followed to its real folder");
        (await store.Read(fromLink, TestContext.Current.CancellationToken)).Files.Should().ContainSingle();
        preferences.Save(new([], [], [], [], [], [], false));
        await ((Func<Task>)(() => store.Read(fromLink, TestContext.Current.CancellationToken)))
            .Should().ThrowAsync<InvalidOperationException>();
        Directory.Delete(link);
    }

    [Fact]
    public async Task A_user_skill_kora_cannot_parse_is_listed_with_its_reason_and_no_switch()
    {
        Directory.CreateDirectory(root);
        using var identity = WindowsIdentity.GetCurrent();
        var skills = Path.Combine(root, "skills");
        RestrictedStorageDirectory.CreateRestrictedDirectory(skills, identity.User!);
        Directory.CreateDirectory(Path.Combine(skills, "valid"));
        Directory.CreateDirectory(Path.Combine(skills, "folded"));
        WindowsOwnedInstructionStoreTests.WriteOwnedFile(Path.Combine(skills, "valid", "SKILL.md"),
            Encoding.UTF8.GetBytes("---\nname: valid\ndescription: Valid skill\n---\nValid."));
        WindowsOwnedInstructionStoreTests.WriteOwnedFile(Path.Combine(skills, "folded", "SKILL.md"),
            Encoding.UTF8.GetBytes("---\nname: folded\ndescription: >\n  Folded text\n---\nFolded."));
        var store = new WindowsCustomizationStore(new Paths(root), Path.Combine(root, "editor-profile"),
            Path.Combine(root, "user-profile"), new DirectoryPreferences(new([skills], [], [], [], [], [], false)));

        var listed = await store.List(TestContext.Current.CancellationToken);

        listed.Single(source => string.Equals(source.Name, "valid", StringComparison.Ordinal)).UnavailableReason.Should().BeNull();
        var folded = listed.Single(source => string.Equals(source.Name, "folded", StringComparison.Ordinal));
        folded.IsReadOnly.Should().BeTrue();
        folded.UnavailableReason.Should().StartWith("Kora can't use this file because its format isn't supported");
        await ((Func<Task>)(() => store.Read(folded, TestContext.Current.CancellationToken)))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    private sealed record Paths(string Root) : IApplicationDataPaths
    {
        public string LocalRoot => Path.Combine(Root, "local");
        public string RoamingRoot => Path.Combine(Root, "roaming");
    }

    private static CustomizationFile Primary(CustomizationSource source, string body = "") =>
        new(source.PrimaryFile, Encoding.UTF8.GetBytes(CustomizationLayout.Template(source.Kind, source.Name) + body));
    private static Task<CustomizationSnapshot> Save(WindowsCustomizationStore store, CustomizationSource source,
        CustomizationSnapshot? before, params CustomizationFile[] files) =>
        store.Save(source, before, files, () => true, operation => Task.FromResult(operation()), TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(CustomizationKind.Skill, CustomizationScope.Kora)]
    [InlineData(CustomizationKind.Instruction, CustomizationScope.Kora)]
    [InlineData(CustomizationKind.Agent, CustomizationScope.Kora)]
    [InlineData(CustomizationKind.McpServer, CustomizationScope.Kora)]
    [InlineData(CustomizationKind.Prompt, CustomizationScope.Kora)]
    [InlineData(CustomizationKind.Skill, CustomizationScope.User)]
    [InlineData(CustomizationKind.Agent, CustomizationScope.User)]
    public async Task Complete_create_read_edit_conflict_and_reopen_roundtrip(CustomizationKind kind, CustomizationScope scope)
    {
        var store = Create();
        var source = await store.Create(kind, scope, "example", TestContext.Current.CancellationToken);
        var saved = await Save(store, source, null, Primary(source));
        saved.Files.Single().Text.Should().Contain(kind switch
        {
            CustomizationKind.McpServer => "https://example.invalid",
            CustomizationKind.Prompt => "Write the saved user request here.",
            _ => "Write the guidance",
        });
        var content = saved.Files.Single().WithText(kind == CustomizationKind.McpServer
            ? "{\"url\":\"https://changed.invalid/mcp\"}" : saved.Files.Single().Text + "Changed.");
        var edited = await Save(store, source, saved, content);
        edited.Revision.Should().NotBe(saved.Revision);
        var conflict = () => Save(store, source, saved, Primary(source));
        await conflict.Should().ThrowAsync<InvalidOperationException>();
        var reopened = Create();
        var listed = await reopened.List(TestContext.Current.CancellationToken);
        var selected = listed.Single(item => string.Equals(item.Id, source.Id, StringComparison.Ordinal));
        (await reopened.Read(selected, TestContext.Current.CancellationToken)).Files.Single().Text.Should().Be(content.Text);
    }

    [Fact]
    public async Task Interrupted_user_package_transaction_survives_restart_and_requires_exact_recovery_review()
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.Skill, CustomizationScope.User, "example", TestContext.Current.CancellationToken);
        store.AfterComponentPublished = _ => throw new IOException("Simulated interrupted publication");
        await ((Func<Task>)(() => Save(store, source, null, Primary(source), new("references\\notes.md", Encoding.UTF8.GetBytes("Reference")))))
            .Should().ThrowAsync<IOException>();
        var restarted = Create();
        var pending = (await restarted.List(TestContext.Current.CancellationToken)).Single(item => string.Equals(item.Id, source.Id, StringComparison.Ordinal));
        await ((Func<Task>)(() => restarted.Read(pending, TestContext.Current.CancellationToken))).Should().ThrowAsync<InvalidOperationException>();
        var recovery = await restarted.ReadRecovery(pending, TestContext.Current.CancellationToken);
        recovery.RecoveryDetails.Should().Contain("Original complete").And.Contain("Current complete").And.Contain("Proposed complete");
        var completed = await Save(restarted, pending, recovery, recovery.Files.ToArray());
        completed.Files.Select(file => file.Name).Should().Equal("SKILL.md", "references\\notes.md");
        (await restarted.Read(pending, TestContext.Current.CancellationToken)).RecoveryDetails.Should().BeNull();
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("replacement")]
    [InlineData("occupied")]
    [InlineData("cancel")]
    [InlineData("revoked")]
    [InlineData("post-cancel")]
    public async Task Prompt_publication_rechecks_staged_source_and_admission_without_overwrite_or_rollback(string change)
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.Prompt, CustomizationScope.Kora, "example", TestContext.Current.CancellationToken);
        var original = change is "occupied" ? null : await Save(store, source, null, Primary(source));
        var proposed = Primary(source, "Generated request.");
        var retained = change is "changed" or "occupied" ? Primary(source, "External request.") : original!.Files.Single();
        var eligible = true;
        var finalChecks = 0;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        store.BeforePromptPublication = () =>
        {
            finalChecks++;
            if (change is "changed") { File.WriteAllBytes(source.Location, retained.CopyBytes()); }
            if (change is "replacement")
            {
                File.Move(source.Location, source.Location + ".previous");
                WindowsOwnedInstructionStoreTests.WriteOwnedFile(source.Location, retained.CopyBytes());
            }
            if (change is "occupied") { WindowsOwnedInstructionStoreTests.WriteOwnedFile(source.Location, retained.CopyBytes()); }
            if (change is "cancel") { cancellation.Cancel(); }
            if (change is "revoked") { eligible = false; }
        };
        var publications = 0;
        store.AfterComponentPublished = _ =>
        {
            publications++;
            if (change is "post-cancel") { cancellation.Cancel(); }
        };
        var publish = () => store.Save(source, original, [proposed], () => eligible,
            operation => Task.FromResult(operation()), cancellation.Token);
        if (change is "cancel" or "post-cancel") { await publish.Should().ThrowAsync<OperationCanceledException>(); }
        else { await publish.Should().ThrowAsync<InvalidOperationException>(); }
        finalChecks.Should().Be(1);
        publications.Should().Be(change is "post-cancel" ? 1 : 0);
        File.ReadAllBytes(source.Location).Should().Equal(change is "post-cancel" ? proposed.CopyBytes() : retained.CopyBytes());
        Directory.GetFiles(Path.GetDirectoryName(source.Location)!, ".customization-*.tmp").Should().BeEmpty();
        Directory.GetFiles(Path.Combine(root, "local", "DefinitionTransactions")).Should().ContainSingle();
        var recovery = await store.ReadRecovery(source, TestContext.Current.CancellationToken);
        recovery.Files.Single().CopyBytes().Should().Equal(proposed.CopyBytes());
        recovery.RecoveryDetails.Should().NotBeNull("uncertain attempts remain explicitly inspection-required, not automatically retried");
    }

    [Fact]
    public async Task Component_add_rename_remove_publishes_the_exact_complete_file_set()
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.Skill, CustomizationScope.Kora, "example", TestContext.Current.CancellationToken);
        var first = await Save(store, source, null, Primary(source), new("references\\old.md", Encoding.UTF8.GetBytes("Retained")));
        var changed = await Save(store, source, first, Primary(source), new("references\\new.md", Encoding.UTF8.GetBytes("Retained")));
        changed.Files.Select(file => file.Name).Should().Equal("SKILL.md", "references\\new.md");
        File.Exists(Path.Combine(Path.GetDirectoryName(source.Location)!, "references", "old.md")).Should().BeFalse();
        var removed = await Save(store, source, changed, Primary(source));
        removed.Files.Should().ContainSingle();
    }

    [Fact]
    public async Task File_directory_conflicts_are_rejected_before_any_component_or_journal_is_published()
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.Skill, CustomizationScope.Kora, "example", TestContext.Current.CancellationToken);
        Func<Task> save = () => Save(store, source, null, Primary(source),
            new("references", Encoding.UTF8.GetBytes("File")), new("references\\notes.md", Encoding.UTF8.GetBytes("Child")));
        await save.Should().ThrowAsync<InvalidDataException>();
        File.Exists(source.Location).Should().BeFalse();
        Directory.Exists(Path.GetDirectoryName(source.Location)).Should().BeFalse();
        Directory.Exists(Path.Combine(root, "local", "DefinitionTransactions")).Should().BeFalse();
    }

    [Theory]
    [InlineData("notes.md", "Notes.md", false)]
    [InlineData("Notes.md", "notes.md", false)]
    [InlineData("references\\notes.md", "references\\Notes.md", true)]
    public async Task Case_only_component_rename_publishes_exact_casing_and_recovers_after_deletion(
        string before, string after, bool interrupt)
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.Skill, CustomizationScope.User, "example", TestContext.Current.CancellationToken);
        var first = await Save(store, source, null, Primary(source), new(before, Encoding.UTF8.GetBytes("Retained")));
        if (interrupt) { store.AfterComponentPublished = _ => throw new IOException("Interrupted after case-only deletion"); }
        CustomizationSnapshot renamed;
        if (interrupt)
        {
            await ((Func<Task>)(() => Save(store, source, first, Primary(source), new(after, Encoding.UTF8.GetBytes("Retained")))))
                .Should().ThrowAsync<IOException>();
            File.Exists(Path.Combine(Path.GetDirectoryName(source.Location)!, before)).Should().BeFalse();
            var restarted = Create();
            var pending = (await restarted.List(TestContext.Current.CancellationToken)).Single(item =>
                string.Equals(item.Id, source.Id, StringComparison.Ordinal));
            var recovery = await restarted.ReadRecovery(pending, TestContext.Current.CancellationToken);
            renamed = await Save(restarted, pending, recovery, recovery.Files.ToArray());
        }
        else { renamed = await Save(store, source, first, Primary(source), new(after, Encoding.UTF8.GetBytes("Retained"))); }
        renamed.Files.Select(file => file.Name).Should().Equal(new[] { "SKILL.md", after }.Order(StringComparer.Ordinal));
        renamed.Files.Single(file => string.Equals(file.Name, after, StringComparison.Ordinal)).Text.Should().Be("Retained");
        Directory.GetFiles(Path.Combine(root, "local", "DefinitionTransactions")).Should().BeEmpty();
    }

    [Fact]
    public async Task Mcp_save_changes_only_the_selected_server_bytes()
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.McpServer, CustomizationScope.Kora, "example", TestContext.Current.CancellationToken);
        await Save(store, source, null, Primary(source));
        const string external = "{/*keep*/\"servers\":{\"example\":{\"url\":\"https://old.invalid\"},\"other\":{\"command\":\"untouched\"}}}";
        File.WriteAllText(source.Location, external);
        var current = await store.Read(source, TestContext.Current.CancellationToken);
        await Save(store, source, current, new CustomizationFile("server.json", Encoding.UTF8.GetBytes("{\"url\":\"https://new.invalid\"}")));
        File.ReadAllText(source.Location).Should().Be(external.Replace("https://old.invalid", "https://new.invalid", StringComparison.Ordinal));
    }

    [Fact]
    public void Journal_roundtrips_required_instruction_source_without_persisting_derived_policy()
    {
        var source = new CustomizationSource(SensitiveDataInstruction.Id, CustomizationKind.Instruction,
            CustomizationScope.BuiltIn, "Required instruction", "Embedded", "required.instructions.md", IsReadOnly: true);
        var journal = new WindowsCustomizationStore.Journal(source, new string('0', 48), [], []);

        var recovered = WindowsCustomizationStore.DeserializeJournal(JsonSerializer.SerializeToUtf8Bytes(journal));

        recovered.Source.Should().Be(source);
        recovered.Source.IsBuiltInInstruction.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recovery_rejects_unknown_and_duplicate_journal_properties(bool duplicate)
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.Skill, CustomizationScope.User, "example", TestContext.Current.CancellationToken);
        store.AfterComponentPublished = _ => throw new IOException("Interrupted");
        await ((Func<Task>)(() => Save(store, source, null, Primary(source)))).Should().ThrowAsync<IOException>();
        var journal = Directory.GetFiles(Path.Combine(root, "local", "DefinitionTransactions")).Single();
        var content = File.ReadAllText(journal);
        File.WriteAllText(journal, content.Insert(1, duplicate ? "\"DirectoryIdentity\":\"invalid\"," : "\"Unexpected\":true,"));
        await ((Func<Task>)(() => Create().List(TestContext.Current.CancellationToken))).Should().ThrowAsync<InvalidDataException>();
        await ((Func<Task>)(() => store.ReadRecovery(source, TestContext.Current.CancellationToken))).Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Recovery_does_not_overwrite_an_external_edit()
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.Skill, CustomizationScope.User, "example", TestContext.Current.CancellationToken);
        var saved = await Save(store, source, null, Primary(source));
        store.AfterComponentPublished = _ => throw new IOException("Interrupted");
        var interrupted = () => Save(store, source, saved, Primary(source, "Changed."),
            new CustomizationFile("note.md", Encoding.UTF8.GetBytes("Note")));
        await interrupted.Should().ThrowAsync<IOException>();
        File.WriteAllText(source.Location, "An external change");
        var recovery = await store.ReadRecovery(source, TestContext.Current.CancellationToken);
        store.AfterComponentPublished = null;
        await ((Func<Task>)(() => Save(store, source, recovery, recovery.Files.ToArray()))).Should().ThrowAsync<InvalidOperationException>();
        File.ReadAllText(source.Location).Should().Be("An external change");
        Directory.GetFiles(Path.Combine(root, "local", "DefinitionTransactions")).Should().ContainSingle();
    }

    [Fact]
    public async Task Empty_directory_inventory_is_bounded_without_publishing_changes()
    {
        var store = Create();
        var source = await store.Create(CustomizationKind.Skill, CustomizationScope.Kora, "example", TestContext.Current.CancellationToken);
        await Save(store, source, null, Primary(source));
        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.User ?? throw new InvalidOperationException("The private fixture owner is unavailable.");
        for (var index = 0; index < 129; index++)
        {
            RestrictedStorageDirectory.CreateRestrictedDirectory(
                Path.Combine(Path.GetDirectoryName(source.Location)!, "directory" + index), owner);
        }
        await ((Func<Task>)(() => store.Read(source, TestContext.Current.CancellationToken))).Should().ThrowAsync<InvalidDataException>();
        Directory.GetFiles(Path.Combine(root, "local", "DefinitionTransactions")).Should().BeEmpty();
    }

    public void Dispose()
    {
        if (Directory.Exists(fixtureDirectory)) { Directory.Delete(fixtureDirectory, recursive: true); }
    }
}