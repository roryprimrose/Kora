using AwesomeAssertions;

using Kora.Application.Catalogues;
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
using Kora.Core.Artifacts;
using Kora.Core.Commands;
using Kora.Core.Context;
using Kora.Core.Maintenance;
using Kora.Core.Network.ExternalBrowser;
using Kora.Core.Voice;

using ActionTargetKind = Kora.Core.Actions.ActionDescriptor.Target;

namespace Kora.Application.UnitTests.Catalogues;

public sealed class VoiceActionCatalogueTests
{
    [Fact]
    public void Mapping_projection_excludes_authority_and_only_renders_complete_existing_review_aliases()
    {
        var aliases = VoiceActionCatalogue.MappingAliases;
        aliases.Should().NotBeEmpty().And.OnlyHaveUniqueItems();
        aliases.Should().Contain(new VoiceActionCatalogue.MappingAlias("presentation.find", "find next match"));
        aliases.Should().NotContain(item => item.Alias.Contains("confirm", StringComparison.OrdinalIgnoreCase)
            || item.Alias.Contains("cancel", StringComparison.OrdinalIgnoreCase)
            || item.ActionId.StartsWith("approvals.", StringComparison.Ordinal)
            || item.ActionId.StartsWith("decisions.", StringComparison.Ordinal)
            || item.ActionId.StartsWith("questions.", StringComparison.Ordinal)
            || item.ActionId.StartsWith("providers.", StringComparison.Ordinal)
            || item.ActionId.StartsWith("session_metadata.", StringComparison.Ordinal));
        foreach (var alias in aliases)
        {
            VoiceActionCatalogue.Descriptors.Single(item => string.Equals(item.Id, alias.ActionId, StringComparison.Ordinal))
                .Aliases.Should().Contain(alias.Alias);
            VoiceActionCatalogue.IsMappingAlias(alias.ActionId, alias.Alias).Should().BeTrue();
        }
        VoiceActionCatalogue.IsMappingAlias("presentation.find", "find text").Should().BeFalse();
        VoiceActionCatalogue.IsMappingAlias("presentation.find", "not a find command").Should().BeFalse();
        VoiceActionCatalogue.IsMappingAlias("settings.propose_change", "confirm response mode change").Should().BeFalse();
        VoiceActionCatalogue.IsMappingAlias("decisions.answer", "approve once").Should().BeFalse();
        VoiceActionCatalogue.IsMappingAlias("unknown", "find next match").Should().BeFalse();
    }

