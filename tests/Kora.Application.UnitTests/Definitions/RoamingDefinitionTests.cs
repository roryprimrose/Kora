using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Agents;
using Kora.Application.Configuration;
using Kora.Application.UnitTests.Agents;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Agents;
using Kora.Core.Artifacts;

namespace Kora.Application.UnitTests.Definitions;

public sealed class RoamingDefinitionTests
{
    [Theory]
    [InlineData(ArtifactKind.Skill)]
    [InlineData(ArtifactKind.Agent)]
    [InlineData(ArtifactKind.Instruction)]
    [InlineData(ArtifactKind.Prompt)]
    public void FolderItemsAreUsedWhileSwitchedOnAndAChangeOutsideKoraIsReportedOnlyOnThisMachine(ArtifactKind kind)
    {
        var state = new LocalSharedSkillPreferencesTests.Store();
        var use = new ArtifactUsePreferences(state);
        var definition = Definition(kind);
        using var catalogue = new ArtifactCatalogue([definition], use);
        catalogue.Artifacts.Should().ContainSingle("an item that is switched on is used when asked for");
        use.IsChangedOutside(definition.UseControlId!, definition.Digest).Should().BeFalse("a new item has no earlier version");
        use.SetDisabled(definition.UseControlId!, false, definition.Digest);
        use.IsChangedOutside(definition.UseControlId!, definition.Digest).Should().BeFalse();
        use.Reconcile([definition]);
        state.Writes.Should().Be(1, "an unchanged reload must not rewrite the known version");
        var changed = new ArtifactDefinition(definition.Id, kind, definition.Name, definition.Description,
            definition.CommandName, definition.SpokenNames, definition.Source, "2", new string('b', 64), "Changed")
            { UseControlId = definition.UseControlId };
        catalogue.Publish([changed]);
        use.Reconcile([changed]);
        catalogue.Artifacts.Should().ContainSingle().Which.Digest.Should().Be(changed.Digest);
        use.IsChangedOutside(definition.UseControlId!, changed.Digest).Should().BeTrue();
        new ArtifactUsePreferences(state).IsChangedOutside(definition.UseControlId!, changed.Digest).Should().BeTrue();
        new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store())
            .IsChangedOutside(definition.UseControlId!, changed.Digest).Should().BeFalse("another machine has no known version");
        use.SetDisabled(definition.UseControlId!, true);
        catalogue.Artifacts.Should().BeEmpty();
        use.IsChangedOutside(definition.UseControlId!, changed.Digest).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeletionForgetsTheKnownVersionAndAnUncertainWriteStopsAllUse(bool deleted)
    {
        var state = new LocalSharedSkillPreferencesTests.Store();
        var use = new ArtifactUsePreferences(state);
        var definition = Definition(ArtifactKind.Skill);
        use.SetDisabled(definition.UseControlId!, false, definition.Digest);
        if (!deleted) { state.FailWrite = true; }
        Action reconcile = () => use.Reconcile([]);
        if (deleted) { reconcile(); }
        else
        {
            reconcile.Should().Throw<IOException>();
            use.IsDisabled("unrelated").Should().BeTrue();
        }
        use.IsChangedOutside(definition.UseControlId!, new string('b', 64)).Should().BeFalse();
    }

