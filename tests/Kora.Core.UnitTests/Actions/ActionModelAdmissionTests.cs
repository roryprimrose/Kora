using AwesomeAssertions;
using Kora.Core.Actions;

namespace Kora.Core.UnitTests.Actions;

public sealed class ActionModelAdmissionTests
{
    [Theory]
    [InlineData("decisions.answer")]
    [InlineData("questions.answer")]
    [InlineData("approvals.revoke")]
    [InlineData("customizations.answer_decision")]
    [InlineData("session_metadata.confirm_disclosure")]
    [InlineData("microphone.select")]
    [InlineData("microphone.consent")]
    [InlineData("sessions.review_disposition")]
    [InlineData("maintenance.review")]
    [InlineData("maintenance.check")]
    [InlineData("credentials.read")]
    [InlineData("leases.release")]
    [InlineData("dispatch.mint_token")]
    [InlineData("risk.assign")]
    [InlineData("receipts.forge")]
    [InlineData("execution.shell")]
    [InlineData("ownership.handoff")]
    [InlineData("speaker.enroll")]
    [InlineData("future.unknown")]
    public void Host_only_and_unknown_actions_cannot_be_requested_even_with_low_risk_metadata(string id)
    {
        ActionModelAdmission.IsHostOnly(id).Should().BeTrue();
        ActionModelAdmission.CanRequest(Describe(id, ActionRiskClass.NavigationOrStop)).Should().BeFalse();
    }

    [Theory]
    [InlineData("presentation.navigate", ActionRiskClass.NavigationOrStop)]
    [InlineData("presentation.find", ActionRiskClass.NavigationOrStop)]
    [InlineData("settings.propose_change", ActionRiskClass.ReadDisclosureOrMutation)]
    public void Only_known_workflow_requests_with_current_non_pending_metadata_are_admitted(string id, ActionRiskClass risk)
    {
        var descriptor = Describe(id, risk);
        ActionModelAdmission.IsHostOnly(id).Should().BeFalse();
        ActionModelAdmission.CanRequest(descriptor).Should().BeTrue();
        ActionModelAdmission.CanRequest(descriptor with { PendingReason = "unresolved route" }).Should().BeFalse();
    }

    [Theory]
    [InlineData(ActionRiskClass.IndependentMandatoryWorkflow)]
    [InlineData(ActionRiskClass.DestructiveOrAuthorityChange)]
    [InlineData((ActionRiskClass)999)]
    public void Known_ids_do_not_override_protected_or_unknown_risk(ActionRiskClass risk) =>
        ActionModelAdmission.CanRequest(Describe("presentation.find", risk)).Should().BeFalse();

    [Fact]
    public void Missing_descriptor_is_not_admission() => ActionModelAdmission.CanRequest(null).Should().BeFalse();

    private static ActionDescriptor Describe(string id, ActionRiskClass risk) =>
        new(id, ActionDescriptor.Target.FocusedSurface, ActionLanes.UserClick, risk, "host", "parser", []);
}
