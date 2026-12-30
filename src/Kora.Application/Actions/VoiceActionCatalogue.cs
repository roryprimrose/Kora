using Kora.Application.Agents;
using Kora.Application.Configuration;
using Kora.Application.Configuration.RegisteredSettings;
using Kora.Application.Definitions;
using Kora.Application.Diagnostics;
using Kora.Application.KnowledgeSources;
using Kora.Application.Mcp;
using Kora.Application.Skills;
using Kora.Application.Tools;
using Kora.Core.Actions;
using Kora.Core.Commands;
using Kora.Core.Context;
using Kora.Core.Maintenance;
using Kora.Core.Network.ExternalBrowser;
using Kora.Core.Voice;

using Risk = Kora.Core.Actions.ActionRiskClass;
using Target = Kora.Core.Actions.ActionDescriptor.Target;

namespace Kora.Application.Catalogues;

/// <summary>Existing parser/handler families only; no dispatch or model registration.</summary>
public static class VoiceActionCatalogue
{
    private const string ViewModel = "Kora.Application.ViewModels.MainViewModel";
    private const string Sessions = "Kora.SessionsWindowController";

    public sealed record MappingAlias(string ActionId, string Alias);

    /// <summary>Closed, non-decision aliases only. Inventory membership is not model eligibility.</summary>
    public static IReadOnlyList<MappingAlias> MappingAliases => Descriptors
        .Where(ActionModelAdmission.CanRequest)
        .SelectMany(descriptor => descriptor.Aliases
            .Where(alias => IsMappingAlias(descriptor.Id, alias))
            .Select(alias => new MappingAlias(descriptor.Id, alias)))
        .ToArray();

    public static bool IsMappingAlias(string actionId, string alias) => actionId switch
    {
        "presentation.find" => LiteralFindVoiceCommand.Parse(alias, "Kora")?.Action is not null,
        "settings.propose_change" => RegisteredSettingSuggestionCommand.Parse(alias, "Kora")
                == RegisteredSettingSuggestionOperation.Review
            || RegisteredSettingSuggestionCommand.ParseResponseTimeout(alias, "Kora")
                == RegisteredSettingSuggestionOperation.Review
            || RegisteredSettingSuggestionCommand.ParseSetting(alias, "Kora")?.Operation
                == RegisteredSettingSuggestionOperation.Review,
        _ => false,
    };

