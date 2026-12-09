using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Artifacts;
using Kora.Core.Customizations;

namespace Kora.Application.UnitTests.Definitions;

public sealed class CustomizationTests
{
    private static readonly string[] InventoryProperties = ["FixedPhrases", "DiscoveryPhrases"];

    [Theory]
    [InlineData("Discard")]
    [InlineData("Cancel")]
    [InlineData("Save my changes")]
    [InlineData("Discard my changes")]
    [InlineData("Continue")]
    [InlineData("Confirm save")]
    [InlineData("Rename")]
    [InlineData("Finish rename")]
    [InlineData("Update from saved file")]
    [InlineData("Read exact shared skill")]
    [InlineData("Show selected HTTPS entry")]
    [InlineData("Keep draft")]
    [InlineData("Rebase complete draft")]
    [InlineData("Discard and reload")]
    [InlineData("Interpret editor intent")]
    [InlineData("Send for local authoring")]
    [InlineData("Use proposed draft")]
    public void Item_choice_grammar_preserves_the_displayed_label_and_requires_an_exact_phrase(string choice)
    {
        var command = CustomizationCommand.Parse("Nova, " + choice.ToLowerInvariant(), "Nova");
        command!.Operation.Should().Be("HostedDecision");
        command.Text.Should().Be(choice);
        command.HasActivation.Should().BeTrue();
        CustomizationCommand.Parse("Nova, " + choice + " please", "Nova").Should().BeNull();
    }

