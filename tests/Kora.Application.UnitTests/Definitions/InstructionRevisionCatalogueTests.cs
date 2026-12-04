using AwesomeAssertions;

using Kora.Application.Definitions;
using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Artifacts;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.Definitions;

public sealed class InstructionRevisionCatalogueTests
{
    private static OwnedInstructionSnapshot Snapshot(bool native = true, string body = "Body", ArtifactKind kind = ArtifactKind.Instruction) =>
        new("example", new string('a', 48), new string('b', 48),
            ArtifactFileDocument.Parse(ArtifactFileDocument.Encode($"---\n{(native ? "kora-format: 1\n" : "")}name: example\ndescription: Test\n---\n{body}", false),
                kind, "kora-profile", "example"));
    private static ArtifactDefinition Candidate(OwnedInstructionSnapshot snapshot) =>
        snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision };

    [Theory]
    [InlineData(ArtifactKind.Instruction)]
    [InlineData(ArtifactKind.Prompt)]
    public void ObservedRevisionsAreUsableAndAHoldLastsOnlyUntilTheRevisionChanges(ArtifactKind kind)
    {
        var store = new LocalSharedSkillPreferencesTests.Store();
        var registry = new InstructionRevisionCatalogue(store, kind);
        var snapshot = Snapshot(kind: kind);
        registry.IsEnabled(snapshot).Should().BeFalse("nothing is observed yet");
        registry.Reconcile([Candidate(snapshot)]).Single().IsUseEnabled.Should().BeTrue();
        registry.IsEnabled(snapshot).Should().BeTrue();
        registry.Hold(snapshot.Name);
        registry.IsEnabled(snapshot).Should().BeFalse();
        registry.Reconcile([Candidate(snapshot)]).Single().IsUseEnabled.Should().BeFalse("the same revision stays held");
        var changed = Snapshot(body: "Changed", kind: kind);
        registry.Reconcile([Candidate(changed)]).Single().IsUseEnabled.Should().BeTrue("a saved change releases the hold");
        registry.IsEnabled(snapshot).Should().BeFalse("an older revision is not current");
        registry.IsEnabled(changed).Should().BeTrue();
        new InstructionRevisionCatalogue(store, kind).Reconcile([Candidate(changed)]).Single().IsUseEnabled.Should().BeTrue();
        registry.Reconcile([]).Should().BeEmpty();
        registry.IsEnabled(changed).Should().BeFalse("a deleted item is not observed");
        registry.Reconcile([Candidate(changed)]).Single().IsUseEnabled.Should().BeTrue();
        registry.MarkUnavailable();
        registry.IsEnabled(changed).Should().BeFalse();
        registry.Reconcile([Candidate(changed)]).Single().IsUseEnabled.Should().BeTrue("a successful reload recovers the state");
    }

    [Fact]
    public void LegacyRevisionFieldIsReadButOnlyTheObservedDigestIsUsedAndOtherArtifactsPassThrough()
    {
        var digest = new string('a', 64);
        var store = new LocalSharedSkillPreferencesTests.Store { Text = "{\"Version\":1,\"Revisions\":{\"example\":\"" + digest + "\",\"gone\":null}}" };
        var registry = new InstructionRevisionCatalogue(store);
        var legacy = Candidate(Snapshot(native: false)) with { OwnedInstructionRevision = null };
        var bundled = new ArtifactDefinition("bundled.test", ArtifactKind.Prompt, "Bundled", "Test", "test",
            ["test"], "bundled", "1", new string('f', 64), "Body") { IsUseEnabled = false };
        var reconciled = registry.Reconcile([legacy, bundled]);
        reconciled[0].IsUseEnabled.Should().BeTrue();
        reconciled[1].Should().BeSameAs(bundled);
        store.Text.Should().Be("{\"Version\":1,\"Revisions\":{\"example\":null}}");
    }

    [Fact]
    public void IdenticalOwnedNamesHaveSeparateKindStateAndMissingObservedStateFailsClosed()
    {
        var store = new KindStore();
        var instructions = new InstructionRevisionCatalogue(store);
        var prompts = new InstructionRevisionCatalogue(store, ArtifactKind.Prompt);
        var instruction = Snapshot();
        var prompt = Snapshot(kind: ArtifactKind.Prompt);
        var both = prompts.Reconcile(instructions.Reconcile([Candidate(instruction), Candidate(prompt)]));
        both.Should().OnlyContain(item => item.IsUseEnabled);
        var instructionState = store.Text["instruction-revisions.json"];
        prompts.Hold("example");
        prompts.IsEnabled(prompt).Should().BeFalse();
        instructions.IsEnabled(instruction).Should().BeTrue();
        store.Text["instruction-revisions.json"].Should().Be(instructionState);
        ((Action)(() => prompts.IsEnabled(instruction))).Should().Throw<InvalidDataException>();
        ((Action)(() => prompts.CaptureReviewEpoch(instruction))).Should().Throw<InvalidDataException>();
        store.Text.Remove("prompt-revisions.json");
        ((Action)(() => prompts.Reconcile(both))).Should().Throw<InvalidDataException>();
        prompts.IsEnabled(prompt).Should().BeFalse();
    }

    [Theory]
    [InlineData(ArtifactKind.Instruction)]
    [InlineData(ArtifactKind.Prompt)]
    public void AbsentCopyHoldsCannotConsumeSlotsOrHoldAnExistingOriginal(ArtifactKind kind)
    {
        var store = new LocalSharedSkillPreferencesTests.Store();
        var registry = new InstructionRevisionCatalogue(store, kind);
        var original = Snapshot(kind: kind);
        registry.Reconcile([Candidate(original)]);
        var bytes = store.Text;
        for (var index = 0; index < 129; index++) { registry.Hold("new-" + index, existingOnly: true); }
        store.Text.Should().Be(bytes);
        registry.IsEnabled(original).Should().BeTrue();
        registry.Hold(original.Name, existingOnly: true);
        registry.IsEnabled(original).Should().BeFalse();
        registry.Reconcile([Candidate(original)]).Single().IsUseEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("replaced")]
    [InlineData("deleted")]
    [InlineData("retire")]
    [InlineData("hold")]
    [InlineData("unavailable")]
    public void CapturedUseNeedsTheCurrentEpochAndIsRetiredByChangesHoldsOrPrivacy(string change)
    {
        var registry = new InstructionRevisionCatalogue(new LocalSharedSkillPreferencesTests.Store());
        var snapshot = Snapshot();
        var advertised = Candidate(snapshot) with { IsUseEnabled = true };
        registry.Reconcile([advertised]).Single().IsUseEnabled.Should().BeTrue();
        var epoch = registry.CaptureReviewEpoch(snapshot);
        registry.IsCapturedUseAllowed(snapshot, epoch).Should().BeTrue();
        registry.IsCapturedUseAllowed(snapshot, Guid.NewGuid()).Should().BeFalse();
        switch (change)
        {
            case "changed": registry.Reconcile([Candidate(Snapshot(body: "Changed"))]); break;
            case "replaced": registry.Reconcile([Candidate(snapshot with { FileIdentity = new string('c', 48) })]); break;
            case "deleted": registry.Reconcile([]); break;
            case "retire": registry.RetireCapturedUse(); break;
            case "hold": registry.Hold(snapshot.Name); break;
            default: registry.MarkUnavailable(); break;
        }
        registry.IsCapturedUseAllowed(snapshot, epoch).Should().BeFalse();
        registry.Reconcile([advertised]);
        registry.IsCapturedUseAllowed(snapshot, epoch).Should().BeFalse("a retired epoch never comes back");
        ((Action)(() => registry.CaptureReviewEpoch(Snapshot(body: "Never observed")))).Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("hold")]
    [InlineData("unavailable")]
    [InlineData("reload")]
    [InlineData("readback")]
    public void FailedStateWritesDenyCapturedUseUntilASuccessfulReload(string operation)
    {
        var store = new LocalSharedSkillPreferencesTests.Store();
        var registry = new InstructionRevisionCatalogue(store);
        var snapshot = Snapshot();
        registry.Reconcile([Candidate(snapshot)]);
        var epoch = registry.CaptureReviewEpoch(snapshot);
        store.FailWrite = operation is not "readback";
        var saved = store.Text;
        if (operation is "readback") { store.AfterWrite = () => store.Text = "{\"Version\":1,\"Revisions\":{}}"; }
        Action fail = operation switch
        {
            "hold" => () => registry.Hold(snapshot.Name),
            "unavailable" => registry.MarkUnavailable,
            _ => () => registry.Reconcile([Candidate(snapshot)]),
        };
        fail.Should().Throw<IOException>();
        registry.IsEnabled(snapshot).Should().BeFalse();
        registry.IsCapturedUseAllowed(snapshot, epoch).Should().BeFalse();
        store.FailWrite = false;
        store.AfterWrite = null;
        if (operation is "readback") { store.Text = saved; }
        registry.Reconcile([Candidate(snapshot)]).Single().IsUseEnabled.Should().Be(operation is not "hold",
            "a failed hold still holds the unchanged revision");
        registry.IsCapturedUseAllowed(snapshot, epoch).Should().BeFalse();
    }

    [Theory]
    [InlineData("read")]
    [InlineData("malformed")]
    [InlineData("missing")]
    public void PreferenceFailureIsExplicitAndCannotFallBackToMemory(string failure)
    {
        var store = new LocalSharedSkillPreferencesTests.Store();
        var registry = new InstructionRevisionCatalogue(store);
        var snapshot = Snapshot();
        registry.Reconcile([Candidate(snapshot)]);
        var epoch = registry.CaptureReviewEpoch(snapshot);
        if (failure is "read") { store.FailRead = true; }
        if (failure is "malformed") { store.Text = "malformed"; }
        if (failure is "missing") { store.Text = null; }
        ((Action)(() => registry.IsCapturedUseAllowed(snapshot, epoch))).Should().Throw<Exception>();
        registry.IsCapturedUseAllowed(snapshot, epoch).Should().BeFalse();
    }

    [Fact]
    public void CapturedUseRejectsWrongKindAndExternalSource()
    {
        var registry = new InstructionRevisionCatalogue(new LocalSharedSkillPreferencesTests.Store());
        var epoch = Guid.NewGuid();
        ((Action)(() => registry.IsCapturedUseAllowed(Snapshot(kind: ArtifactKind.Prompt), epoch))).Should().Throw<InvalidDataException>();
        var source = ArtifactFileDocument.Parse(Snapshot().Document.CopyBytes(), ArtifactKind.Instruction, "profile-instruction", "example");
        ((Action)(() => registry.IsCapturedUseAllowed(Snapshot() with { Document = source }, epoch))).Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("kind")]
    [InlineData("source")]
    [InlineData("id")]
    [InlineData("name")]
    [InlineData("digest")]
    [InlineData("revision")]
    [InlineData("match")]
    public void CandidateHoldsOnlyTheExactObservedRevision(string difference)
    {
        var registry = new InstructionRevisionCatalogue(new LocalSharedSkillPreferencesTests.Store());
        var snapshot = Snapshot();
        using var catalogue = new ArtifactCatalogue(registry.Reconcile([Candidate(snapshot)]));
        var expected = Candidate(snapshot);
        ArtifactDefinition Variant(string text, string source) =>
            ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(text, false), ArtifactKind.Instruction, source, "example").Definition
                with { OwnedInstructionName = "example", OwnedInstructionRevision = snapshot.Revision };
        var published = difference switch
        {
            "source" => Variant(snapshot.Document.Text, "user-profile"),
            "id" => Variant(snapshot.Document.Text.Replace("name: example", "name: other", StringComparison.Ordinal), "kora-profile"),
            "name" => expected with { OwnedInstructionName = "other" },
            "digest" => Variant(snapshot.Document.Text + " changed", "kora-profile"),
            "revision" => expected with { OwnedInstructionRevision = new string('d', 64) },
            _ => expected,
        };
        catalogue.Publish(registry.Reconcile([published]));
        if (difference is "kind")
        {
            registry.HoldCandidate(Candidate(Snapshot(kind: ArtifactKind.Prompt)), catalogue);
            registry.HoldCandidate(expected with { OwnedInstructionName = null }, catalogue);
        }
        else { registry.HoldCandidate(expected, catalogue); }
        catalogue.Candidates.Single().IsUseEnabled.Should().Be(difference is not "match");
        registry.IsEnabled(snapshot).Should().Be(difference is "kind" or "source" or "id" or "digest");
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{\"Version\":2,\"Revisions\":{}}")]
    [InlineData("{\"Version\":1,\"Extra\":true,\"Revisions\":{}}")]
    [InlineData("{\"Version\":1,\"Version\":1,\"Revisions\":{}}")]
    [InlineData("{\"Version\":1,\"Revisions\":{\"bad\\\\name\":null}}")]
    [InlineData("{\"Version\":1,\"Revisions\":{\"example\":\"bad\"}}")]
    [InlineData("{\"Version\":1,\"Revisions\":{\"example\":true}}")]
    [InlineData("{\"Version\":1,\"Revisions\":[]}")]
    public void CorruptRevisionStateIsRejectedWithoutWriting(string text)
    {
        var store = new LocalSharedSkillPreferencesTests.Store { Text = text };
        var registry = new InstructionRevisionCatalogue(store);
        ((Action)(() => registry.Reconcile([Candidate(Snapshot(native: false))])))
            .Should().Throw<InvalidDataException>();
        store.Writes.Should().Be(0);
    }

    [Fact]
    public void UnavailableStateWithoutSavedStateAndFailedReadbackAreExplicit()
    {
        var store = new LocalSharedSkillPreferencesTests.Store();
        var registry = new InstructionRevisionCatalogue(store);
        registry.MarkUnavailable();
        store.Writes.Should().Be(0);
        registry.Reconcile([Candidate(Snapshot(native: false))]).Single().IsUseEnabled.Should().BeTrue();
        store.AfterWrite = () => store.Text = "{\"Version\":1,\"Revisions\":{}}";
        ((Action)(() => registry.Hold("example"))).Should().Throw<IOException>();
    }

    [Fact]
    public void AHoldBeforeTheFirstObservationIsReleasedWhenTheItemAppearsAndDataPathsOwnStorage()
    {
        _ = new InstructionRevisionCatalogue(new Paths());
        var registry = new InstructionRevisionCatalogue(new LocalSharedSkillPreferencesTests.Store());
        registry.Hold("example");
        registry.Reconcile([Candidate(Snapshot())]).Single().IsUseEnabled.Should().BeTrue();
    }

    [Fact]
    public void MalformedBoundedIdentityDigestDuplicateAndCountStateIsRejected()
    {
        var invalid = new[]
        {
            "{\"Version\":1,\"Revisions\":{\"\":null}}",
            "{\"Version\":1,\"Revisions\":{\"" + new string('a', 129) + "\":null}}",
            "{\"Version\":1,\"Revisions\":{\"example\":\"" + new string('a', 257) + "\"}}",
            "{\"Version\":1,\"Revisions\":{\"example\":\"" + new string('g', 64) + "\"}}",
            "{\"Version\":1,\"Revisions\":{\"example\":null,\"example\":null}}",
            "{\"Version\":1,\"Revisions\":{" + string.Join(",", Enumerable.Range(0, 129).Select(i => $"\"item-{i}\":null")) + "}}",
        };
        foreach (var text in invalid)
        {
            var registry = new InstructionRevisionCatalogue(new LocalSharedSkillPreferencesTests.Store { Text = text });
            ((Action)(() => registry.Reconcile([Candidate(Snapshot())]))).Should().Throw<InvalidDataException>();
        }
    }

    [Fact]
    public void PersistedNameBoundsCannotBeExceeded()
    {
        var store = new LocalSharedSkillPreferencesTests.Store();
        var registry = new InstructionRevisionCatalogue(store);
        for (var index = 0; index < 128; index++) { registry.Hold("item-" + index); }
        ((Action)(() => registry.Hold("item-128"))).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void SerializedMetadataCapacityFailsBeforeReplacingSavedState()
    {
        var names = Enumerable.Range(0, 128).Select(i => new string('界', 127) + (char)(0x4e00 + i)).ToArray();
        var original = "{\"Version\":1,\"Revisions\":{" + string.Join(",", names.Select(name => $"\"{name}\":\"{new string('a', 256)}\"")) + "}}";
        var store = new LocalSharedSkillPreferencesTests.Store { Text = original };
        var registry = new InstructionRevisionCatalogue(store);
        ((Action)(() => registry.Hold(names[0]))).Should().Throw<InvalidDataException>();
        store.Text.Should().Be(original);
        store.Writes.Should().Be(0);
    }

    [Fact]
    public void PublishReconciledPublishesTheReconciledSnapshotUnderTheSameGate()
    {
        var registry = new InstructionRevisionCatalogue(new LocalSharedSkillPreferencesTests.Store());
        IReadOnlyList<ArtifactDefinition>? published = null;
        registry.PublishReconciled([Candidate(Snapshot()) with { IsUseEnabled = false }], items => published = items);
        published.Should().ContainSingle().Which.IsUseEnabled.Should().BeTrue();
    }

    private sealed class KindStore : IPreferenceStore
    {
        internal readonly Dictionary<string, string> Text = new(StringComparer.Ordinal);
        public string? ReadText(string fileName) => Text.GetValueOrDefault(fileName);
        public void WriteText(string fileName, string contents) => Text[fileName] = contents;
        public string[]? ReadLines(string fileName) => throw new NotSupportedException();
        public void WriteLines(string fileName, IEnumerable<string> contents) => throw new NotSupportedException();
        public void Delete(string fileName) => throw new NotSupportedException();
    }

    private sealed class Paths : IApplicationDataPaths
    {
        public string LocalRoot => "unused-local";
        public string RoamingRoot => "unused-roaming";
    }
}