    private static readonly IReadOnlyDictionary<string, Func<string, bool>> Parsers =
        new Dictionary<string, Func<string, bool>>(StringComparer.Ordinal)
        {
            [nameof(SpokenApprovalReply)] = text => SpokenApprovalReply.Parse(text, "Kora") is not null,
            [nameof(WaitingDecisionVoiceCommand)] = text => WaitingDecisionVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(QuestionVoiceCommand)] = text => QuestionVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(PromptFormVoiceCommand)] = text => PromptFormVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(NoticeVoiceCommand)] = text => NoticeVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(GrantVoiceCommand)] = text => GrantVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(AnswerReviewVoiceCommand)] = text => AnswerReviewVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(ModelMemoryProposalVoiceCommand)] = text => ModelMemoryProposalVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(ProviderHandoffVoiceCommand)] = text => ProviderHandoffVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(SessionMetadataSearchVoiceCommand)] = text => SessionMetadataSearchVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(WorkspaceSurfaceCommand)] = text => WorkspaceSurfaceCommand.Parse(text, "Kora") is not null,
            [nameof(SurfaceVisibilityCommand)] = text => SurfaceVisibilityCommand.Parse(text, "Kora") is not null,
            [nameof(ClipboardQuestionVoiceCommand)] = text => ClipboardQuestionVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(LiteralFindVoiceCommand)] = text => LiteralFindVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(DetailCopyVoiceCommand)] = text => DetailCopyVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(PickerOpenerCommand)] = text => PickerOpenerCommand.Parse(
                ArtifactCommandRouter.RemoveActivationPrefix(text, "Kora").ToLowerInvariant()) is not null,
            [nameof(LocalFileCommand)] = text => LocalFileCommand.Parse(
                ArtifactCommandRouter.RemoveActivationPrefix(text, "Kora").ToLowerInvariant()) is not null,
            [nameof(MicrophoneVoiceCommand)] = text => MicrophoneVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(MaintenanceCommandParser)] = text => MaintenanceCommandParser.Parse(text, "Kora") is not null,
            [nameof(ExternalBrowserVoiceCommand)] = text => ExternalBrowserVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(AttachmentCataloguePreparationCommand)] = text => AttachmentCataloguePreparationCommand.Parse(text, "Kora") is not null,
            [nameof(SpeechInputCommand)] = text => SpeechInputCommand.Parse(text, "Kora") is not null,
            [nameof(RegisteredSettingUndoCommand)] = text => RegisteredSettingUndoCommand.Parse(text, "Kora") is not null,
            [nameof(RegisteredSettingSuggestionCommand)] = text => RegisteredSettingSuggestionCommand.Parse(text, "Kora") is not null
                || RegisteredSettingSuggestionCommand.ParseResponseTimeout(text, "Kora") is not null
                || RegisteredSettingSuggestionCommand.ParseSetting(text, "Kora") is not null,
            [nameof(InCallFeedbackCommand)] = text => InCallFeedbackCommand.Parse(text, "Kora") is not null,
            [nameof(SkillReviewCommand)] = text => SkillReviewCommand.Parse(text, "Kora") is not null,
            [nameof(OwnedSkillAuthoringCommand)] = text => OwnedSkillAuthoringCommand.Parse(text, "Kora") is not null,
            [nameof(NamedSkillCommand)] = text => NamedSkillCommand.Parse(text, "Kora") is not null,
            [nameof(AgentProfileAuthoringCommand)] = text => AgentRunCommand.Parse(text, "Kora")?.Authoring is not null,
            [nameof(CustomizationCommand)] = text => CustomizationCommand.Parse(text, "Kora") is not null,
            [nameof(CustomizationDiscoveryCommand)] = text => CustomizationDiscoveryCommand.Parse(text, "Kora") is not null,
            [nameof(McpCommand)] = text => McpCommand.Parse(text, "Kora") is not null,
            [nameof(ExceptionReportVoiceCommand)] = text => ExceptionReportVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(KnowledgeSourceLinkVoiceCommand)] = text => KnowledgeSourceLinkVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(KnowledgeSourceQuestionVoiceCommand)] = text => KnowledgeSourceQuestionVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(KnowledgeSourceManageCommand)] = text => KnowledgeSourceManageCommand.Parse(text, "Kora") is not null,
            [nameof(AssistantReplyVoiceCommand)] = text => AssistantReplyVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(MixedContextVoiceCommand)] = text => MixedContextVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(EvidenceVoiceCommand)] = text => EvidenceVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(AttachmentRemovalVoiceCommand)] = text => AttachmentRemovalVoiceCommand.Parse(text, "Kora") is not null,
            [nameof(SessionCommand)] = text => SessionCommand.Parse(text, "Kora") is not null,
            [nameof(SessionDispositionReviewCommand)] = text => SessionDispositionReviewCommand.Parse(text, "Kora") is not null,
            [nameof(SessionQueueCancellationReviewCommand)] = text => SessionQueueCancellationReviewCommand.Parse(text, "Kora") is not null,
            [nameof(PendingQuestionCommand)] = text => PendingQuestionCommand.Parse(text, "Kora") is not null,
            [nameof(MemoryCommand)] = text => MemoryCommand.Parse(text, "Kora") is not null,
            [nameof(SessionMetadataCommand)] = text => SessionMetadataCommand.Parse(text, "Kora") is not null,
        };

    [Fact]
    public void Every_existing_phrase_has_one_descriptor_and_only_its_declared_parser_claims_it()
    {
        using var assertions = new AwesomeAssertions.Execution.AssertionScope();
        var aliases = VoiceActionCatalogue.Descriptors.SelectMany(descriptor =>
            descriptor.Aliases.Select(alias => (Descriptor: descriptor, Alias: alias))).ToArray();
        aliases.GroupBy(item => item.Alias, StringComparer.OrdinalIgnoreCase).Should().OnlyContain(group => group.Count() == 1);
        foreach (var (descriptor, alias) in aliases)
        {
            var claims = Parsers.Where(parser => parser.Value("Kora, " + alias)).Select(parser => parser.Key).ToArray();
            if (string.Equals(alias, "session queue cancellation help", StringComparison.Ordinal))
            {
                descriptor.PendingReason.Should().NotBeNullOrWhiteSpace();
                claims.Should().BeEquivalentTo([nameof(SessionCommand), nameof(SessionQueueCancellationReviewCommand)]);
            }
            else if (string.Equals(alias, "show MCP servers", StringComparison.OrdinalIgnoreCase))
            {
                descriptor.PendingReason.Should().NotBeNullOrWhiteSpace();
                claims.Should().BeEquivalentTo([nameof(WorkspaceSurfaceCommand), nameof(CustomizationCommand)]);
            }
            else if (WorkspaceSurfaceCommand.Parse(alias, "Kora")?.Target == WorkspaceSurfaceTarget.NamedConversationChoice)
            {
                descriptor.PendingReason.Should().NotBeNullOrWhiteSpace();
                claims.Should().BeEquivalentTo([nameof(WorkspaceSurfaceCommand), nameof(SessionCommand)]);
                SessionCommand.Parse("Kora, " + alias, "Kora")!.Operation.Should().Be(SessionCommandOperation.Invalid,
                    "the conversation-search family reserves the prefix but does not execute this choice");
            }
            else if (string.Equals(descriptor.Id, "session_metadata.confirm_disclosure", StringComparison.Ordinal))
            {
                descriptor.PendingReason.Should().NotBeNullOrWhiteSpace();
                claims.Should().BeEmpty("the exact disclosure reply is consumed by a different host workflow");
            }
            else
            {
                claims.Should().Equal([descriptor.OwningParser], because: $"{alias} must retain its existing single parser");
            }
        }
    }

    [Fact]
    public void Inventory_covers_the_phrase_sources_without_turning_templates_or_live_options_into_aliases()
    {
        IEnumerable<string>[] sources =
        [
            SpokenApprovalReply.FixedPhrases, SpokenApprovalReply.ExplanationPhrases,
            WaitingDecisionVoiceCommand.FixedPhrases,
            QuestionVoiceCommand.FixedPhrases, PromptFormVoiceCommand.FixedPhrases, NoticeVoiceCommand.FixedPhrases,
            GrantVoiceCommand.FixedPhrases, AnswerReviewVoiceCommand.FixedPhrases, ModelMemoryProposalVoiceCommand.FixedPhrases,
            ProviderHandoffVoiceCommand.FixedPhrases,
            SessionMetadataSearchVoiceCommand.FixedPhrases, WorkspaceSurfaceCommand.FixedPhrases, SurfaceVisibilityCommand.FixedPhrases,
            ClipboardQuestionVoiceCommand.FixedPhrases, LiteralFindVoiceCommand.FixedPhrases, DetailCopyVoiceCommand.FixedPhrases,
            PickerOpenerCommand.FixedPhrases, LocalFileCommand.FixedPhrases, MicrophoneVoiceCommand.FixedPhrases,
            MaintenanceCommandParser.FixedPhrases, ExternalBrowserVoiceCommand.FixedPhrases,
            AttachmentCataloguePreparationCommand.DiscoveryPhrases, SpeechInputCommand.FixedPhrases,
            RegisteredSettingUndoCommand.FixedPhrases, RegisteredSettingSuggestionCommand.FixedPhrases,
            RegisteredSettingSuggestionCommand.ResponseTimeoutPhrases, RegisteredSettingSuggestionCommand.SettingPhrases,
            InCallFeedbackCommand.FixedPhrases, SkillReviewCommand.FixedPhrases, SkillReviewCommand.DiscoveryPhrases,
            OwnedSkillAuthoringCommand.FixedPhrases, NamedSkillCommand.FixedPhrases, AgentProfileAuthoringCommand.FixedPhrases,
            CustomizationCommand.FixedPhrases, CustomizationCommand.DecisionPhrases, CustomizationDiscoveryCommand.FixedPhrases,
            McpCommand.FixedPhrases, ExceptionReportVoiceCommand.FixedPhrases, KnowledgeSourceLinkVoiceCommand.FixedPhrases,
            KnowledgeSourceQuestionVoiceCommand.FixedPhrases, KnowledgeSourceManageCommand.DiscoveryPhrases,
            AssistantReplyVoiceCommand.FixedPhrases, MixedContextVoiceCommand.FixedPhrases, EvidenceVoiceCommand.FixedPhrases,
            AttachmentRemovalVoiceCommand.FixedPhrases, SessionCommand.DiscoveryPhrases, MemoryCommand.DiscoveryPhrases,
            [SessionMetadataCommand.Phrase, SessionMetadataCommand.ConfirmPhrase, SessionMetadataCommand.CancelPhrase],
        ];
        var descriptors = VoiceActionCatalogue.Descriptors;
        descriptors.SelectMany(item => item.Aliases).Should().BeEquivalentTo(
            sources.SelectMany(source => source).Distinct(StringComparer.OrdinalIgnoreCase));
        descriptors.Single(item => string.Equals(item.Id, "presentation.navigate", StringComparison.Ordinal)).Aliases.Should().BeSameAs(WorkspaceSurfaceCommand.FixedPhrases);
        descriptors.Single(item => string.Equals(item.Id, "context.review_mixed", StringComparison.Ordinal)).Aliases.Should().BeSameAs(MixedContextVoiceCommand.FixedPhrases);
        descriptors.Single(item => string.Equals(item.Id, "evidence.search", StringComparison.Ordinal)).Aliases.Should().BeSameAs(EvidenceVoiceCommand.FixedPhrases);
        foreach (var id in new[] { "requests.prepare", "sessions.review_disposition", "queue.review_cancel_set", "questions.get_pending" })
        {
            var descriptor = descriptors.Single(item => string.Equals(item.Id, id, StringComparison.Ordinal));
            descriptor.Aliases.Should().BeEmpty();
            descriptor.Templates.Should().NotBeEmpty();
        }
        var answers = descriptors.Single(item => string.Equals(item.Id, "questions.answer", StringComparison.Ordinal));
        answers.Aliases.Should().BeEmpty();
        answers.PendingReason.Should().Contain("QuestionSpec");
        descriptors.Single(item => string.Equals(item.Id, "customizations.answer_decision", StringComparison.Ordinal)).PendingReason.Should().NotBeNullOrWhiteSpace();
    }

    private static readonly string[] StableIds =
    [
            "decisions.answer", "decisions.choose_waiting", "approvals.explain", "questions.control", "prompts.review_submit", "notices.manage",
            "approvals.revoke", "file_access.review_remove", "answers.mark_reviewed", "memory.review_proposal", "providers.review_handoff", "work_metadata.search", "session_lists.search",
            "presentation.navigate", "clipboard.review_question", "presentation.visibility", "presentation.find", "clipboard.review_copy", "pickers.open",
            "files.review", "microphone.select", "maintenance.review", "browser.review_open", "attachments.search",
            "speech_components.review_change", "settings.undo", "settings.propose_change", "calls.review_setting",
            "runtime.review_setup", "skills.review_authoring", "skills.prepare_invocation", "agents.review_save",
            "customizations.manage", "customizations.answer_decision", "discovery.review_skill", "mcp_capabilities.propose_set",
            "diagnostics.review_issue", "knowledge_sources.review_link", "knowledge_sources.review_question", "knowledge_sources.manage",
            "context.review_reply", "context.review_mixed", "evidence.search", "attachments.review_remove", "sessions.manage",
            "requests.prepare", "sessions.review_disposition", "queue.review_cancel_set", "questions.get_pending",
            "memory.review", "session_metadata.review", "session_metadata.confirm_disclosure", "questions.answer",
    ];

    [Fact]
    public void Stable_inventory_ids_targets_and_host_only_lanes_cannot_become_model_exposure()
    {
        var descriptors = VoiceActionCatalogue.Descriptors;
        descriptors.Select(item => item.Id).Should().BeEquivalentTo(StableIds);
        descriptors.Select(item => item.Id).Should().OnlyHaveUniqueItems();
        foreach (var descriptor in descriptors)
        {
            descriptor.CallerLanes.Should().Be(ActionLanes.UserVoice |
                (descriptor.Id is "file_access.review_remove" ? ActionLanes.UserClick : ActionLanes.UserText));
            if (descriptor.Id is "file_access.review_remove")
            {
                ActionModelAdmission.CanRequest(descriptor).Should().BeFalse();
                VoiceActionCatalogue.MappingAliases.Should().NotContain(alias => alias.ActionId == descriptor.Id);
            }
            descriptor.CallerLanes.HasFlag(ActionLanes.Model).Should().BeFalse(descriptor.Id);
            descriptor.TargetKind.Should().NotBe(ActionTargetKind.None);
            Enum.IsDefined(descriptor.RiskClass).Should().BeTrue(descriptor.Id);
            descriptor.OwningHandler.Should().NotBeNullOrWhiteSpace(descriptor.Id);
            descriptor.OwningParser.Should().NotBeNullOrWhiteSpace(descriptor.Id);
            var widen = () => new ActionDescriptor(descriptor.Id, descriptor.TargetKind,
                descriptor.CallerLanes | ActionLanes.Model, descriptor.RiskClass,
                descriptor.OwningHandler, descriptor.OwningParser, descriptor.Aliases);
            widen.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("callerLanes");
        }
    }
}
