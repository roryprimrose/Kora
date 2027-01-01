using AwesomeAssertions;

using System.Text.Json.Nodes;

using Kora.Application.Configuration;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Mcp;

namespace Kora.Application.UnitTests.Configuration;

public sealed class LocalArtifactDirectoryPreferencesTests
{
    [Fact]
    public void Missing_preferences_return_empty_settings()
    {
        new LocalArtifactDirectoryPreferences(new Store()).Load()
            .Should().BeSameAs(ArtifactDirectorySettings.Empty);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    public void Capability_inventory_requires_a_bounded_array(string inventory)
    {
        Invalid("""{"Version":4,"UseDefaultDirectories":false,"Skills":[],"Instructions":[],"Prompts":[],"Agents":[],"McpConfigurationFiles":[],"IncludedMcpServerIds":[],"McpCapabilities":"""
            + inventory + "}");
    }

    [Fact]
    public void CapabilityDefaultsAndIndividualExceptionsRoundTripWithoutRawIdentities()
    {
        var serverId = new string('a', 64);
        var selection = McpCapabilitySelection.Default.SetCategory(serverId, McpCapabilityCategory.Resources, false)
            .SetItem(serverId, McpCapabilityKind.Resource, "data://private-item", true)
            .SetItem(serverId, McpCapabilityKind.Tool, "private-tool", false);
        var store = new Store();
        var preferences = new LocalArtifactDirectoryPreferences(store);
        preferences.Save(new([], [], [], [], [], [serverId], mcpCapabilities: selection));
        var saved = preferences.Load();
        saved.McpCapabilities.IsEnabled(serverId, McpCapabilityKind.Resource, "data://private-item").Should().BeTrue();
        saved.McpCapabilities.IsEnabled(serverId, McpCapabilityKind.Resource, "data://new-item").Should().BeFalse();
        saved.McpCapabilities.IsEnabled(serverId, McpCapabilityKind.Tool, "private-tool").Should().BeFalse();
        saved.McpCapabilities.IsEnabled(serverId, McpCapabilityKind.Prompt, "new-prompt").Should().BeTrue();
        store.Text.Should().NotContain("private-item").And.NotContain("private-tool");
        saved.WithDefaults(ArtifactDirectorySettings.Empty).McpCapabilities.Fingerprint(serverId)
            .Should().Be(selection.Fingerprint(serverId));
        store.Text = store.Text!.Replace("\"Enabled\":false", "\"Enabled\":\"false\"", StringComparison.Ordinal);
        FluentActions.Invoking(() => preferences.Load()).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[null]")]
    [InlineData("[{}]")]
    [InlineData("""[{"ServerId":"bad","Category":0,"Enabled":true,"Items":[]}]""")]
    [InlineData("""[{"ServerId":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","Category":99,"Enabled":true,"Items":[]}]""")]
    [InlineData("""[{"ServerId":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","Category":0,"Enabled":true,"Items":[null]}]""")]
    [InlineData("""[{"ServerId":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","Category":0,"Enabled":true,"Items":[{}]}]""")]
    public void InvalidCapabilityControlStateFailsClosed(string capabilities) =>
        Invalid("{\"Version\":4,\"UseDefaultDirectories\":false,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],"
            + "\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[],\"McpCapabilities\":" + capabilities + "}");

    [Theory]
    [InlineData("ServerId", "null")]
    [InlineData("ServerId", "true")]
    [InlineData("ServerId", "\"bad\"")]
    [InlineData("Category", "\"0\"")]
    [InlineData("Category", "2147483648")]
    [InlineData("Category", "0.5")]
    [InlineData("Category", "99")]
    [InlineData("Enabled", "null")]
    [InlineData("Enabled", "\"true\"")]
    [InlineData("Revision", "\"1\"")]
    [InlineData("Revision", "9223372036854775808")]
    [InlineData("Revision", "0.5")]
    [InlineData("Revision", "-1")]
    [InlineData("Items", "null")]
    [InlineData("Items", "{}")]
    [InlineData("Items", "[null]")]
    public void MalformedSavedCapabilityFieldsNeverBecomeDefaultConsideration(string property, string value)
    {
        var category = ValidSavedCapabilityCategory();
        category[property] = JsonNode.Parse(value);
        AssertInvalidSavedCapabilities("[" + category.ToJsonString() + "]");
    }

    [Theory]
    [InlineData("Key", "null")]
    [InlineData("Key", "42")]
    [InlineData("Key", "\"not-a-capability-digest\"")]
    [InlineData("Enabled", "null")]
    [InlineData("Enabled", "0")]
    public void MalformedSavedCapabilityOverridesNeverBecomeDefaults(string property, string value)
    {
        var category = ValidSavedCapabilityCategory();
        category["Items"]![0]![property] = JsonNode.Parse(value);
        AssertInvalidSavedCapabilities("[" + category.ToJsonString() + "]");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OversizedSavedCapabilityCollectionsAreRejectedBeforeAnyWrite(bool overrides)
    {
        var category = ValidSavedCapabilityCategory();
        var categories = "[" + string.Join(",", Enumerable.Repeat("{}",
            McpCapabilitySelection.MaximumCategories + 1)) + "]";
        if (overrides)
        {
            category["Items"] = JsonNode.Parse("[" + string.Join(",", Enumerable.Repeat(
                "{}", McpCapabilitySelection.MaximumOverrides + 1)) + "]");
            categories = "[" + category.ToJsonString() + "]";
        }
        AssertInvalidSavedCapabilities(categories);
    }

    private static JsonObject ValidSavedCapabilityCategory() => new()
    {
        ["ServerId"] = new string('a', 64),
        ["Category"] = (int)McpCapabilityCategory.Tools,
        ["Enabled"] = true,
        ["Revision"] = 1,
        ["Items"] = new JsonArray(new JsonObject
        {
            ["Key"] = McpCapabilitySelection.ItemKey(McpCapabilityKind.Tool, "search"),
            ["Enabled"] = false,
        }),
    };

    private static void AssertInvalidSavedCapabilities(string categories)
    {
        var text = "{\"Version\":4,\"UseDefaultDirectories\":false,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],"
            + "\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[],\"McpCapabilities\":" + categories + "}";
        var store = new Store { Text = text };
        FluentActions.Invoking(() => new LocalArtifactDirectoryPreferences(store).Load()).Should().Throw<InvalidDataException>();
        store.Text.Should().Be(text);
        store.Writes.Should().Be(0);
    }

    [Fact]
    public void Public_constructor_uses_application_data_paths()
    {
        var root = Path.Combine(Path.GetTempPath(), "Kora", Guid.NewGuid().ToString("N"));

        new LocalArtifactDirectoryPreferences(new Paths(root)).Load()
            .Should().BeSameAs(ArtifactDirectorySettings.Empty);
    }

    [Fact]
    public void User_locations_survive_edits_empty_lists_and_restore_without_changing_Kora_or_other_choices()
    {
        var root = Path.GetFullPath(Path.Combine("preferences", "defaults"));
        var probe = new TestLocationProbe(root);
        var defaults = probe.Defaults;
        var store = new Store();
        var preferences = new LocalArtifactDirectoryPreferences(store, defaults);
        preferences.Load().Should().BeSameAs(defaults);
        store.Writes.Should().Be(0);
        const ArtifactSourceKind kind = ArtifactSourceKind.Skill;
        var configuration = new ArtifactDirectoryConfigurationService(preferences, new Audit(), probe);
        var token = TestContext.Current.CancellationToken;
        var initial = configuration.ReadLocations(kind, token);
        var fixedPath = initial.Single(item => item.IsFixed).Path;
        var custom = Path.Combine(root, "custom");
        FluentActions.Invoking(() => configuration.Remove(kind, fixedPath)).Should().Throw<ArtifactLocationException>();
        FluentActions.Invoking(() => configuration.ReplacePath(kind, fixedPath, custom)).Should().Throw<ArtifactLocationException>();
        FluentActions.Invoking(() => configuration.Add(kind, fixedPath.ToUpperInvariant())).Should().Throw<ArtifactLocationException>();
        store.Writes.Should().Be(0);
        foreach (var location in initial.Where(item => item.IsDefault)) { configuration.Remove(kind, location.Path); }
        var restarted = new ArtifactDirectoryConfigurationService(new LocalArtifactDirectoryPreferences(store, defaults), new Audit(), probe);
        restarted.ReadLocations(kind, token).Should().ContainSingle().Which.Path.Should().Be(fixedPath);
        restarted.Add(kind, custom);
        var changed = Path.Combine(root, "changed");
        restarted.ReplacePath(kind, custom, changed);
        var id = new string('a', 64);
        restarted.SetMcpServerIncluded(id, true);
        restarted.SetMcpCategoryEnabled(id, McpCapabilityCategory.Resources, false);
        var writes = store.Writes;
        restarted.RestoreDefaults(kind);
        restarted.RestoreDefaults(kind);
        store.Writes.Should().Be(writes + 1);
        var saved = preferences.Load();
        saved.SkillDirectories.Should().Equal(new[] { fixedPath, changed }.Concat(defaults.SkillDirectories.Skip(1)));
        saved.UseDefaultDirectories.Should().BeFalse();
        saved.InstructionDirectories.Should().Equal(defaults.InstructionDirectories);
        saved.IncludedMcpServerIds.Should().Equal(id);
        saved.McpCapabilities.IsEnabled(id, McpCapabilityKind.Resource, "data://test").Should().BeFalse();
        store.Text.Should().Contain("\"Version\":4");
    }

    [Fact]
    public void Restart_remembers_only_checked_defaults_without_registering_them_or_recording_paths()
    {
        var root = Path.GetFullPath("marker-private-root");
        const ArtifactSourceKind kind = ArtifactSourceKind.Skill;
        var probe = new TestLocationProbe(root);
        var defaults = probe.Defaults;
        var store = new Store();
        ArtifactDirectoryConfigurationService Restart() =>
            new(new LocalArtifactDirectoryPreferences(store, defaults), new Audit(), probe);
        var token = TestContext.Current.CancellationToken;
        var observed = defaults.SkillDirectories[1];
        var unseen = defaults.SkillDirectories[2];
        probe.Errors[unseen] = new DirectoryNotFoundException();
        var service = Restart();
        service.ReadLocations(kind, token).Should().OnlyContain(location => location.Problem == null);
        store.Writes.Should().Be(0, "a check never changes registration");
        store.Markers.Should().NotBeNullOrEmpty().And.NotContain(root);
        var recorded = store.Markers;
        probe.Errors[observed] = new DirectoryNotFoundException();
        probe.Errors[probe.FixedPath(kind)] = new DirectoryNotFoundException();
        service = Restart();
        var missing = service.ReadLocations(kind, token);
        missing.Where(location => location.Problem != null).Select(location => location.Path)
            .Should().Equal(probe.FixedPath(kind), observed);
        store.Markers.Should().Be(recorded);
        service.Remove(kind, observed);
        Restart().ReadLocations(kind, token).Select(location => location.Path).Should().NotContain(observed);
        probe.Errors.Clear();
        service.RestoreDefaults(kind);
        Restart().ReadLocations(kind, token).Should().OnlyContain(location => location.Problem == null);
        store.Markers.Should().NotBe(recorded);
    }

    [Fact]
    public void Location_checks_explain_each_problem_and_full_lists_refuse_more_paths()
    {
        var root = Path.GetFullPath("location-checks");
        var probe = new TestLocationProbe(root);
        var store = new Store();
        var service = new ArtifactDirectoryConfigurationService(new LocalArtifactDirectoryPreferences(store, probe.Defaults), new Audit(), probe);
        var token = TestContext.Current.CancellationToken;
        const ArtifactSourceKind kind = ArtifactSourceKind.Skill;
        FluentActions.Invoking(() => new ArtifactDirectoryConfigurationService(new LocalArtifactDirectoryPreferences(new Store(), probe.Defaults), new Audit())
            .ReadLocations(kind, token)).Should().Throw<ArtifactLocationException>().WithMessage("*can't check locations*");
        var missing = Path.Combine(root, "missing");
        probe.Errors[missing] = new DirectoryNotFoundException();
        FluentActions.Invoking(() => service.ValidateLocation(kind, missing, token))
            .Should().Throw<ArtifactLocationException>().WithMessage("*Enter the path of an existing folder*");
        FluentActions.Invoking(() => service.ValidateLocation(kind, Path.Combine(root, new string('a', 1100)), token))
            .Should().Throw<ArtifactLocationException>().WithMessage("*up to 1,024 characters*");
        FluentActions.Invoking(() => service.ValidateLocation(kind, "relative", token))
            .Should().Throw<ArtifactLocationException>().WithMessage("*local folder*");
        var observed = store.Markers;
        service.ValidateLocation(kind, probe.Defaults.SkillDirectories[1], token);
        store.Markers.Should().NotBe(observed, "a checked default is remembered only as warning evidence");

        var blocked = Path.Combine(root, "blocked");
        service.Add(kind, blocked);
        probe.Errors[blocked] = new ArtifactLocationException("Kora can't use this location.");
        service.ReadLocations(kind, token).Single(item => string.Equals(item.Path, blocked, StringComparison.Ordinal)).Problem
            .Should().Be("Kora can’t load items from this folder. Kora can't use this location.");
        var crowded = Path.Combine(root, "crowded.json");
        service.Add(ArtifactSourceKind.McpServerConfiguration, crowded);
        probe.Contents[crowded] = "{\"servers\":{" + string.Join(',', Enumerable.Range(0, 129).Select(index => $"\"s{index}\":{{\"command\":\"s.exe\"}}")) + "}}";
        service.ReadLocations(ArtifactSourceKind.McpServerConfiguration, token).Single(item => string.Equals(item.Path, crowded, StringComparison.Ordinal)).Problem
            .Should().Contain("more than 128 servers");

        void Fill(ArtifactSourceKind target, string extension)
        {
            for (var index = 0; ; index++)
            {
                if (index > ArtifactDirectorySettings.MaximumConfiguredDirectoriesPerKind)
                { throw new InvalidOperationException("The list never became full."); }
                try { service.Add(target, Path.Combine(root, $"{target}{index}{extension}")); }
                catch (ArtifactLocationException exception) when (exception.Message.StartsWith("The list is full", StringComparison.Ordinal)) { return; }
            }
        }
        Fill(ArtifactSourceKind.McpServerConfiguration, ".json");
        service.Load().McpConfigurationFiles.Should().HaveCount(ArtifactDirectorySettings.MaximumPathsPerKind);
        foreach (var path in probe.Defaults.SkillDirectories.Skip(1)) { service.Remove(kind, path); }
        Fill(kind, "");
        service.Load().SkillDirectories.Should().HaveCount(ArtifactDirectorySettings.MaximumConfiguredDirectoriesPerKind);
        FluentActions.Invoking(() => service.RestoreDefaults(kind))
            .Should().Throw<ArtifactLocationException>().WithMessage("There isn't room*");
    }

    [Fact]
    public void Malformed_default_history_does_not_rewrite_registrations_or_invent_an_observation()
    {
        var probe = new TestLocationProbe(Path.GetFullPath("marker-root"));
        var store = new Store { Markers = "malformed" };
        void Check() => new ArtifactDirectoryConfigurationService(
            new LocalArtifactDirectoryPreferences(store, probe.Defaults), new Audit(), probe)
            .ReadLocations(ArtifactSourceKind.Instruction, TestContext.Current.CancellationToken);
        FluentActions.Invoking(Check).Should().Throw<InvalidDataException>();
        store.Markers = string.Join('\n', new string('a', 64), new string('a', 64));
        FluentActions.Invoking(Check).Should().Throw<InvalidDataException>();
        store.Writes.Should().Be(0);
    }

    [Fact]
    public void Version_two_additions_are_preserved_and_migrated_only_on_an_explicit_write()
    {
        var root = Path.GetFullPath(Path.Combine("preferences", "migration"));
        var defaults = ArtifactDirectorySettings.DefaultDirectories(root, Path.Combine(root, "editor"), Path.Combine(root, "user"));
        var additions = Enumerable.Range(0, ArtifactDirectorySettings.MaximumPathsPerKind)
            .Select(index => Path.Combine(root, "custom-" + index)).ToArray();
        var store = new Store
        {
            Text = System.Text.Json.JsonSerializer.Serialize(new
            {
                Version = 2,
                Skills = additions,
                Instructions = additions,
                Prompts = additions,
                Agents = additions,
                McpConfigurationFiles = new[] { Path.Combine(root, "mcp.json") },
                IncludedMcpServerIds = new[] { new string('a', 64) },
            }),
        };
        var preferences = new LocalArtifactDirectoryPreferences(store, defaults);
        var migrated = preferences.Load();
        store.Writes.Should().Be(0);
        migrated.SkillDirectories.Should().Equal(defaults.SkillDirectories.Concat(additions));
        migrated.InstructionDirectories.Should().Equal(defaults.InstructionDirectories.Concat(additions));
        migrated.PromptDirectories.Should().Equal(defaults.PromptDirectories.Concat(additions));
        migrated.AgentDirectories.Should().Equal(defaults.AgentDirectories.Concat(additions));
        preferences.Save(migrated);
        var restarted = new LocalArtifactDirectoryPreferences(store, defaults).Load();
        restarted.SkillDirectories.Should().Equal(migrated.SkillDirectories);
        restarted.McpConfigurationFiles.Should().Equal(Path.Combine(root, "mcp.json"));
        restarted.IncludedMcpServerIds.Should().Equal(new string('a', 64));
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"UseDefaultDirectories\":null")]
    [InlineData(",\"UseDefaultDirectories\":\"false\"")]
    [InlineData(",\"UseDefaultDirectories\":false,\"UseDefaultDirectories\":false")]
    public void Version_three_requires_one_explicit_boolean_default_policy(string policy)
    {
        Invalid("{\"Version\":3,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[]" + policy + "}");
    }

    [Fact]
    public void Complete_lists_roundtrip_at_their_bound_and_reject_overflow()
    {
        var root = Path.GetFullPath("preferences");
        var paths = Enumerable.Range(0, ArtifactDirectorySettings.MaximumConfiguredDirectoriesPerKind)
            .Select(index => Path.Combine(root, "custom-" + index)).ToArray();
        var store = new Store();
        var preferences = new LocalArtifactDirectoryPreferences(store);
        preferences.Save(new(paths, paths, paths, paths, [], [], false));
        preferences.Load().AgentDirectories.Should().Equal(paths);
        store.Text = store.Text!.Replace("\"Skills\":[", "\"Skills\":[\"extra\",", StringComparison.Ordinal);
        ((Action)(() => preferences.Load())).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Settings_roundtrip_normalized_absolute_directories_for_every_artifact_kind()
    {
        var store = new Store();
        var preferences = new LocalArtifactDirectoryPreferences(store);
        var root = Path.Combine(Path.GetTempPath(), "Kora", Guid.NewGuid().ToString("N"));
        var settings = new ArtifactDirectorySettings(
            [Path.Combine(root, "skills") + Path.DirectorySeparatorChar],
            [Path.Combine(root, "instructions")],
            [Path.Combine(root, "prompts")],
            [Path.Combine(root, "agents")],
            [Path.Combine(root, "mcp.json")],
            [new string('a', 64)]);

        preferences.Save(settings);

        var loaded = preferences.Load();
        loaded.SkillDirectories.Should().Equal(Path.Combine(root, "skills"));
        loaded.InstructionDirectories.Should().Equal(Path.Combine(root, "instructions"));
        loaded.PromptDirectories.Should().Equal(Path.Combine(root, "prompts"));
        loaded.AgentDirectories.Should().Equal(Path.Combine(root, "agents"));
        loaded.McpConfigurationFiles.Should().Equal(Path.Combine(root, "mcp.json"));
        loaded.IncludedMcpServerIds.Should().Equal(new string('a', 64));
        store.Writes.Should().Be(1);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Version\":1,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[]}")]
    [InlineData("{\"Version\":2,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[],\"Unknown\":[]}")]
    [InlineData("{\"Version\":2,\"Skills\":null,\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[]}")]
    [InlineData("{\"Version\":2,\"Skills\":[\"relative\"],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[]}")]
    public void Malformed_or_unknown_saved_values_fail_closed(string text)
    {
        var preferences = new LocalArtifactDirectoryPreferences(new Store { Text = text });

        ((Action)(() => preferences.Load())).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("false")]
    [InlineData("0")]
    [InlineData("\"invalid\"")]
    public void Non_object_roots_are_rejected_without_writing_preferences(string text)
    {
        var store = new Store { Text = text };
        var preferences = new LocalArtifactDirectoryPreferences(store);

        ((Action)(() => preferences.Load())).Should().Throw<InvalidDataException>()
            .WithMessage("The artifact directory preference version is missing.");
        store.Text.Should().Be(text);
        store.Writes.Should().Be(0);
    }

    [Fact]
    public void Relative_and_duplicate_directories_are_rejected_before_write()
    {
        var store = new Store();
        var preferences = new LocalArtifactDirectoryPreferences(store);
        var root = Path.Combine(Path.GetTempPath(), "Kora", Guid.NewGuid().ToString("N"));

        ((Action)(() => preferences.Save(new(["relative"], [], [], [], [], []))))
            .Should().Throw<ArgumentException>();
        ((Action)(() => preferences.Save(new([root, root.ToUpperInvariant()], [], [], [], [], []))))
            .Should().Throw<ArgumentException>();
        ((Action)(() => preferences.Save(new([], [], [], [], ["relative.json"], []))))
            .Should().Throw<ArgumentException>();
        store.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"Version\":\"two\",\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[]}")]
    [InlineData("{\"Version\":2,\"Skills\":[1],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[]}")]
    [InlineData("{\"Version\":2,\"Skills\":[],\"Instructions\":{},\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[]}")]
    [InlineData("{\"Version\":2,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[1],\"IncludedMcpServerIds\":[]}")]
    [InlineData("{\"Version\":2,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":{},\"IncludedMcpServerIds\":[]}")]
    [InlineData("{\"Version\":2,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[1]}")]
    [InlineData("{\"Version\":2,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":{}}")]
    public void Invalid_json_shapes_fail_closed(string text)
    {
        var preferences = new LocalArtifactDirectoryPreferences(new Store { Text = text });

        ((Action)(() => preferences.Load())).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Bounded_array_limits_are_enforced_on_read()
    {
        var tooManyPaths = string.Join(',', Enumerable.Repeat("\"C:\\\\source\"", 17));
        var tooManyIds = string.Join(',', Enumerable.Repeat($"\"{new string('a', 64)}\"", 129));

        Invalid($"{{\"Version\":2,\"Skills\":[{tooManyPaths}],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[]}}");
        Invalid($"{{\"Version\":2,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[{tooManyPaths}],\"IncludedMcpServerIds\":[]}}");
        Invalid($"{{\"Version\":2,\"Skills\":[],\"Instructions\":[],\"Prompts\":[],\"Agents\":[],\"McpConfigurationFiles\":[],\"IncludedMcpServerIds\":[{tooManyIds}]}}");
    }

    [Fact]
    public void Null_and_invalid_normalization_inputs_are_rejected()
    {
        var preferences = new LocalArtifactDirectoryPreferences(new Store());
        ((Action)(() => preferences.Save(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => preferences.Save(new([" "], [], [], [], [], [])))).Should().Throw<ArgumentException>();
        ((Action)(() => preferences.Save(new([], [], [], [], [" "], [])))).Should().Throw<ArgumentException>();

        var root = Path.Combine(Path.GetTempPath(), "Kora", Guid.NewGuid().ToString("N"));
        ((Action)(() => preferences.Save(new([root, Path.Combine(root, ".")], [], [], [], [], []))))
            .Should().Throw<InvalidDataException>();
        ((Action)(() => preferences.Save(new([], [], [], [], [root, Path.Combine(root, ".")], []))))
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Oversized_serialized_preferences_are_rejected()
    {
        var root = Path.Combine(Path.GetTempPath(), "Kora", new string('a', 900));
        var paths = Enumerable.Range(0, ArtifactDirectorySettings.MaximumPathsPerKind)
            .Select(index => root + index)
            .ToArray();
        var preferences = new LocalArtifactDirectoryPreferences(new Store());
        var settings = new ArtifactDirectorySettings(paths, paths, paths, paths, paths, []);

        ((Action)(() => preferences.Save(settings))).Should().Throw<InvalidDataException>();
    }

    private static void Invalid(string text) =>
        ((Action)(() => new LocalArtifactDirectoryPreferences(new Store { Text = text }).Load()))
            .Should().Throw<InvalidDataException>();

    private sealed class Audit : Kora.Core.Auditing.ISecurityAuditLog
    {
        public void Write(Kora.Core.Auditing.SecurityAuditEvent auditEvent) { }
    }

    private sealed class Store : IPreferenceStore
    {
        internal string? Text { get; set; }
        internal string? Markers { get; set; }
        internal int Writes { get; private set; }
        public string? ReadText(string fileName) => fileName is "artifact-defaults-seen-v1.txt" ? Markers : Text;
        public string[]? ReadLines(string fileName) => throw new NotSupportedException();
        public void WriteText(string fileName, string contents)
        {
            if (fileName is "artifact-defaults-seen-v1.txt") { Markers = contents; return; }
            Text = contents;
            Writes++;
        }
        public void WriteLines(string fileName, IEnumerable<string> contents) => throw new NotSupportedException();
        public void Delete(string fileName) => throw new NotSupportedException();
    }

    private sealed record Paths(string LocalRoot) : IApplicationDataPaths
    {
        public string RoamingRoot => LocalRoot;
    }
}