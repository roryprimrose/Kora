using System.Diagnostics;

using AwesomeAssertions;

using Kora.Application.Definitions;
using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Commands;

namespace Kora.Application.UnitTests.Definitions;

[Collection("Host tracing")]
public sealed partial class InstructionEditorTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public InstructionEditorTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BooleanReviewAdapterPreservesNativeChannelAndReadContinuationRequiresCurrentConsent(bool accepted)
    {
        IInstructionMutationReview review = new BooleanReview(accepted);
        var current = true;
        await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
        {
            var original = HostActivity.RequireCurrent().Request;
            var answer = await review.ConfirmAnswer("example", null, null, () => current, CancellationToken.None);
            answer.Accepted.Should().Be(accepted);
            answer.Origin.Should().Be(RequestOrigin.LocalUi);
            if (accepted)
            {
                using var continuation = answer.ContinueRead();
                HostActivity.RequireCurrent().Request.Should().BeSameAs(original);
            }
            else
            {
                ((Action)(() => answer.ContinueRead())).Should().Throw<InvalidOperationException>();
                ((Action)(() => answer.BeginCommit())).Should().Throw<InvalidOperationException>();
            }
            current = false;
            answer.IsCurrent().Should().BeFalse();
            ((Action)(() => answer.ContinueRead())).Should().Throw<InvalidOperationException>();
            ((Action)(() => answer.BeginCommit())).Should().Throw<InvalidOperationException>();
            ((Action)(() => IInstructionMutationReview.Answer.Capture(true, () => current)))
                .Should().Throw<InvalidOperationException>();
        });
        await HostRequestRunner.RunAsync(RequestOrigin.HostSystem, () =>
        {
            ((Action)(() => IInstructionMutationReview.Answer.Capture(true, static () => true)))
                .Should().Throw<InvalidOperationException>();
            return Task.CompletedTask;
        });
        var invoked = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
            RequestOrigin.LocalUi, new(Guid.NewGuid()));
        using var model = HostActivity.BeginRoot(invoked, HostActivityLayer.Application, HostOperation.Request);
        FluentActions.Invoking(() => new IInstructionMutationReview.Review()).Should().Throw<InvalidOperationException>();
    }

    private sealed class BooleanReview(bool accepted) : IInstructionMutationReview
    {
        public Task<bool> Confirm(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? proposed,
            CancellationToken token) => Task.FromResult(accepted);
    }

    private static OwnedInstructionSnapshot Snapshot(string body = "Original", bool native = true, ArtifactKind kind = ArtifactKind.Instruction) =>
        new("example", new string('a', 48), new string('b', 48),
            ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(
                $"---\n{(native ? "kora-format: 1\n" : "")}name: example\ndescription: Test\n---\n{body}", false),
                kind, "kora-profile", "example"));
    private static ArtifactDefinition Candidate(OwnedInstructionSnapshot snapshot) =>
        snapshot.Document.Definition with { OwnedInstructionRevision = snapshot.Revision };

    [Theory]
    [InlineData(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice, false)]
    [InlineData(RequestOrigin.LocalUi, RequestOrigin.LocalUi, false)]
    [InlineData(RequestOrigin.ActivatedVoice, RequestOrigin.LocalUi, false)]
    [InlineData(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice, true)]
    public async Task SaveCarriesTheAdmittedAnswerAlongsideTheOriginalRequestAndRejectsRevocation(
        RequestOrigin start, RequestOrigin reply, bool revoke)
    {
        await using var f = new Fixture();
        var live = true;
        var source = f.Files.Current!;
        var proposed = f.Actions.PrepareSave(source.Name, source, Snapshot("Changed").Document.Text);
        HostRequest? original = null;
        IInstructionMutationReview.Review? review = null;
        ActivityContext cause = default;
        f.Audit.BeforeWrite = entry =>
        {
            if (entry.Outcome == SecurityAuditOutcome.Requested)
            {
                HostActivity.RequireCurrent().Request.Should().BeSameAs(original);
                Activity.Current!.GetTagItem("kora.decision.review_origin").Should().Be(start.ToString());
                Activity.Current.GetTagItem("kora.decision.answer_channel").Should().Be(reply.ToString());
                Activity.Current.Links.Should().Contain(link => link.Context == cause);
                if (revoke) { live = false; }
            }
        };
        var operation = () => HostRequestRunner.RunAsync(start, async () =>
        {
            var result = await f.Actions.Save(source.Name, source, proposed,
                _ => throw new InvalidOperationException("Use the admitted answer."),
                f.Eligible, CancellationToken.None, async _ =>
                {
                    original = HostActivity.RequireCurrent().Request;
                    review = new();
                    IInstructionMutationReview.Answer? answer = null;
                    await HostRequestRunner.RunAsync(reply, () =>
                    {
                        cause = HostActivity.RequireCurrent().Activity!.Context;
                        answer = review.Capture(true, () => live);
                        answer.Decision.ReviewOrigin.Should().Be(start);
                        answer.Decision.AnswerChannel.Should().Be(reply);
                        answer.Decision.DecisionId.Should().Be(review.Id);
                        return Task.CompletedTask;
                    });
                    HostActivity.RequireCurrent().Request.Should().BeSameAs(original);
                    return answer!;
                });
            result.Published.Should().BeTrue();
        });
        if (revoke) { await operation.Should().ThrowAsync<InvalidOperationException>(); }
        else { await operation(); }
        f.Files.Writes.Should().Be(revoke ? 0 : 1);
        f.Audit.Events.Should().OnlyContain(entry => entry.Initiator ==
            (reply == RequestOrigin.ActivatedVoice
                ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser));
        if (revoke) { f.Audit.Events.Should().NotContain(entry => entry.Outcome == SecurityAuditOutcome.Succeeded); }
    }

    private static Task<InstructionWriteResult> Save(Fixture f, OwnedInstructionSnapshot? original, string? draft, Review review) =>
        SaveWithCancellation(f, original, draft, review, TestContext.Current.CancellationToken);

    private static Task<InstructionWriteResult> SaveWithCancellation(Fixture f, OwnedInstructionSnapshot? original, string? draft,
        Review review, CancellationToken token)
    {
        var proposed = draft is null ? null : f.Actions.PrepareSave("example", original, draft);
        return f.Actions.Save("example", original, proposed,
            admitted => review.Confirm("example", original, proposed, admitted), f.Eligible, token);
    }

    [Theory]
    [InlineData(ArtifactKind.Instruction)]
    [InlineData(ArtifactKind.Prompt)]
    public async Task ChangedBaseIsAConflictThatWritesNothingAndHoldsTheItemUntilReload(ArtifactKind kind)
    {
        await using var f = new Fixture(kind);
        var original = f.Files.Current!;
        f.Files.Current = Snapshot("External", kind: kind);
        var result = await Save(f, original, Snapshot("Kora draft", kind: kind).Document.Text, new Review());
        result.Conflict.Should().BeTrue();
        result.Published.Should().BeFalse();
        f.Files.Writes.Should().Be(0);
        f.Files.Current.Document.Definition.Content.Should().Be("External");
        f.Audit.Events.Select(item => (item.Outcome, item.ReasonCode)).Should().Equal(
            (SecurityAuditOutcome.Requested, null), (SecurityAuditOutcome.Failed, "base-conflict"));
        f.Catalogue.Artifacts.Should().BeEmpty();
        f.Catalogue.Publish(f.Revisions.Reconcile([Candidate(f.Files.Current)]));
        f.Catalogue.Artifacts.Should().ContainSingle().Which.Content.Should().Be("External");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelConfirmationPreservesDraftAndReviewedDeleteRequiresOwnConfirmation(bool delete)
    {
        await using var f = new Fixture();
        var original = f.Files.Current!;
        var review = new Review { Confirmed = false };
        var result = await Save(f, original, delete ? null : original.Document.Text + "Changed", review);
        result.Published.Should().BeFalse();
        result.Current.Should().BeSameAs(original);
        f.Files.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
        review.Confirmed = true;
        var committed = await Save(f, original, delete ? null : original.Document.Text + "Changed", review);
        committed.Published.Should().BeTrue();
        committed.Deleted.Should().Be(delete);
        f.Audit.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        f.Audit.Events[0].ActionId.Should().Be(delete ? "definition.instruction.delete" : "definition.instruction.save");
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, ArtifactKind.Instruction)]
    [InlineData(RequestOrigin.ActivatedVoice, ArtifactKind.Instruction)]
    [InlineData(RequestOrigin.LocalUi, ArtifactKind.Prompt)]
    [InlineData(RequestOrigin.ActivatedVoice, ArtifactKind.Prompt)]
    public async Task SavedRevisionIsHeldUntilReloadThenUsableWhileTheFileStaysCurrent(RequestOrigin origin, ArtifactKind kind)
    {
        await using var f = new Fixture(kind);
        using var originalInput = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Desktop, HostOperation.Request);
        (await f.Actions.Inspect("example", f.Eligible, CancellationToken.None)).Should().BeSameAs(f.Files.Current);
        var router = new ArtifactCommandRouter(f.Catalogue);
        var command = "/" + kind.ToString().ToLowerInvariant() + " example";
        router.Match(command, "Kora").Invocation.Should().NotBeNull("an owned item is usable when its switch is on");
        var saved = await Save(f, f.Files.Current, Snapshot("Edited", kind: kind).Document.Text, new Review());
        f.Audit.Events[0].Initiator.Should().Be(origin == RequestOrigin.ActivatedVoice
            ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser);
        f.Audit.Events[0].ActionId.Should().Be(kind == ArtifactKind.Instruction ? "definition.instruction.save" : "definition.prompt.save");
        f.Audit.Events[0].TargetId.Should().Be(kind == ArtifactKind.Instruction ? "definition.owned-instruction" : "definition.owned-prompt");
        router.Match(command, "Kora").Invocation.Should().BeNull("the save holds the item until the catalogue reloads");
        f.Catalogue.Publish(f.Revisions.Reconcile([Candidate(saved.Current!)]));
        router.Match(command, "Kora").Invocation!.Artifact.Digest.Should().Be(saved.Current!.Document.Definition.Digest);
        router.Match("Kora, use example", "Kora").Invocation.Should().NotBeNull();
        (await f.Actions.IsCurrent(Candidate(saved.Current), f.Eligible, CancellationToken.None)).Should().BeTrue();
        f.Files.Current = Snapshot("External", kind: kind);
        (await f.Actions.IsCurrent(Candidate(saved.Current), f.Eligible, CancellationToken.None)).Should().BeFalse();
        router.Match(command, "Kora").Invocation.Should().BeNull();
        f.Catalogue.Publish(f.Revisions.Reconcile([Candidate(f.Files.Current)]));
        router.Match(command, "Kora").Invocation!.Artifact.Content.Should().Be("External");
        (await f.Actions.IsCurrent(new ArtifactDefinition("bundled.test", ArtifactKind.Prompt, "Bundled",
            "Test", "test", ["test"], "bundled", "1", new string('a', 64), "Text"), f.Eligible, CancellationToken.None)).Should().BeTrue();
    }

    [Theory]
    [InlineData("privacy", ArtifactKind.Instruction)]
    [InlineData("cancel", ArtifactKind.Instruction)]
    [InlineData("session", ArtifactKind.Instruction)]
    [InlineData("audit-request", ArtifactKind.Instruction)]
    [InlineData("audit-terminal", ArtifactKind.Instruction)]
    [InlineData("storage", ArtifactKind.Instruction)]
    [InlineData("unchanged-storage", ArtifactKind.Instruction)]
    [InlineData("privacy", ArtifactKind.Prompt)]
    [InlineData("cancel", ArtifactKind.Prompt)]
    [InlineData("session", ArtifactKind.Prompt)]
    [InlineData("audit-request", ArtifactKind.Prompt)]
    [InlineData("audit-terminal", ArtifactKind.Prompt)]
    [InlineData("storage", ArtifactKind.Prompt)]
    public async Task ChangedAdmissionAndAuditOrStorageFailuresCannotClaimSuccessfulUse(string failure, ArtifactKind kind)
    {
        await using var f = new Fixture(kind);
        using var cancelled = new CancellationTokenSource();
        var review = new Review();
        review.BeforeConfirm = _ =>
        {
            if (failure is "privacy") { f.Open = false; }
            if (failure is "cancel") { cancelled.Cancel(); }
            if (failure is "session") { f.Control.Authority = f.Control.Authority! with { IsActive = false }; }
        };
        if (failure.StartsWith("audit", StringComparison.Ordinal))
        {
            f.Audit.BeforeWrite = audit =>
            {
                if (audit.Outcome == (failure is "audit-request" ? SecurityAuditOutcome.Requested : SecurityAuditOutcome.Succeeded))
                { throw new IOException("Audit unavailable"); }
            };
        }
        f.Files.FailWrite = failure.EndsWith("storage", StringComparison.Ordinal);
        var original = f.Files.Current!;
        var save = () => SaveWithCancellation(f, original, failure is "unchanged-storage" ? original.Document.Text : Snapshot("Draft", kind: kind).Document.Text,
            review, cancelled.Token);
        await save.Should().ThrowAsync<Exception>();
        // Only an attempted write holds the item; a refusal before writing leaves it as it was.
        var attempted = failure is "storage" or "unchanged-storage" or "audit-terminal";
        f.Catalogue.Artifacts.Should().HaveCount(attempted ? 0 : 1);
        f.Audit.Events.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        f.Catalogue.Publish(f.Revisions.Reconcile([Candidate(original)]));
        f.Catalogue.Artifacts.Should().HaveCount(attempted ? 0 : 1, "a failed write keeps the unchanged revision held until the file changes");
    }

    [Fact]
    public async Task ClosedKindActionsRejectForeignMutationBeforeAnyWriteOrAudit()
    {
        await using var f = new Fixture(ArtifactKind.Prompt);
        var instruction = Snapshot();
        var expected = () => f.Actions.Save("example", instruction, null, _ => Task.FromResult(true), f.Eligible, CancellationToken.None);
        await expected.Should().ThrowAsync<InvalidDataException>();
        var replacement = () => f.Actions.Save("example", null, instruction.Document, _ => Task.FromResult(true), f.Eligible, CancellationToken.None);
        await replacement.Should().ThrowAsync<InvalidDataException>();
        (await f.Actions.IsCurrent(Candidate(instruction), f.Eligible, CancellationToken.None)).Should().BeFalse();
        ((Action)(() => _ = new OwnedInstructionEditorActions(f.Files, f.Admission, f.Revisions, f.Catalogue, f.Audit,
            new BuiltInCommandRouter(new BuiltInCommandCatalog()), ArtifactKind.Agent))).Should().Throw<InvalidDataException>();
        f.Files.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task SameFileIdInOtherKindIsNotRemovedHeldOrSelectedByPromptActions()
    {
        await using var f = new Fixture(ArtifactKind.Prompt);
        var instruction = ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(
            "---\nname: instruction-note\ndescription: Test\n---\nGuidance", false), ArtifactKind.Instruction, "kora-profile", "example").Definition;
        f.Catalogue.Publish([instruction, Candidate(f.Files.Current!)]);
        f.Actions.Validate("example", f.Files.Current!.Document.Text, false).Definition.Kind.Should().Be(ArtifactKind.Prompt);
        var result = await Save(f, f.Files.Current, Snapshot("Draft", kind: ArtifactKind.Prompt).Document.Text, new Review());
        result.Published.Should().BeTrue();
        f.Catalogue.Artifacts.Should().ContainSingle().Which.Should().BeSameAs(instruction);
        f.Actions.RetireCapturedUse();
        f.Catalogue.Artifacts.Should().ContainSingle().Which.Should().BeSameAs(instruction);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("changed")]
    [InlineData("missing")]
    [InlineData("candidate")]
    [InlineData("held")]
    [InlineData("ineligible")]
    [InlineData("ineligible-after-read")]
    [InlineData("read-failure")]
    [InlineData("admission")]
    public async Task FreshnessUsesOnlyTheCurrentUnheldRevisionAndHoldsAnythingElse(string state)
    {
        await using var f = new Fixture();
        var candidate = Candidate(f.Files.Current!);
        if (state is "changed") { f.Files.Current = Snapshot("New"); }
        if (state is "missing") { f.Files.Current = null; }
        if (state is "candidate") { f.Catalogue.Publish([Candidate(Snapshot("Other")) with { IsUseEnabled = false }]); }
        if (state is "held") { f.Revisions.Hold("example"); }
        if (state is "read-failure") { f.Files.FailRead = true; }
        var reads = 0;
        if (state is "ineligible-after-read") { f.Files.BeforeRead = () => { if (++reads == 1) { f.Open = false; } }; }
        Func<bool> eligible = state is "ineligible" ? () => false : f.Eligible;
        if (state is "admission")
        {
            (await f.Actions.IsCurrentAdmitted(candidate, () => false, CancellationToken.None)).Should().BeFalse();
            return;
        }
        (await f.Actions.IsCurrent(candidate, eligible, CancellationToken.None)).Should().Be(state is "current");
        if (state is "current" or "held") { f.Catalogue.Artifacts.Should().ContainSingle(); }
        else { f.Catalogue.Artifacts.Should().BeEmpty(); }
    }

    [Fact]
    public async Task ExplicitPromptPreparationIsAuditedAndAFailedPreparationHoldsTheTemplate()
    {
        await using var f = new Fixture(ArtifactKind.Prompt);
        var prompt = ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(
            "---\nkora-format: 2\nname: example\ndescription: Test\n---\nWrite about ${input:topic}.", false),
            ArtifactKind.Prompt, "kora-profile", "example");
        f.Files.Current = new("example", new string('a', 48), new string('b', 48), prompt);
        f.Catalogue.Publish(f.Revisions.Reconcile([Candidate(f.Files.Current)]));
        var candidate = Candidate(f.Files.Current);
        candidate.PromptTemplate.Should().NotBeNull();
        (await f.Actions.IsCurrent(candidate, f.Eligible, CancellationToken.None)).Should().BeTrue();
        f.Audit.Events.Select(item => (item.ActionId, item.Outcome, item.ReasonCode)).Should().Equal(
            ("definition.prompt.prepare", SecurityAuditOutcome.Requested, null),
            ("definition.prompt.prepare", SecurityAuditOutcome.Succeeded, "exact-template-current"));
        f.Files.Current = f.Files.Current with { FileIdentity = new string('c', 48) };
        (await f.Actions.IsCurrent(candidate, f.Eligible, CancellationToken.None)).Should().BeFalse();
        f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Denied);
        f.Audit.BeforeWrite = audit => { if (audit.Outcome == SecurityAuditOutcome.Denied) { throw new IOException("Audit unavailable"); } };
        (await f.Actions.IsCurrent(candidate, f.Eligible, CancellationToken.None)).Should().BeFalse();
        f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Failed);
        f.Catalogue.Artifacts.Should().BeEmpty();
    }

    [Fact]
    public async Task HostSystemCannotReclassifyOutputAsOriginalNativeInput()
    {
        await using var f = new Fixture();
        using var foreign = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem), HostActivityLayer.Application, HostOperation.Request);
        var inspect = () => f.Actions.Inspect("example", f.Eligible, CancellationToken.None);
        await inspect.Should().ThrowAsync<InvalidOperationException>();
        f.Files.Reads.Should().Be(0);
    }

    [Fact]
    public void ValidatorRejectsCollisionsUnsupportedOriginalsAndReservedControlNames()
    {
        var state = new LocalSharedSkillPreferencesTests.Store();
        var revisions = new InstructionRevisionCatalogue(state);
        var original = Snapshot();
        var files = new Files();
        var control = new AudioControlTestStore();
        var admission = new InstructionControlAdmission(control, control, new HostTaskCoordinator(control));
        var actions = new OwnedInstructionEditorActions(files, admission, revisions,
            new ArtifactCatalogue([Candidate(original)]), new Audit(), new BuiltInCommandRouter(new BuiltInCommandCatalog()));
        ((Action)(() => actions.Validate("new", original.Document.Text, false))).Should().Throw<ArgumentException>();
        foreach (var reserved in new[] { "skill", "skills", "instruction", "instructions", "prompt", "prompts", "agent", "agents", "definitions", "help", "exit", "settings" })
        {
            ((Action)(() => actions.Validate("example", Snapshot().Document.Text.Replace("name: example", "name: " + reserved, StringComparison.Ordinal), false)))
                .Should().Throw<InvalidDataException>();
        }
        ((Action)(() => actions.Validate("example", Snapshot().Document.Text.Replace("name: example", "name: local models", StringComparison.Ordinal), false)))
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public async Task NewFileHasNoOriginalAndADeletedBaseIsAConflict()
    {
        await using var f = new Fixture();
        f.Files.Current = null;
        var saved = await Save(f, null, Snapshot("New").Document.Text, new Review());
        saved.Published.Should().BeTrue();
        var original = saved.Current;
        f.Files.Current = null;
        var conflict = await Save(f, original, Snapshot("Draft").Document.Text, new Review());
        conflict.Conflict.Should().BeTrue();
        conflict.Current.Should().BeNull();
    }

    [Fact]
    public async Task UnchangedSaveKeepsTheItemUsableWithoutWriting()
    {
        await using var f = new Fixture();
        var original = f.Files.Current!;
        var epoch = f.Revisions.CaptureReviewEpoch(original);
        var result = await Save(f, original, original.Document.Text, new Review());
        result.Unchanged.Should().BeTrue();
        f.Files.Writes.Should().Be(0);
        f.Catalogue.IsCurrent(original.Document.Definition.Id, original.Document.Definition.Digest).Should().BeTrue();
        f.Revisions.IsCapturedUseAllowed(original, epoch).Should().BeTrue();
        f.Actions.RetireCapturedUse();
        f.Revisions.IsCapturedUseAllowed(original, epoch).Should().BeFalse("privacy closure retires captured use");
        f.Catalogue.Artifacts.Should().ContainSingle("new requests can still use an item that is switched on");
    }

    [Fact]
    public async Task ChangedLegacySaveIncludesANativeMarkerAndIsHeldUntilReload()
    {
        await using var f = new Fixture();
        f.Files.Current = Snapshot(native: false);
        var original = f.Files.Current;
        var result = await Save(f, original, Snapshot("Edited", native: false).Document.Text, new Review());
        result.Current!.Document.Metadata["kora-format"].Should().Be("1");
        f.Catalogue.Artifacts.Should().BeEmpty();
    }

    [Fact]
    public async Task ObservedPublicationFollowedBySessionClosureIsHeldAndAuditedAsUnconfirmed()
    {
        await using var f = new Fixture();
        f.Files.AfterWrite = () => f.Control.Authority = f.Control.Authority! with { IsActive = false };
        var save = () => Save(f, f.Files.Current, Snapshot("Published").Document.Text, new Review());
        var failure = await save.Should().ThrowAsync<InstructionPublicationUnconfirmedException>();
        failure.Which.CancellationRequested.Should().BeFalse();
        f.Files.Current!.Document.Definition.Content.Should().Be("Published");
        f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Unknown);
        f.Catalogue.Artifacts.Should().BeEmpty();
    }

    [Fact]
    public async Task NativeUnconfirmedEffectAndReaderFailureNeverRestoreUsableGuidance()
    {
        await using var f = new Fixture();
        var original = f.Files.Current!;
        f.Files.Unconfirmed = true;
        var save = () => Save(f, original, Snapshot("Published").Document.Text, new Review());
        await save.Should().ThrowAsync<InstructionPublicationUnconfirmedException>();
        f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Unknown);
        f.Files.FailRead = true;
        (await f.Actions.IsCurrent(Candidate(original), f.Eligible, CancellationToken.None)).Should().BeFalse();
        f.Catalogue.Artifacts.Should().BeEmpty();
    }
    private sealed class Fixture : IAsyncDisposable
    {
        internal readonly AudioControlTestStore Control = new();
        internal readonly Files Files;
        internal readonly Audit Audit = new();
        internal readonly InstructionRevisionCatalogue Revisions;
        internal readonly ArtifactCatalogue Catalogue;
        internal readonly LocalSharedSkillPreferencesTests.Store State = new();
        internal readonly InstructionControlAdmission Admission;
        internal readonly OwnedInstructionEditorActions Actions;
        internal bool Open = true;
        internal bool Eligible() => Open;
        internal Fixture(ArtifactKind kind = ArtifactKind.Instruction, IArtifactUsePolicy? usePolicy = null, bool promptRename = false)
        {
            Files = new();
            Files.Current = Snapshot(kind: kind);
            Revisions = new(State, kind);
            Catalogue = new(Revisions.Reconcile([Candidate(Files.Current!)]), usePolicy);
            Admission = new(Control, Control, new HostTaskCoordinator(Control));
            IOwnedInstructionStore store = promptRename ? new PromptRenameFiles(Files) : Files;
            Actions = new(store, Admission, Revisions, Catalogue, Audit, new BuiltInCommandRouter(new BuiltInCommandCatalog()), kind);
        }
        public ValueTask DisposeAsync()
        {
            Catalogue.Dispose();
            return Admission.DisposeAsync();
        }
    }

    private sealed class PromptRenameFiles(Files files) : IOwnedInstructionStore, IOwnedPromptRenameStore
    {
        public Task<IReadOnlyList<string>> List(CancellationToken token) => files.List(token);
        public Task<OwnedInstructionSnapshot?> Read(string name, CancellationToken token) => files.Read(name, token);
        public Task<InstructionWriteResult> Write(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? replacement,
            Func<bool> eligible, Func<Func<InstructionWriteResult>, Task<InstructionWriteResult>> commit, CancellationToken token) =>
            files.Write(name, expected, replacement, eligible, commit, token);
        public Task<OwnedInstructionSnapshot> Rename(OwnedInstructionRename proposal, Func<bool> eligible,
            Func<Func<OwnedInstructionSnapshot>, Task<OwnedInstructionSnapshot>> commit, CancellationToken token) =>
            files.Rename(proposal, eligible, commit, token);
        public Task<OwnedInstructionRenameRecovery?> ReadRenameRecovery(CancellationToken token) => files.ReadRenameRecovery(token);
        public Task<OwnedInstructionSnapshot> RecoverRename(OwnedInstructionRenameRecovery recovery, Func<bool> eligible,
            Func<Func<OwnedInstructionSnapshot>, Task<OwnedInstructionSnapshot>> commit, CancellationToken token) =>
            files.RecoverRename(recovery, eligible, commit, token);
    }

    private sealed partial class Files : IOwnedInstructionStore, IOwnedInstructionRenameStore
    {
        internal OwnedInstructionSnapshot? Current = Snapshot();
        internal readonly Dictionary<string, OwnedInstructionSnapshot> Copies = new(StringComparer.Ordinal);
        internal int Writes;
        internal bool FailWrite;
        internal bool FailRead;
        internal bool Unconfirmed;
        internal Action? AfterWrite;
        internal Action? BeforeRead;
        internal Action? BeforeNativeComparison;
        internal int Reads;
        public Task<IReadOnlyList<string>> List(CancellationToken token) => Task.FromResult<IReadOnlyList<string>>(["example"]);
        public Task<OwnedInstructionSnapshot?> Read(string name, CancellationToken token)
        {
            Reads++; BeforeRead?.Invoke();
            return FailRead ? throw new IOException("Reader unavailable") : Task.FromResult(name is "example" ? Current : Copies.GetValueOrDefault(name));
        }
        public Task<InstructionWriteResult> Write(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? replacement,
            Func<bool> eligible, Func<Func<InstructionWriteResult>, Task<InstructionWriteResult>> commit, CancellationToken token) =>
            commit(() =>
        {
            token.ThrowIfCancellationRequested();
            if (!eligible()) { throw new InvalidOperationException("Host closed."); }
            if (FailWrite) { throw new IOException("Failed native storage"); }
            BeforeNativeComparison?.Invoke();
            var current = name is "example" ? Current : Copies.GetValueOrDefault(name);
            if (!string.Equals(expected?.Revision, current?.Revision, StringComparison.Ordinal))
            { return new InstructionWriteResult(false, false, true, current); }
            if (replacement is not null && current is not null
                && string.Equals(replacement.Definition.Digest, current.Document.Definition.Digest, StringComparison.Ordinal))
            { return new InstructionWriteResult(false, false, false, current, Unchanged: true); }
            Writes++;
            var saved = replacement is null ? null : new OwnedInstructionSnapshot(name, new string('a', 48), new string('c', 48), replacement);
            if (name is "example") { Current = saved; }
            else if (saved is not null) { Copies[name] = saved; }
            AfterWrite?.Invoke();
            if (Unconfirmed) { throw new InstructionPublicationUnconfirmedException(false, new IOException("Readback unconfirmed")); }
            return new InstructionWriteResult(true, replacement is null, false, saved);
        });
    }

    private sealed class Audit : ISecurityAuditLog
    {
        internal readonly List<SecurityAuditEvent> Events = [];
        internal Action<SecurityAuditEvent>? BeforeWrite;
        public void Write(SecurityAuditEvent auditEvent) { BeforeWrite?.Invoke(auditEvent); Events.Add(auditEvent); }
    }

    private sealed class Review : IInstructionMutationReview
    {
        internal bool Confirmed = true;
        internal int Confirmations;
        internal Action<int>? BeforeConfirm;
        internal Func<Func<bool>, Task<IInstructionMutationReview.Answer>>? Answer;
        public Task<bool> Confirm(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? proposed, CancellationToken token)
        { Confirmations++; BeforeConfirm?.Invoke(Confirmations); return Task.FromResult(Confirmed); }
        public async Task<IInstructionMutationReview.Answer> ConfirmAnswer(string name, OwnedInstructionSnapshot? expected,
            ArtifactFileDocument? proposed, Func<bool> current, CancellationToken token) =>
            Answer is null ? IInstructionMutationReview.Answer.Capture(await Confirm(name, expected, proposed, token), current)
                : await Answer(current);
    }
}