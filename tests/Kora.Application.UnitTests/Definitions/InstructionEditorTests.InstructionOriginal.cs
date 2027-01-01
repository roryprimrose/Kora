using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Definitions;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.Definitions;

public sealed partial class InstructionEditorTests
{
    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task InstructionRegistrationWithdrawalAndEnableAuditTheOriginalChannel(RequestOrigin origin)
    {
        using var activity = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Desktop, HostOperation.Request);
        await using var f = new Fixture();
        var files = new CustomizationFiles(scope: CustomizationScope.User);
        var service = new CustomizationManagementService(files, f.Admission,
            new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store()), f.Catalogue, f.Audit);
        await service.RegisterInstruction(files.Source, (_, _) => Task.FromResult(true), f.Eligible, TestContext.Current.CancellationToken);
        await service.SetDisabled(files.Source, false, (_, _) => Task.FromResult(true), f.Eligible, TestContext.Current.CancellationToken);
        await service.WithdrawInstruction(files.Source, f.Eligible, TestContext.Current.CancellationToken);
        f.Audit.Events.Should().HaveCount(6).And.OnlyContain(entry => entry.Initiator ==
            (origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser));
    }

    [Fact]
    public async Task StoreWithoutOverviewSupportFailsClosedWithoutReadingOrRegistering()
    {
        await using var f = new Fixture();
        var files = new CustomizationFiles(scope: CustomizationScope.User);
        var service = new CustomizationManagementService(files, f.Admission,
            new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store()), f.Catalogue, f.Audit);
        var action = () => service.ReadInstructionOverview(new(files.Source, "native-revision"), f.Eligible, TestContext.Current.CancellationToken);
        await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("*native registration review*");
        files.Reads.Should().Be(0);
        files.Registered.Should().BeFalse();
        f.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("foreign")]
    [InlineData("revoked")]
    [InlineData("invalid")]
    public async Task OverviewDisclosureRequiresCurrentExactSourceAndPreservesRegistrationBoundary(string state)
    {
        await using var f = new Fixture();
        var files = new CustomizationFiles(scope: CustomizationScope.User);
        var store = new OverviewFiles(files, () =>
        {
            if (state is "revoked") { f.Open = false; }
            return state is "foreign" ? new(files.Source with { Id = "file.foreign" }, "original", files.Current.Files)
                : state is "invalid" ? new(files.Source, "original",
                    [files.Current.Files.Single().WithText(files.Current.Files.Single().Text.Replace("kora-format: 1", "kora-format: 99", StringComparison.Ordinal))])
                : files.Current;
        });
        var service = new CustomizationManagementService(store, f.Admission,
            new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store()), f.Catalogue, f.Audit);
        var action = () => service.ReadInstructionOverview(new(files.Source, "native-revision"), f.Eligible, TestContext.Current.CancellationToken);
        if (state is "complete") { (await action()).Should().BeSameAs(files.Current); }
        else { await action.Should().ThrowAsync<Exception>(); }
        files.Registered.Should().BeFalse();
        files.Reads.Should().Be(0);
        files.Writes.Should().Be(0);
        f.Audit.Events.Should().BeEmpty();
    }

    private sealed class OverviewFiles(ICustomizationStore inner, Func<CustomizationSnapshot> read)
        : ICustomizationStore, IInstructionOriginalOverviewSource
    {
        public Task<CustomizationSnapshot> ReadInstructionOverview(InstructionOriginalRegistration proposal, Func<bool> eligible, CancellationToken token) =>
            Task.FromResult(read());
        public Task<InstructionOriginalRegistration> PrepareInstructionRegistration(CustomizationSource source, CancellationToken token) =>
            inner.PrepareInstructionRegistration(source, token);
        public Task RegisterInstruction(InstructionOriginalRegistration proposal, Func<bool> eligible, CancellationToken token) =>
            inner.RegisterInstruction(proposal, eligible, token);
        public void WithdrawInstruction(CustomizationSource source) => inner.WithdrawInstruction(source);
        public bool IsInstructionRegistered(CustomizationSource source) => inner.IsInstructionRegistered(source);
        public Task<IReadOnlyList<CustomizationSource>> List(CancellationToken token) => inner.List(token);
        public Task<CustomizationSource> Create(CustomizationKind kind, CustomizationScope scope, string name, CancellationToken token) =>
            inner.Create(kind, scope, name, token);
        public Task<CustomizationSnapshot> Read(CustomizationSource source, CancellationToken token) => inner.Read(source, token);
        public Task<CustomizationSnapshot> ReadRecovery(CustomizationSource source, CancellationToken token) => inner.ReadRecovery(source, token);
        public Task<CustomizationSnapshot> Save(CustomizationSource source, CustomizationSnapshot? expected, IReadOnlyList<CustomizationFile> files,
            Func<bool> eligible, Func<Func<CustomizationSnapshot>, Task<CustomizationSnapshot>> commit, CancellationToken token, CustomizationSnapshot? copiedFrom = null) =>
            inner.Save(source, expected, files, eligible, commit, token, copiedFrom);
        public Task Delete(CustomizationSnapshot reviewed, Func<bool> eligible, Func<Action, Task> commit, CancellationToken token) =>
            inner.Delete(reviewed, eligible, commit, token);
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("changed")]
    [InlineData("revoked")]
    [InlineData("register-failure")]
    public async Task SpokenOverviewReleasesAdmissionBeforeAuthoringAndRegistersOnlyTheReviewedProposal(string state)
    {
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Desktop, HostOperation.Request);
        await using var f = new Fixture();
        var files = new CustomizationFiles(scope: CustomizationScope.User);
        var store = new OverviewFiles(files, () => files.Current);
        var service = new CustomizationManagementService(store, f.Admission,
            new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store()), f.Catalogue, f.Audit);
        var token = TestContext.Current.CancellationToken;
        var proposal = await service.PrepareInstructionRegistration(files.Source, f.Eligible, token);
        var snapshot = await service.ReadInstructionOverview(proposal, f.Eligible, token);
        var validate = service.CaptureInstructionOverviewValidation(proposal, snapshot, f.Eligible);
        files.Registered.Should().BeFalse();
        await f.Admission.Run(f.Eligible, async (_, _, _, admitted) =>
        {
            await validate(admitted);
            return true;
        }, token).WaitAsync(TimeSpan.FromSeconds(10), token);
        if (state is "changed") { files.Current = new(files.Source, "changed", files.Current.Files); }
        if (state is "revoked") { f.Open = false; }
        if (state is "changed" or "revoked")
        {
            var revalidate = () => validate(token);
            await revalidate.Should().ThrowAsync<InvalidOperationException>();
            files.Registered.Should().BeFalse();
            f.Audit.Events.Should().BeEmpty();
            return;
        }
        if (state is "register-failure") { files.BeforeRegister = () => throw new IOException("Registration unavailable"); }
        var register = () => service.RegisterInstruction(proposal, f.Eligible, token);
        if (state is "register-failure")
        {
            await register.Should().ThrowAsync<IOException>();
            files.Registered.Should().BeFalse();
            f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Failed);
        }
        else
        {
            await register();
            files.Registered.Should().BeTrue();
            f.Audit.Events.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        }
        f.Audit.Events.Should().OnlyContain(entry => entry.Initiator == SecurityAuditInitiator.VoiceCommand);
        files.Reads.Should().Be(0);
        files.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("cancel")]
    [InlineData("revoked")]
    [InlineData("register-failure")]
    [InlineData("late-revocation")]
    [InlineData("audit-failure")]
    public async Task OriginalRegistrationReviewsExactScopeWithoutReadingOrWritingContent(string state)
    {
        await using var f = new Fixture();
        var files = new CustomizationFiles(scope: CustomizationScope.User);
        var use = new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store());
        var service = new CustomizationManagementService(files, f.Admission, use, f.Catalogue, f.Audit);
        if (state is "register-failure") { files.BeforeRegister = () => throw new IOException("Registration unavailable"); }
        if (state is "late-revocation") { files.BeforeRegister = () => f.Open = false; }
        if (state is "audit-failure")
        {
            f.Audit.BeforeWrite = entry =>
            { if (entry.Outcome == SecurityAuditOutcome.Succeeded) { throw new IOException("Unconfirmed audit"); } };
        }
        var action = () => service.RegisterInstruction(files.Source, (proposal, _) =>
        {
            proposal.Source.Should().Be(files.Source);
            proposal.NativeRevision.Should().Be("native-revision");
            if (state is "revoked") { f.Open = false; }
            return Task.FromResult(state is not "cancel");
        }, f.Eligible, TestContext.Current.CancellationToken);
        if (state is "success" or "cancel")
        {
            (await action()).Should().Be(state is "success");
            service.IsInstructionRegistered(files.Source).Should().Be(state is "success");
            if (state is "success")
            {
                f.Audit.Events.Select(entry => entry.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
                service.RetireInstructionRegistration(files.Source);
                service.IsInstructionRegistered(files.Source).Should().BeFalse();
            }
        }
        else
        {
            await action.Should().ThrowAsync<Exception>();
            service.IsInstructionRegistered(files.Source).Should().BeFalse();
            f.Audit.Events.Should().NotContain(entry => entry.Outcome == SecurityAuditOutcome.Succeeded);
        }
        files.Reads.Should().Be(0);
        files.Writes.Should().Be(0);
        use.IsDisabled(files.Source.Id).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithdrawalRetiresRegistrationWithoutTouchingOriginalEvenWhenAuditFails(bool auditFailure)
    {
        await using var f = new Fixture();
        var files = new CustomizationFiles { Registered = true };
        var service = new CustomizationManagementService(files, f.Admission,
            new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store()), f.Catalogue, f.Audit);
        if (auditFailure) { f.Audit.BeforeWrite = _ => throw new IOException("Audit unavailable"); }
        var action = () => service.WithdrawInstruction(files.Source, f.Eligible, TestContext.Current.CancellationToken);
        if (auditFailure) { await action.Should().ThrowAsync<IOException>(); }
        else { await action(); f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Succeeded); }
        files.Registered.Should().BeFalse();
        files.Reads.Should().Be(0);
        files.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData("unchanged")]
    [InlineData("changed")]
    [InlineData("replaced")]
    [InlineData("foreign")]
    [InlineData("revoked")]
    [InlineData("new")]
    public async Task OriginalSaveKeepsTheItemOnAndRejectsChangedOrUncertainSources(string state)
    {
        await using var f = new Fixture();
        var files = new CustomizationFiles(scope: CustomizationScope.User) { Registered = state is not "new" };
        var use = new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store());
        var service = new CustomizationManagementService(files, f.Admission, use, f.Catalogue, f.Audit);
        var token = TestContext.Current.CancellationToken;
        var source = state is "new"
            ? await service.CreateInstruction((await service.ListInstructionDestinations(f.Eligible, token)).Single(),
                files.Source.Name, f.Eligible, token)
            : files.Source;
        var original = files.Current;
        var changed = original.Files.Select(file => file.WithText(file.Text + "\nChanged.")).ToArray();
        if (state is "replaced") { files.Current = new(files.Source, "replaced", files.Current.Files); }
        if (state is "foreign") { files.Current = new(files.Source with { Id = "file.other" }, original.Revision, original.Files); }
        if (state is "revoked") { files.AfterRead = () => f.Open = false; }
        var action = () => service.Save(source, state is "new" ? null : original,
            state is "changed" or "new" ? changed : original.Files, _ => Task.FromResult(true),
            f.Eligible, TestContext.Current.CancellationToken);
        if (state is "replaced" or "foreign" or "revoked")
        {
            await action.Should().ThrowAsync<InvalidOperationException>();
            files.Writes.Should().Be(0);
            use.IsDisabled(files.Source.Id).Should().BeFalse();
            f.Audit.Events.Should().BeEmpty();
        }

        else
        {
            var saved = await action();
            saved.Should().NotBeNull();
            files.Writes.Should().Be(state is "unchanged" ? 0 : 1);
            use.IsDisabled(files.Source.Id).Should().BeFalse("saving in Kora keeps the item switched on");
            use.IsChangedOutside(files.Source.Id, saved!.Files.Single().Digest).Should().BeFalse();
            if (state is "unchanged") { f.Audit.Events.Should().BeEmpty(); }
            else { f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Succeeded); }
        }
    }

    [Fact]
    public async Task UserInstructionFolderRemovedDuringConfirmationPreventsWritesAndDoesNotRegisterAnOriginal()
    {
        await using var f = new Fixture();
        var files = new CustomizationFiles(scope: CustomizationScope.User);
        var use = new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store());
        var service = new CustomizationManagementService(files, f.Admission, use, f.Catalogue, f.Audit);
        var token = TestContext.Current.CancellationToken;
        var folder = (await service.ListInstructionDestinations(f.Eligible, token)).Single();
        var draft = await service.CreateInstruction(folder, files.Source.Name, f.Eligible, token);
        var validate = service.CaptureAuthoringSourceValidation(draft, null, f.Eligible);
        await validate(token);
        var save = () => service.Save(draft, null, files.Current.Files, _ =>
        {
            files.Destination = null;
            return Task.FromResult(true);
        }, f.Eligible, token);
        await save.Should().ThrowAsync<InvalidOperationException>();
        var recheck = () => validate(token);
        await recheck.Should().ThrowAsync<InvalidOperationException>();
        var delete = () => service.Delete(files.Current, _ => Task.FromResult(true), f.Eligible, token);
        await delete.Should().ThrowAsync<InvalidOperationException>();
        files.Registered.Should().BeFalse();
        files.Writes.Should().Be(0);
        use.IsDisabled(draft.Id).Should().BeFalse();
        f.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task DetectedOriginalConflictAuditsKnownNoPublicationRatherThanUncertainSuccess()
    {
        await using var f = new Fixture();
        var files = new CustomizationFiles(scope: CustomizationScope.User)
        { Registered = true, WriteFailure = new InstructionOriginalConflictException() };
        var use = new ArtifactUsePreferences(new LocalSharedSkillPreferencesTests.Store());
        var service = new CustomizationManagementService(files, f.Admission, use, f.Catalogue, f.Audit);
        var original = files.Current;
        var action = () => service.Save(files.Source, original,
            [original.Files.Single().WithText(original.Files.Single().Text + "\nChanged.")], _ => Task.FromResult(true),
            f.Eligible, TestContext.Current.CancellationToken);
        await action.Should().ThrowAsync<InstructionOriginalConflictException>();
        files.Writes.Should().Be(0);
        use.IsDisabled(files.Source.Id).Should().BeTrue();
        f.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Failed);
        f.Audit.Events.Last().ReasonCode.Should().Be("base-changed-not-published");
    }

    [Theory]
    [InlineData(CustomizationKind.Instruction)]
    [InlineData(CustomizationKind.Prompt)]
    [InlineData(CustomizationKind.Agent)]
    [InlineData(CustomizationKind.Skill)]
    public void UserValidationRetainsExistingKindsButOriginalInstructionsRequireSupportedNativeFormat(CustomizationKind kind)
    {
        var files = new CustomizationFiles(kind, CustomizationScope.User);
        CustomizationManagementService.ValidatePrimary(files.Source, files.Current.Files);
        if (kind != CustomizationKind.Instruction) { return; }
        foreach (var replacement in new[] { "kora-format: 99", "hooks: executable", "applyTo: **", "kora-format: 2" })
        {
            var malformed = files.Current.Files.Single().WithText(
                files.Current.Files.Single().Text.Replace("kora-format: 1", replacement, StringComparison.Ordinal));
            ((Action)(() => CustomizationManagementService.ValidatePrimary(files.Source, [malformed])))
                .Should().Throw<InvalidDataException>();
        }
    }
}