    [Theory]
    [InlineData("Continue deletion")]
    [InlineData("Delete exact owned file")]
    [InlineData("Continue to separate save confirmation")]
    [InlineData("Save disabled and excluded")]
    [InlineData("save this MCP server")]
    [InlineData("Save new skill")]
    [InlineData("Save")]
    [InlineData("Register and enable exact original")]
    [InlineData("Withdraw and clear")]
    [InlineData("register this instruction original")]
    [InlineData("withdraw this instruction registration")]
    [InlineData("save this instruction original")]
    [InlineData("Cancel customization review")]
    public void Spoken_write_choices_are_exact_and_do_not_collide_with_the_current_fixed_inventory(string choice)
    {
        CustomizationCommand.Parse("Nova, " + choice, "Nova")!.HasActivation.Should().BeTrue();
        CustomizationCommand.Parse(choice, "Nova")!.HasActivation.Should().BeFalse();
        CustomizationCommand.Parse(choice + " now", "Nova").Should().BeNull();
        var phrases = typeof(Kora.Core.Commands.SessionCommand).Assembly.GetTypes()
            .Concat(typeof(CustomizationCommand).Assembly.GetTypes())
            .Where(type => type != typeof(CustomizationCommand))
            .SelectMany(type => InventoryProperties.Select(name =>
                type.GetProperty(name, System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!).ToArray();
        phrases.Should().NotContain(phrase => string.Equals(phrase, choice, StringComparison.OrdinalIgnoreCase));
        CustomizationCommand.FixedPhrases.Concat(CustomizationCommand.DecisionPhrases)
            .Should().Contain(phrase => string.Equals(phrase, choice, StringComparison.OrdinalIgnoreCase));
        Kora.Application.KnowledgeSources.KnowledgeSourceManageCommand.Parse("Nova, " + choice, "Nova").Should().BeNull();
        Kora.Application.Skills.SkillReviewCommand.Parse("Nova, " + choice, "Nova").Should().BeNull();
        foreach (var phrase in Kora.Application.KnowledgeSources.KnowledgeSourceManageCommand.DiscoveryPhrases
            .Concat(Kora.Application.Skills.SkillReviewCommand.FixedPhrases)
            .Concat(Kora.Application.Skills.SkillReviewCommand.DiscoveryPhrases))
        {
            CustomizationCommand.Parse("Nova, " + phrase, "Nova").Should().BeNull();
        }
        foreach (var phrase in new[] { "session retention policy review archive 7 delete 30",
            "session retention policy review default", "session retention policy confirm", "session retention policy cancel" })
        {
            Kora.Core.Commands.SessionCommand.Parse(phrase, "Nova").Should().NotBeNull();
            CustomizationCommand.Parse("Nova, " + phrase, "Nova").Should().BeNull();
        }
        Kora.Application.Skills.NamedSkillCommand.FixedPhrases.Should().OnlyContain(phrase =>
            !string.Equals(phrase, choice, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Exposed_customization_commands_and_contextual_choices_preserve_their_distinct_parse_outcomes()
    {
        foreach (var phrase in CustomizationCommand.FixedPhrases)
        {
            var command = CustomizationCommand.Parse("Nova, " + phrase, "Nova")!;
            command.Operation.Should().NotBe("HostedDecision", phrase);
            command.HasActivation.Should().Be(!string.Equals(command.Operation, "List", StringComparison.Ordinal), phrase);
            command.IsCurrent().Should().BeFalse(phrase);
        }
        foreach (var phrase in CustomizationCommand.DecisionPhrases)
        {
            var command = CustomizationCommand.Parse("Nova, " + phrase.ToUpperInvariant(), "Nova")!;
            command.Operation.Should().Be("HostedDecision", phrase);
            command.Text.Should().Be(phrase);
            command.IsCurrent().Should().BeFalse();
        }
    }

    [Fact]
    public void Editor_candidates_have_one_way_retirement_and_reference_detection_is_conservative()
    {
        var live = true;
        var context = new CustomizationVoiceContext(CustomizationKind.Instruction, CustomizationScope.Kora,
            "example", "example.instructions.md", false, false);
        var target = new CustomizationVoiceTarget(context, () => live);
        target.Context.Should().BeSameAs(context);
        target.IsCurrent.Should().BeTrue();
        live = false;
        target.IsCurrent.Should().BeFalse();
        live = true;
        target.Retire();
        target.Retire();
        target.IsCurrent.Should().BeFalse();
        foreach (var phrase in new[] { "this editor", "this artifact", "this instruction", "this skill", "this agent", "this MCP server", "this prompt" })
        { CustomizationCommand.ReferencesEditor("Please discuss " + phrase.ToUpperInvariant()).Should().BeTrue(); }
        CustomizationCommand.ReferencesEditor("an unrelated request").Should().BeFalse();
    }

    [Theory]
    [InlineData("{\"intent\":\"edit\"}", CustomizationVoiceIntent.Edit)]
    [InlineData("{\"intent\":\"discuss\"}", CustomizationVoiceIntent.Discuss)]
    [InlineData("{\"intent\":\"clarify\"}", CustomizationVoiceIntent.Clarify)]
    public void Voice_interpretation_has_only_three_bounded_outcomes(string json, CustomizationVoiceIntent expected) =>
        CustomizationAuthoringService.ParseVoiceIntent(json).Should().Be(expected);

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"intent\":\"edit\",\"path\":\"elsewhere\"}")]
    [InlineData("{\"intent\":\"edit\",\"intent\":\"edit\"}")]
    [InlineData("{\"unknown\":\"edit\"}")]
    [InlineData("{\"intent\":true}")]
    [InlineData("{\"intent\":\"save\"}")]
    [InlineData("{\"intent\":null}")]
    public void Invalid_or_authority_widening_voice_proposals_are_not_routing(string json) =>
        ((Action)(() => CustomizationAuthoringService.ParseVoiceIntent(json))).Should().Throw<InvalidDataException>();

    [Theory]
    [InlineData("Show skills", "List", CustomizationKind.Skill, null)]
    [InlineData("Show me example instruction", "Select", CustomizationKind.Instruction, "example")]
    [InlineData("Kora, Edit example skill", "Select", CustomizationKind.Skill, "example")]
    [InlineData("Disable example agent", "Disable", CustomizationKind.Agent, "example")]
    [InlineData("Enable example MCP server", "Enable", CustomizationKind.McpServer, "example")]
    [InlineData("Add an instruction named example", "Create", CustomizationKind.Instruction, "example")]
    [InlineData("Add a skill", "Create", CustomizationKind.Skill, null)]
    [InlineData("customizations", "List", null, null)]
    [InlineData("show customizations", "List", null, null)]
    [InlineData("open customizations", "List", null, null)]
    [InlineData("show my agents", "List", CustomizationKind.Agent, null)]
    [InlineData("Add a skill that explains logs", "Create", CustomizationKind.Skill, null)]
    [InlineData("create kora adaptation adapted", "Adapt", CustomizationKind.Skill, "adapted")]
    [InlineData("Kora, save skill adaptation", "SaveAdaptation", CustomizationKind.Skill, null)]
    [InlineData("delete selected owned definition", "Delete", null, null)]
    [InlineData("Kora, delete selected owned definition", "Delete", null, null)]
    [InlineData("Kora, register this instruction original", "RegisterInstructionOriginal", CustomizationKind.Instruction, null)]
    [InlineData("withdraw this instruction registration", "WithdrawInstructionOriginal", CustomizationKind.Instruction, null)]
    [InlineData("save this instruction original", "SaveInstructionOriginal", CustomizationKind.Instruction, null)]
    [InlineData("Kora, save this MCP server", "SaveMcpServer", CustomizationKind.McpServer, null)]
    [InlineData("save this MCP server", "SaveMcpServer", CustomizationKind.McpServer, null)]
    public void Whole_original_commands_select_the_shared_management_operation(string input, string operation, CustomizationKind? kind, string? name)
    {
        var command = CustomizationCommand.Parse(input, "Kora")!;
        command.Should().NotBeNull();
        command.IsCurrent().Should().BeFalse("parsing definition-like text cannot confer host command authority");
        command.Operation.Should().Be(operation); command.Kind.Should().Be(kind); command.Name.Should().Be(name);
    }

    [Theory]
    [InlineData("Please show skills and delete them")]
    [InlineData("Edit example")]
    [InlineData("arbitrary artifact body")]
    [InlineData("Kora, yes")]
    public void Unmatched_text_is_not_a_management_command(string input) =>
        CustomizationCommand.Parse(input, "Kora").Should().BeNull();

    [Theory]
    [InlineData("overview")]
    [InlineData("changed")]
    [InlineData("missing")]
    [InlineData("foreign")]
    [InlineData("blank")]
    [InlineData("verbatim")]
    public void Instruction_overview_never_voices_source_or_accepts_changed_discussion_files(string state)
    {
        var source = new CustomizationSource("file.example", CustomizationKind.Instruction, CustomizationScope.User,
            "example", "source", "example.instructions.md");
        var file = new CustomizationFile(source.PrimaryFile,
            ArtifactFileDocument.Encode(CustomizationLayout.Template(CustomizationKind.Instruction, "example")
                + "\nPRIVATE EXACT INSTRUCTION.\n", true));
        var files = new[] { file };
        var result = new CustomizationAuthoringResult(state is "blank" ? " " : state is "verbatim"
            ? "PRIVATE EXACT INSTRUCTION." : "Guidance for responding to requests.",
            state is "missing" ? [] : [state is "changed" ? file.WithText(file.Text + "\nEdit.")
                : state is "foreign" ? new CustomizationFile("other.instructions.md", file.CopyBytes()) : file]);
        var action = () => CustomizationAuthoringService.RequireInstructionOverview(source, files, result);
        if (state is "overview") { action().Should().Be(result.Explanation); }
        else { action.Should().Throw<InvalidDataException>(); }
    }

    [Fact]
    public void Use_disable_survives_recreation_and_is_independent_for_each_source()
    {
        var state = new LocalSharedSkillPreferencesTests.Store();
        var first = new ArtifactUsePreferences(state);
        first.SetDisabled("bundled.example", true);
        var reloaded = new ArtifactUsePreferences(state);
        reloaded.IsDisabled("bundled.example").Should().BeTrue();
        reloaded.IsDisabled("other.example").Should().BeFalse();
        reloaded.SetDisabled("bundled.example", false);
        new ArtifactUsePreferences(state).IsDisabled("bundled.example").Should().BeFalse();
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("{\"Version\":2,\"Disabled\":[]}")]
    [InlineData("{\"Version\":1,\"Disabled\":[],\"Disabled\":[]}")]
    [InlineData("{\"Version\":1,\"Disabled\":[\"a\",\"a\"]}")]
    [InlineData("{\"Version\":1,\"Disabled\":[\"../x\"]}")]
    [InlineData("{\"Version\":1,\"Disabled\":[false]}")]
    [InlineData("{\"Version\":1,\"Disabled\":null}")]
    [InlineData("{\"Version\":\"one\",\"Disabled\":[]}")]
    [InlineData("{\"Version\":1.5,\"Disabled\":[]}")]
    public void Malformed_control_state_fails_closed(string text) =>
        ((Action)(() => _ = new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store { Text = text })))
            .Should().Throw<InvalidDataException>();

    [Fact]
    public void Unconfirmed_persistence_and_missing_observed_state_close_all_use()
    {
        var state = new LocalSharedSkillPreferencesTests.Store();
        var use = new ArtifactUsePreferences(state);
        use.SetDisabled("example", true);
        state.Text = null;
        ((Action)(() => use.SetDisabled("example", false))).Should().Throw<InvalidDataException>();
        use.IsDisabled("unrelated").Should().BeTrue();
        ((Action)(() => use.SetDisabled("example", false))).Should().Throw<InvalidOperationException>();
        var failed = new LocalSharedSkillPreferencesTests.Store { FailWrite = true };
        var unconfirmed = new ArtifactUsePreferences(failed);
        ((Action)(() => unconfirmed.SetDisabled("example", false))).Should().Throw<IOException>();
        unconfirmed.IsDisabled("unrelated").Should().BeTrue();
    }

    [Theory]
    [InlineData("entries")]
    [InlineData("bytes")]
    [InlineData("readback")]
    public void Use_control_bounds_and_unconfirmed_readback_fail_closed(string failure)
    {
        var ids = Enumerable.Range(0, failure is "entries" ? 1024 : failure is "bytes" ? 1000 : 0)
            .Select(index => failure is "bytes"
                ? index.ToString(System.Globalization.CultureInfo.InvariantCulture).PadRight(128, 'a')
                : index.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var state = new LocalSharedSkillPreferencesTests.Store { Text = JsonSerializer.Serialize(new { Version = 1, Disabled = ids }) };
        var use = new ArtifactUsePreferences(state);
        if (failure is "readback") { state.AfterWrite = () => state.Text = null; }
        Action write = () => use.SetDisabled(failure is "bytes" ? new string('n', 128) : "new", true);
        write.Should().Throw<Exception>();
        use.IsDisabled("unrelated").Should().BeTrue();
    }

    [Fact]
    public void Actual_local_use_control_store_reloads_independent_exclusions()
    {
        var root = Path.Combine(Path.GetTempPath(), "Kora-customization-use", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new Paths(root);
            var use = new ArtifactUsePreferences(paths);
            use.SetDisabled("example", true);
            new ArtifactUsePreferences(paths).IsDisabled("example").Should().BeTrue();
        }
        finally { if (Directory.Exists(root)) { Directory.Delete(root, recursive: true); } }
    }

    [Fact]
    public void Fatal_store_failures_are_not_reinterpreted_as_success_or_swallowed()
    {
#pragma warning disable CA2201, MA0012 // Synthetic fatal-boundary regression; no memory pressure is induced.
        var state = new LocalSharedSkillPreferencesTests.Store { AfterWrite = () => throw new OutOfMemoryException("Synthetic fatal failure") };
#pragma warning restore CA2201, MA0012
        var use = new ArtifactUsePreferences(state);
        ((Action)(() => use.SetDisabled("example", true))).Should().Throw<OutOfMemoryException>();
    }

    [Fact]
    public void Unexpected_store_failures_close_all_use_before_propagating()
    {
        var state = new LocalSharedSkillPreferencesTests.Store { AfterWrite = () => throw new ArgumentException("Unexpected storage failure") };
        var use = new ArtifactUsePreferences(state);
        var notifications = 0;
        use.Changed += (_, _) => notifications++;
        ((Action)(() => use.SetDisabled("example", true))).Should().Throw<ArgumentException>();
        use.IsDisabled("unrelated").Should().BeTrue();
        notifications.Should().Be(1, "runtime consumers must retire pending use when persistence is uncertain");
    }
    [Fact]
    public void Model_proposals_preserve_bom_and_validate_the_complete_bounded_file_set()
    {
        var source = new CustomizationSource("test", CustomizationKind.Instruction, CustomizationScope.Kora, "example", "source", "example.instructions.md");
        var original = new CustomizationFile(source.PrimaryFile, ArtifactFileDocument.Encode(CustomizationLayout.Template(source.Kind, source.Name), true));
        var answer = JsonSerializer.Serialize(new { explanation = "Updated guidance", files = new[] { new { name = source.PrimaryFile, text = original.Text + "Change." } } });
        var result = CustomizationAuthoringService.Parse(source, [original], answer);
        result.Explanation.Should().Be("Updated guidance");
        result.Files.Single().HasBom.Should().BeTrue();
        result.Files.Single().Text.Should().EndWith("Change.");
        ((Action)(() => CustomizationAuthoringService.Parse(source, [original], "{}"))).Should().Throw<InvalidDataException>();
        ((Action)(() => CustomizationAuthoringService.Parse(source, [original], "{\"explanation\":\"x\",\"files\":[]}"))).Should().Throw<InvalidDataException>();
        ((Action)(() => CustomizationAuthoringService.Parse(source, [original],
            "{\"explanation\":\"x\",\"files\":[{\"name\":\"..\\\\outside\",\"text\":\"x\"}]}"))).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"explanation\":false,\"files\":[]}")]
    [InlineData("{\"explanation\":\"x\",\"files\":false}")]
    [InlineData("{\"explanation\":\"x\",\"files\":[{\"name\":null,\"text\":\"x\"}]}")]
    [InlineData("{\"explanation\":\"x\",\"files\":[{\"name\":\"SKILL.md\",\"text\":null}]}")]
    public void Invalid_model_proposal_shapes_never_produce_a_partial_file_set(string answer)
    {
        var source = new CustomizationSource("test", CustomizationKind.Skill, CustomizationScope.User, "example", "source", "SKILL.md");
        ((Action)(() => CustomizationAuthoringService.Parse(source, [], answer))).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Model_file_additions_are_supported_but_count_bounded()
    {
        var source = new CustomizationSource("test", CustomizationKind.Skill, CustomizationScope.User, "example", "source", "SKILL.md");
        var primary = new CustomizationFile("SKILL.md", ArtifactFileDocument.Encode(CustomizationLayout.Template(source.Kind, source.Name), false));
        string Answer(int count) => JsonSerializer.Serialize(new { explanation = "x", files = Enumerable.Range(0, count)
            .Select(index => new { name = index == 0 ? "SKILL.md" : index + ".md", text = index == 0 ? primary.Text : "Added" }) });
        CustomizationAuthoringService.Parse(source, [primary], Answer(2)).Files.Count.Should().Be(2);
        ((Action)(() => CustomizationAuthoringService.Parse(source, [primary], Answer(33)))).Should().Throw<InvalidDataException>();
    }

    private sealed record Paths(string LocalRoot) : Kora.Core.Dependencies.IApplicationDataPaths
    { public string RoamingRoot => LocalRoot; }
}