    public static IReadOnlyList<ActionDescriptor> Descriptors { get; } = Array.AsReadOnly(new[]
    {
        Describe("decisions.answer", Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(SpokenApprovalReply), SpokenApprovalReply.FixedPhrases),
        Describe("decisions.choose_waiting", Target.NumberedSnapshot | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(WaitingDecisionVoiceCommand), WaitingDecisionVoiceCommand.FixedPhrases,
            WaitingDecisionVoiceCommand.SelectionSyntax),
        Describe("approvals.explain", Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(SpokenApprovalReply), SpokenApprovalReply.ExplanationPhrases),
        Describe("questions.control", Target.FocusedSurface | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(QuestionVoiceCommand), QuestionVoiceCommand.FixedPhrases),
        Describe("prompts.review_submit", Target.FocusedSurface | Target.NumberedSnapshot, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(PromptFormVoiceCommand), PromptFormVoiceCommand.FixedPhrases),
        Describe("notices.manage", Target.NumberedSnapshot | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(NoticeVoiceCommand), NoticeVoiceCommand.FixedPhrases),
        Describe("approvals.revoke", Target.ExactId | Target.PendingDecision, Risk.DestructiveOrAuthorityChange,
            ViewModel, nameof(GrantVoiceCommand), GrantVoiceCommand.FixedPhrases.Except(GrantVoiceCommand.FileAccessPhrases, StringComparer.Ordinal).ToArray()),
        new ActionDescriptor("file_access.review_remove", Target.FocusedSurface | Target.NumberedSnapshot | Target.PendingDecision,
            ActionLanes.UserClick | ActionLanes.UserVoice, Risk.DestructiveOrAuthorityChange,
            ViewModel, nameof(GrantVoiceCommand), GrantVoiceCommand.FileAccessPhrases),
        Describe("answers.mark_reviewed", Target.FocusedSurface, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(AnswerReviewVoiceCommand), AnswerReviewVoiceCommand.FixedPhrases),
        Describe("memory.review_proposal", Target.NumberedSnapshot | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(ModelMemoryProposalVoiceCommand), ModelMemoryProposalVoiceCommand.FixedPhrases),
        Describe("providers.review_handoff", Target.SelectedSession | Target.NumberedSnapshot | Target.PendingDecision,
            Risk.DestructiveOrAuthorityChange, ViewModel, nameof(ProviderHandoffVoiceCommand),
            ProviderHandoffVoiceCommand.FixedPhrases, ProviderHandoffVoiceCommand.RemovalSyntax),
        Describe("work_metadata.search", Target.FocusedSurface, Risk.NavigationOrStop,
            ViewModel, nameof(SessionMetadataSearchVoiceCommand),
            SessionMetadataSearchVoiceCommand.FixedPhrases.Where(phrase =>
                SessionMetadataSearchVoiceCommand.Parse(phrase, "Kora")!.Target == SessionMetadataSearchVoiceCommand.Surface.AllWork).ToArray()),
        Describe("session_lists.search", Target.FocusedSurface, Risk.NavigationOrStop,
            "Kora.SessionInteractionView", nameof(SessionMetadataSearchVoiceCommand),
            SessionMetadataSearchVoiceCommand.FixedPhrases.Where(phrase =>
                SessionMetadataSearchVoiceCommand.Parse(phrase, "Kora")!.Target == SessionMetadataSearchVoiceCommand.Surface.SessionList).ToArray()),
        Describe("presentation.navigate", Target.FocusedSurface | Target.SelectedSession | Target.NumberedSnapshot,
            Risk.NavigationOrStop, ViewModel, nameof(WorkspaceSurfaceCommand), WorkspaceSurfaceCommand.FixedPhrases) with
        { PendingReason = "Existing show MCP servers overlaps CustomizationCommand; conversation choices also receive a reserved-family Invalid from SessionCommand. Dispatch precedence is unchanged." },
        Describe("clipboard.review_question", Target.FocusedSurface | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(ClipboardQuestionVoiceCommand), ClipboardQuestionVoiceCommand.FixedPhrases),
        Describe(Kora.Core.Tools.SurfaceVisibilityTool.Id, Target.Application, Risk.NavigationOrStop,
            ViewModel, nameof(SurfaceVisibilityCommand), SurfaceVisibilityCommand.FixedPhrases),
        Describe("presentation.find", Target.FocusedSurface, Risk.NavigationOrStop,
            ViewModel, nameof(LiteralFindVoiceCommand), LiteralFindVoiceCommand.FixedPhrases),
        Describe("clipboard.review_copy", Target.FocusedSurface | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(DetailCopyVoiceCommand), DetailCopyVoiceCommand.FixedPhrases),
        Describe("pickers.open", Target.Application, Risk.NavigationOrStop,
            ViewModel, nameof(PickerOpenerCommand), PickerOpenerCommand.FixedPhrases.ToArray()),
        Describe("files.review", Target.FocusedSurface | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(LocalFileCommand), LocalFileCommand.FixedPhrases.ToArray()),
        Describe("microphone.select", Target.Application | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(MicrophoneVoiceCommand), MicrophoneVoiceCommand.FixedPhrases, MicrophoneVoiceCommand.SelectionPrefix),
        Describe("maintenance.review", Target.Application | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(MaintenanceCommandParser), MaintenanceCommandParser.FixedPhrases, MaintenanceCommandParser.Syntax),
        Describe("browser.review_open", Target.FocusedSurface | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(ExternalBrowserVoiceCommand), ExternalBrowserVoiceCommand.FixedPhrases),
        Describe("attachments.search", Target.ExactId | Target.SelectedSession, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(AttachmentCataloguePreparationCommand), AttachmentCataloguePreparationCommand.DiscoveryPhrases,
            AttachmentCataloguePreparationCommand.Syntax),
        Describe("speech_components.review_change", Target.Application | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(SpeechInputCommand), SpeechInputCommand.FixedPhrases, SpeechInputCommand.Syntax, SpeechInputCommand.ComponentSyntax),
        Describe("settings.undo", Target.Application | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(RegisteredSettingUndoCommand), RegisteredSettingUndoCommand.FixedPhrases),
        Describe("settings.propose_change", Target.Application | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(RegisteredSettingSuggestionCommand),
            RegisteredSettingSuggestionCommand.FixedPhrases.Concat(RegisteredSettingSuggestionCommand.ResponseTimeoutPhrases)
                .Concat(RegisteredSettingSuggestionCommand.SettingPhrases).ToArray()),
        Describe("calls.review_setting", Target.Application | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(InCallFeedbackCommand), InCallFeedbackCommand.FixedPhrases),
        Describe("runtime.review_setup", Target.Application | Target.NumberedSnapshot | Target.PendingDecision,
            Risk.IndependentMandatoryWorkflow, ViewModel, nameof(SkillReviewCommand),
            SkillReviewCommand.FixedPhrases.Concat(SkillReviewCommand.DiscoveryPhrases).ToArray(), SkillReviewCommand.Syntax),
        Describe("skills.review_authoring", Target.FocusedSurface | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            "Kora.OwnedSkillEditorController", nameof(OwnedSkillAuthoringCommand), OwnedSkillAuthoringCommand.FixedPhrases,
            OwnedSkillAuthoringCommand.Syntax, ObservationWorkflowCommand.Syntax),
        Describe("skills.prepare_invocation", Target.NumberedSnapshot | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(NamedSkillCommand), NamedSkillCommand.FixedPhrases),
        Describe("agents.review_save", Target.FocusedSurface | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            "Kora.AgentProfileEditorController", nameof(AgentProfileAuthoringCommand), AgentProfileAuthoringCommand.FixedPhrases),
        Describe("customizations.manage", Target.FocusedSurface | Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            "Kora.CustomizationWindowController", nameof(CustomizationCommand),
            CustomizationCommand.FixedPhrases.Except(WorkspaceSurfaceCommand.FixedPhrases, StringComparer.OrdinalIgnoreCase).ToArray()) with
        { PendingReason = "The shared show MCP servers alias is inventoried once under presentation.navigate; its existing parser overlap remains unresolved." },
        Describe("customizations.answer_decision", Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            "Kora.CustomizationWindowController", nameof(CustomizationCommand), CustomizationCommand.DecisionPhrases) with
        { PendingReason = "Contextual choices require the exact current offered customization decision; parsing is not answer authority." },
        Describe("discovery.review_skill", Target.FocusedSurface | Target.NumberedSnapshot | Target.PendingDecision,
            Risk.IndependentMandatoryWorkflow, ViewModel, nameof(CustomizationDiscoveryCommand), CustomizationDiscoveryCommand.FixedPhrases),
        Describe("mcp_capabilities.propose_set", Target.FocusedSurface | Target.NumberedSnapshot | Target.PendingDecision,
            Risk.DestructiveOrAuthorityChange, ViewModel, nameof(McpCommand), McpCommand.FixedPhrases),
        Describe("diagnostics.review_issue", Target.FocusedSurface | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(ExceptionReportVoiceCommand), ExceptionReportVoiceCommand.FixedPhrases),
        Describe("knowledge_sources.review_link", Target.SelectedSession | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(KnowledgeSourceLinkVoiceCommand), KnowledgeSourceLinkVoiceCommand.FixedPhrases),
        Describe("knowledge_sources.review_question", Target.SelectedSession | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(KnowledgeSourceQuestionVoiceCommand), KnowledgeSourceQuestionVoiceCommand.FixedPhrases),
        Describe("knowledge_sources.manage", Target.FocusedSurface | Target.PendingDecision, Risk.DestructiveOrAuthorityChange,
            ViewModel, nameof(KnowledgeSourceManageCommand), KnowledgeSourceManageCommand.DiscoveryPhrases),
        Describe("context.review_reply", Target.FocusedSurface | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(AssistantReplyVoiceCommand), AssistantReplyVoiceCommand.FixedPhrases),
        Describe("context.review_mixed", Target.SelectedSession | Target.NumberedSnapshot | Target.PendingDecision,
            Risk.ReadDisclosureOrMutation, ViewModel, nameof(MixedContextVoiceCommand), MixedContextVoiceCommand.FixedPhrases),
        Describe("evidence.search", Target.SelectedSession | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(EvidenceVoiceCommand), EvidenceVoiceCommand.FixedPhrases),
        Describe("attachments.review_remove", Target.ExactId | Target.SelectedSession | Target.PendingDecision,
            Risk.DestructiveOrAuthorityChange, ViewModel, nameof(AttachmentRemovalVoiceCommand), AttachmentRemovalVoiceCommand.FixedPhrases),
        Describe("sessions.manage", Target.ExactId | Target.SelectedSession | Target.NumberedSnapshot,
            Risk.IndependentMandatoryWorkflow, ViewModel, nameof(SessionCommand), SessionCommand.DiscoveryPhrases,
            SessionCommand.Syntax, SessionCommand.TaskSyntax, SessionCommand.PermissionSyntax,
            SessionCommand.RetentionSyntax, SessionCommand.ConversationDispatchSyntax, SessionCommand.QueueSyntax,
            SessionCommand.ConversationSearchSyntax) with
        { PendingReason = "The existing queue-cancellation help alias is also claimed by SessionQueueCancellationReviewCommand; dispatch precedence is unchanged." },
        Describe("requests.prepare", Target.FocusedSurface | Target.ExactId | Target.NamedSession | Target.PendingDecision,
            Risk.IndependentMandatoryWorkflow, ViewModel, nameof(SessionCommand), [],
            SessionCommand.ReadableRequestSyntax, SessionCommand.ForegroundRequestSyntax, SessionCommand.SpokenNameRouteSyntax),
        Describe("sessions.review_disposition", Target.ExactId | Target.SelectedSession | Target.PendingDecision,
            Risk.DestructiveOrAuthorityChange, Sessions, nameof(SessionDispositionReviewCommand), [],
            SessionDispositionReviewCommand.Syntax, SessionDispositionReviewCommand.SelectedSyntax,
            SessionDispositionReviewCommand.StopAndDeleteSyntax, SessionDispositionReviewCommand.ConfirmSyntax,
            SessionDispositionReviewCommand.ConfirmStopAndDeleteSyntax, SessionDispositionReviewCommand.RetentionApplySyntax,
            SessionDispositionReviewCommand.ConfirmRetentionApplySyntax),
        Describe("queue.review_cancel_set", Target.ExactId | Target.SelectedSession | Target.NumberedSnapshot | Target.PendingDecision,
            Risk.DestructiveOrAuthorityChange, Sessions, nameof(SessionQueueCancellationReviewCommand), [], SessionQueueCancellationReviewCommand.Syntax),
        Describe("questions.get_pending", Target.ExactId | Target.SelectedSession | Target.NumberedSnapshot,
            Risk.NavigationOrStop, ViewModel, nameof(PendingQuestionCommand), [], PendingQuestionCommand.Help),
        Describe("memory.review", Target.ExactId | Target.SelectedSession | Target.NumberedSnapshot | Target.PendingDecision,
            Risk.IndependentMandatoryWorkflow, ViewModel, nameof(MemoryCommand), MemoryCommand.DiscoveryPhrases, MemoryCommand.Syntax),
        Describe("session_metadata.review", Target.ExactId | Target.PendingDecision, Risk.ReadDisclosureOrMutation,
            ViewModel, nameof(SessionMetadataCommand), [SessionMetadataCommand.Phrase]),
        Describe("session_metadata.confirm_disclosure", Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            ViewModel, nameof(SessionMetadataCommand), [SessionMetadataCommand.ConfirmPhrase, SessionMetadataCommand.CancelPhrase]) with
        { PendingReason = "Exact pending-disclosure replies are consumed by the host reply workflow, not SessionMetadataCommand.Parse." },
        Describe("questions.answer", Target.PendingDecision, Risk.IndependentMandatoryWorkflow,
            "Kora.Application.Interaction.HostQuestionVoiceReplyService", "QuestionVoiceAnswer", []) with
        { PendingReason = "Question/form options and routing send/cancel labels come from the current host-held QuestionSpec, not global aliases." },
    });

    private static ActionDescriptor Describe(string id, Target target, Risk risk, string handler,
        string parser, IReadOnlyList<string> aliases, params string[] templates) =>
        new(id, target, ActionLanes.UserVoice | ActionLanes.UserText, risk, handler, parser, aliases)
        { Templates = Array.AsReadOnly(templates) };
}