    [Fact]
    public void VersionOneExclusionsMigrateWithoutInventingKnownVersionsAndTurningOffForgetsTheVersion()
    {
        var state = new LocalSharedSkillPreferencesTests.Store { Text = "{\"Version\":1,\"Disabled\":[\"bundled.other\"]}" };
        var use = new ArtifactUsePreferences(state);
        var definition = Definition(ArtifactKind.Agent);
        var other = new string('b', 64);
        use.IsDisabled("bundled.other").Should().BeTrue();
        use.IsChangedOutside(definition.UseControlId!, other).Should().BeFalse();
        use.SetDisabled(definition.UseControlId!, false, definition.Digest);
        use.SetDisabled(definition.UseControlId!, true);
        use.SetDisabled(definition.UseControlId!, false);
        use.IsChangedOutside(definition.UseControlId!, other).Should().BeFalse();
        using var saved = JsonDocument.Parse(state.Text!);
        saved.RootElement.GetProperty("Version").GetInt32().Should().Be(2);
        use.IsDisabled("bundled.other").Should().BeTrue();
        ((Action)(() => use.IsChangedOutside("bad/id", definition.Digest))).Should().Throw<ArgumentException>();
        ((Action)(() => use.IsChangedOutside("valid", "bad"))).Should().Throw<ArgumentException>();
        ((Action)(() => use.SetDisabled("valid", false, "bad"))).Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("{\"Version\":2,\"Disabled\":[],\"Reviewed\":[]}")]
    [InlineData("{\"Version\":3,\"Disabled\":[]}")]
    [InlineData("{\"Version\":2,\"Disabled\":[],\"Reviewed\":{\"file.test\":false}}")]
    [InlineData("{\"Version\":2,\"Disabled\":[],\"Reviewed\":{\"file.test\":\"bad\"}}")]
    [InlineData("{\"Version\":2,\"Disabled\":[],\"Reviewed\":{\"bad/id\":\"DIGEST\"}}")]
    [InlineData("{\"Version\":2,\"Disabled\":[],\"Reviewed\":{\"file.test\":\"DIGEST\",\"file.test\":\"DIGEST\"}}")]
    [InlineData("{\"Version\":2,\"Disabled\":[\"file.test\"],\"Reviewed\":{\"file.test\":\"DIGEST\"}}")]
    public void CorruptRevisionApprovalsFailClosedWithoutRewritingState(string text)
    {
        var state = new LocalSharedSkillPreferencesTests.Store
        { Text = text.Replace("DIGEST", new string('a', 64), StringComparison.Ordinal) };
        ((Action)(() => _ = new ArtifactUsePreferences(state))).Should().Throw<InvalidDataException>();
        state.Writes.Should().Be(0);
    }

    [Fact]
    public void RecoveryDuringCatalogueInvalidationCannotReviveAPendingOwnedSourceReview()
    {
        var fixture = new AgentInstructionReferenceResolverTests.Fixture();
        var source = fixture.Store.Value!;
        AgentInstructionReferenceReview? observed = null;
        fixture.Catalogue.Changed += (_, _) =>
        {
            if (!fixture.Catalogue.IsReloadUnavailable) { return; }
            observed!.IsCurrent().Should().BeFalse();
            fixture.Catalogue.Publish(fixture.Catalogue.SourceCandidates);
            observed.IsCurrent().Should().BeFalse();
        };
        var profile = BoundedAgentProfile.Parse(ArtifactFileDocument.Parse(ArtifactFileDocument.Encode($"""
            ---
            name: role
            description: Role
            kora-agent-format: 2
            runtime: local
            input: text
            output: text
            references: {source.Document.Definition.Id}
            tools: none
            maximum-calls: 0
            maximum-rounds: 1
            maximum-input-bytes: 32768
            maximum-output-bytes: 4096
            deadline-ms: 15000
            ---
            Role guidance.
            """, false), ArtifactKind.Agent, "selected-user-source", "role"));
        using var review = fixture.Resolver.Review(profile, () => fixture.Revocations++);
        observed = review;

        fixture.Catalogue.ReportReloadFailure(new IOException("Synthetic transient reload failure"));

        fixture.Catalogue.IsReloadUnavailable.Should().BeFalse();
        review.IsCurrent().Should().BeFalse();
        review.Bundle.Should().BeNull();
        fixture.Revocations.Should().Be(1);
        fixture.Store.Reads.Should().Be(0, "recovering catalogue metadata is not consent to read the referenced source");
        fixture.Revisions.IsEnabled(source).Should().BeTrue();
    }

    private static ArtifactDefinition Definition(ArtifactKind kind) =>
        new("disk.example", kind, "Example", "Test", "example", ["example"], "user-profile", "1",
            new string('a', 64), "Original") { UseControlId = "file.example" };
}
