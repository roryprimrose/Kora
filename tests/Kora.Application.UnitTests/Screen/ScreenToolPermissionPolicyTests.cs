using AwesomeAssertions;

using Kora.Application.Context;
using Kora.Application.Screen;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Customizations;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Screen;

[Collection("Host tracing")]
public sealed class ScreenToolPermissionPolicyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, ModelProviderIdentity> ToolDestinations()
    {
        var data = new TheoryData<string, ModelProviderIdentity>();
        foreach (var descriptor in ScreenTools.Descriptors)
        {
            foreach (var provider in Enum.GetValues<ModelProviderIdentity>()) { data.Add(descriptor.Id, provider); }
        }
        return data;
    }

    [Fact]
    public async Task UnboundPresenterAdmitsNothingAndReadsNoSession()
    {
        using var h = new ScreenToolHarness(bindPresenter: false);
        using var root = h.Root();
        (await h.Policy.AcquireAsync(ScreenTools.Capture, ModelProviderIdentity.Ollama, () => true, Token)).Should().BeNull();
        h.Store.MetadataReads.Should().Be(0);
        h.Proposals.Should().BeEmpty();
    }

    [Theory]
    [InlineData(RequestOrigin.HostSystem, true)]
    [InlineData(RequestOrigin.LocalUi, false)]
    public async Task NonDeliberateOrRetiredRequestsNeverReachThePresenter(RequestOrigin origin, bool current)
    {
        using var h = new ScreenToolHarness(origin);
        using var root = h.Root();
        (await h.Policy.AcquireAsync(ScreenTools.Monitors, ModelProviderIdentity.Ollama, () => current, Token)).Should().BeNull();
        h.Store.MetadataReads.Should().Be(0);
        h.Proposals.Should().BeEmpty();
    }

    [Theory]
    [InlineData("inactive")]
    [InlineData("foreign")]
    [InlineData("retired")]
    public async Task SessionMustBeActiveOwnedAndCurrentAfterItsMetadataRead(string change)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        var current = true;
        if (change is "inactive") { h.Store.Authority = h.Store.Authority! with { IsActive = false }; }
        if (change is "foreign") { h.Store.Authority = new(new(Guid.NewGuid()), new(3), true); }
        if (change is "retired") { h.Store.BeforeMetadata = () => current = false; }
        (await h.Policy.AcquireAsync(ScreenTools.Capture, ModelProviderIdentity.Ollama, () => current, Token)).Should().BeNull();
        h.Store.MetadataReads.Should().Be(1);
        h.Proposals.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(ToolDestinations))]
    public async Task ApproveAllAdmitsTheExactToolAndDestinationWithoutAGrantOrQuestion(string tool, ModelProviderIdentity destination)
    {
        using var h = new ScreenToolHarness(RequestOrigin.ActivatedVoice);
        using var root = h.Root();
        h.Level = SessionPermissionLevel.ApproveAll;
        var receipt = await h.Policy.AcquireAsync(tool, destination, () => true, Token);
        receipt.Should().NotBeNull();
        receipt!.Basis.Should().Be(SessionPermissionBasis.ApproveAll);
        receipt.GrantId.Should().BeNull();
        receipt.GrantRevision.Should().BeNull();
        receipt.Dispatched.Should().BeTrue();
        var proposal = receipt.Proposal;
        proposal.Binding.Should().Be(ScreenToolPermissionPolicy.CreateBinding(tool, destination));
        proposal.Effect.Should().Be(HostOperationEffect.BoundedRead);
        proposal.ExpiresAt.Should().Be(Kora.Core.Interaction.HostInteractionLifetime.UntilAnswered);
        proposal.Request.Should().NotBeSameAs(h.Request);
        proposal.Request.RequestId.Should().Be(h.Request.RequestId);
        proposal.Request.SessionId.Should().Be(h.Request.SessionId);
        proposal.Request.TaskId.Should().Be(h.Request.TaskId);
        proposal.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        proposal.Request.InvocationId.Should().NotBeNull();
        h.Proposals.Should().ContainSingle().Which.Generation.Should().Be(h.Store.Authority!.Generation);
        h.Questions.Should().Be(0);
        h.Store.Interaction!.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task AnExactGrantCoversOnlyItsOwnToolAndDestination()
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.GrantChoice = "session";
        var first = await h.Policy.AcquireAsync(ScreenTools.Capture, ModelProviderIdentity.Ollama, () => true, Token);
        first!.Basis.Should().Be(SessionPermissionBasis.ExistingGrant);
        var grant = h.Store.Interaction!.Grants.Should().ContainSingle().Subject;
        first.GrantId.Should().Be(grant.Id);
        grant.ApprovedProposal.Binding.Should().Be(ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Capture, ModelProviderIdentity.Ollama));
        h.Questions.Should().Be(1);
        (await h.Policy.AcquireAsync(ScreenTools.Capture, ModelProviderIdentity.Ollama, () => true, Token))!
            .GrantId.Should().Be(grant.Id);
        h.Questions.Should().Be(1);
        (await h.Policy.AcquireAsync(ScreenTools.Monitors, ModelProviderIdentity.Ollama, () => true, Token)).Should().NotBeNull();
        h.Questions.Should().Be(2);
        (await h.Policy.AcquireAsync(ScreenTools.Capture, ModelProviderIdentity.Claude, () => true, Token)).Should().NotBeNull();
        h.Questions.Should().Be(3);
        h.Store.Interaction.Grants.Select(item => item.ApprovedProposal.Binding).Should().OnlyHaveUniqueItems().And.HaveCount(3);
    }

    [Fact]
    public async Task DeclinedQuestionAdmitsNothing()
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.GrantChoice = null;
        (await h.Policy.AcquireAsync(ScreenTools.Processes, ModelProviderIdentity.Copilot, () => true, Token)).Should().BeNull();
        h.Questions.Should().Be(1);
        h.Store.Interaction!.Grants.Should().BeEmpty();
        h.Store.Interaction.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("outcome")]
    [InlineData("proposal")]
    [InlineData("basis")]
    [InlineData("approve-all-with-grant")]
    [InlineData("approve-all-with-grant-id")]
    [InlineData("grant-id")]
    [InlineData("missing-grant-id")]
    [InlineData("grant-revision")]
    [InlineData("missing-grant-revision")]
    [InlineData("binding")]
    [InlineData("channel")]
    [InlineData("no-grant")]
    [InlineData("no-admission")]
    [InlineData("null-decision")]
    public async Task AClaimedReceiptCannotReplaceTheActualExactAdmission(string fault)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        if (fault is "approve-all-with-grant-id") { h.Level = SessionPermissionLevel.ApproveAll; }
        h.ChangeResult = decision =>
        {
            var receipt = decision.Admission!;
            return fault switch
            {
                "outcome" => decision with { Outcome = HostInteractionOutcome.Approved },
                "proposal" => decision with { Admission = receipt with
                    { Proposal = new(receipt.Proposal.Request, new(Guid.NewGuid()), new(1), receipt.Proposal.Binding,
                        receipt.Proposal.Effect, receipt.Proposal.ExpiresAt) } },
                "basis" => decision with { Admission = receipt with { Basis = SessionPermissionBasis.ModelSafe } },
                "approve-all-with-grant" => decision with { Admission = receipt with
                    { Basis = SessionPermissionBasis.ApproveAll, GrantId = null, GrantRevision = null } },
                "approve-all-with-grant-id" => decision with { Admission = receipt with { GrantId = new(Guid.NewGuid()) } },
                "grant-id" => decision with { Admission = receipt with { GrantId = new(Guid.NewGuid()) } },
                "missing-grant-id" => decision with { Admission = receipt with { GrantId = null } },
                "grant-revision" => decision with { Admission = receipt with { GrantRevision = new(99) } },
                "missing-grant-revision" => decision with { Admission = receipt with { GrantRevision = null } },
                "binding" => decision with { Grant = decision.Grant! with { ApprovedProposal = new(receipt.Proposal.Request,
                    new(Guid.NewGuid()), new(1), ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Monitors, ModelProviderIdentity.Ollama),
                    receipt.Proposal.Effect, receipt.Proposal.ExpiresAt) } },
                "channel" => decision with { Grant = decision.Grant! with { CreatorChannel = RequestOrigin.HostSystem } },
                "no-grant" => decision with { Grant = null },
                "no-admission" => decision with { Admission = null },
                _ => null!,
            };
        };
        (await h.Policy.AcquireAsync(ScreenTools.Capture, ModelProviderIdentity.Ollama, () => true, Token)).Should().BeNull();
        h.Store.Interaction!.Admissions.Should().NotContain(item => item.Dispatched);
    }

    [Theory]
    [InlineData("once")]
    [InlineData("session")]
    public async Task SpokenOnceOrSessionApprovalOfTheExactCardAdmitsTheTool(string choice)
    {
        using var h = new ScreenToolHarness(RequestOrigin.ActivatedVoice);
        using var root = h.Root();
        h.ApprovalChannel = RequestOrigin.ActivatedVoice;
        h.GrantChoice = choice;
        var receipt = await h.Policy.AcquireAsync(ScreenTools.Capture, ModelProviderIdentity.Copilot, () => true, Token);
        receipt.Should().NotBeNull();
        var grant = h.Store.Interaction!.Grants.Should().ContainSingle().Subject;
        grant.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
        grant.Scope.Should().Be(choice is "once" ? OperationGrantScope.Once : OperationGrantScope.Session);
        grant.ApprovedProposal.Binding.Should().Be(ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Capture, ModelProviderIdentity.Copilot));
    }

    [Theory]
    [InlineData("presenter")]
    [InlineData("dispatch")]
    [InlineData("conflict")]
    public async Task RetiredTurnOrRejectedDispatchCannotReturnAnAdmission(string change)
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.Level = SessionPermissionLevel.ApproveAll;
        var current = true;
        h.BeforeResult = change switch
        {
            "presenter" => () => current = false,
            "dispatch" => () => h.Store.AfterTransaction = () => current = false,
            _ => () => h.Store.Interaction = h.Store.Interaction! with { Admissions = [] },
        };
        (await h.Policy.AcquireAsync(ScreenTools.Services, ModelProviderIdentity.Ollama, () => current, Token)).Should().BeNull();
        h.Store.Interaction!.Admissions.Count(item => item.Dispatched).Should().Be(change is "dispatch" ? 1 : 0);
    }

    [Fact]
    public async Task RevalidationAcceptsALiveGrantAndRejectsItsRevocation()
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.GrantChoice = "session";
        var receipt = (await h.Policy.AcquireAsync(ScreenTools.Capture, ModelProviderIdentity.Ollama, () => true, Token))!;
        await h.Policy.ValidateAsync(receipt, Token);
        h.RevokeGrants();
        var validate = () => h.Policy.ValidateAsync(receipt, Token);
        (await validate.Should().ThrowAsync<InvalidOperationException>()).Which.Message
            .Should().Be("The exact screen tool permission was revoked, expired or retired.");
    }

    [Fact]
    public async Task RevalidationRejectsAnAutomaticAdmissionAfterThePermissionLevelChanges()
    {
        using var h = new ScreenToolHarness();
        using var root = h.Root();
        h.Level = SessionPermissionLevel.ApproveAll;
        var receipt = (await h.Policy.AcquireAsync(ScreenTools.Monitors, ModelProviderIdentity.Copilot, () => true, Token))!;
        await h.Policy.ValidateAsync(receipt, Token);
        h.Store.Interaction = h.Store.Interaction! with
        {
            Permission = SessionPermissionPolicy.Default(h.Store.Authority!) with { Revision = new(2) },
        };
        var validate = () => h.Policy.ValidateAsync(receipt, Token);
        await validate.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public void BindingsAreDistinctPerToolAndDestination()
    {
        var bindings = ScreenTools.Descriptors.SelectMany(descriptor => Enum.GetValues<ModelProviderIdentity>()
            .Select(provider => (descriptor.Id, Binding: ScreenToolPermissionPolicy.CreateBinding(descriptor.Id, provider))))
            .ToArray();
        bindings.Select(item => item.Binding).Should().OnlyHaveUniqueItems()
            .And.HaveCount(ScreenTools.Descriptors.Count * Enum.GetValues<ModelProviderIdentity>().Length)
            .And.NotContain(ClipboardPermissionSourceUsePolicy.CreateReadBinding());
        bindings.Should().OnlyContain(item => item.Binding.ActionId == ScreenTools.GrantActionId(item.Id)
            && item.Binding.SourcePartition == "builtin" && item.Binding.SkillId == "screen"
            && item.Binding.Target!.Kind == PermissionGrantArtifactKind.Tool
            && item.Binding.Target.Scope == CustomizationScope.BuiltIn);
        ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Capture, ModelProviderIdentity.Ollama)
            .Should().Be(ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Capture, ModelProviderIdentity.Ollama));
    }

    [Fact]
    public void UnknownToolOrDestinationCannotCreateABinding()
    {
        var destination = () => ScreenToolPermissionPolicy.CreateBinding(ScreenTools.Capture, (ModelProviderIdentity)99);
        destination.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("destination");
        var tool = () => ScreenToolPermissionPolicy.CreateBinding("clipboard.read", ModelProviderIdentity.Ollama);
        tool.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [MemberData(nameof(ToolDestinations))]
    public void DescriptionRecoversTheExactToolAndDestination(string tool, ModelProviderIdentity destination)
    {
        ScreenToolPermissionPolicy.TryDescribe(ScreenToolPermissionPolicy.CreateBinding(tool, destination),
            out var described, out var provider).Should().BeTrue();
        described.Should().Be(tool);
        provider.Should().Be(destination);
    }

    [Fact]
    public void ForeignBindingsAreNotDescribedAsScreenTools()
    {
        ScreenToolPermissionPolicy.TryDescribe(ClipboardPermissionSourceUsePolicy.CreateReadBinding(),
            out var tool, out var destination).Should().BeFalse();
        tool.Should().BeEmpty();
        destination.Should().Be(default);
        var missing = () => ScreenToolPermissionPolicy.TryDescribe(null!, out _, out _);
        missing.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void PresenterBindingRequiresAPresenter()
    {
        using var h = new ScreenToolHarness(bindPresenter: false);
        var bind = () => h.Policy.BindPresenter(null!);
        bind.Should().Throw<ArgumentNullException>();
    }
}
