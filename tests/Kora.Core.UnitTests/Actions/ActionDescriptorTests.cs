using AwesomeAssertions;

using Kora.Core.Actions;

using ActionTargetKind = Kora.Core.Actions.ActionDescriptor.Target;

namespace Kora.Core.UnitTests.Actions;

public sealed class ActionDescriptorTests
{
    [Theory]
    [InlineData(ActionLanes.None)]
    [InlineData(ActionLanes.Model)]
    [InlineData(ActionLanes.UserVoice | ActionLanes.Model)]
    [InlineData((ActionLanes)16)]
    public void Inventory_cannot_admit_model_unknown_or_absent_caller_lanes(ActionLanes lanes)
    {
        foreach (var risk in Enum.GetValues<ActionRiskClass>())
        {
            var create = () => new ActionDescriptor("decisions.answer", ActionTargetKind.PendingDecision,
                lanes, risk, "host", "parser", []);
            create.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("callerLanes");
        }
    }

    [Fact]
    public void User_metadata_retains_alias_owner_and_target_without_creating_a_dispatch_path()
    {
        IReadOnlyList<string> aliases = ["approve once"];
        var descriptor = new ActionDescriptor("decisions.answer", ActionTargetKind.PendingDecision,
            ActionLanes.UserClick | ActionLanes.UserVoice | ActionLanes.UserText,
            ActionRiskClass.IndependentMandatoryWorkflow, "host", "parser", aliases);
        descriptor.Aliases.Should().BeSameAs(aliases);
        descriptor.Templates.Should().BeEmpty();
        descriptor.PendingReason.Should().BeNull();
        var pending = descriptor with { PendingReason = "current question required", Templates = ["<offered option>"] };
        pending.CallerLanes.Should().Be(descriptor.CallerLanes);
        pending.TargetKind.Should().Be(ActionTargetKind.PendingDecision);
        pending.RiskClass.Should().Be(ActionRiskClass.IndependentMandatoryWorkflow);
        pending.OwningHandler.Should().Be("host");
        pending.OwningParser.Should().Be("parser");
        pending.Id.Should().Be("decisions.answer");
        pending.Templates.Should().Equal("<offered option>");
        pending.PendingReason.Should().Be("current question required");
        descriptor.PendingReason.Should().BeNull();
    }
}
