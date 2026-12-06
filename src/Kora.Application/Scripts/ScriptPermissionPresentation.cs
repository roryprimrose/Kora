using Kora.Application.Interaction;
using Kora.Core.Interaction;

namespace Kora.Application.Scripts;

/// <summary>The question shown, if any, and the decision that ended it.</summary>
public sealed record ScriptPermissionPresentation(HostQuestionRecord? Presented, HostInteractionDecision Decision,
    SpokenApprovalReadback? Readback = null);
