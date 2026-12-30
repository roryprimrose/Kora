# Unified Action Catalogue (PROPOSED)

**Status: the broader migration remains PROPOSED.** [D-015](Decision_Register.md#d-015-unified-action-catalogue-proposed) records this proposal. The bounded D35/D39 implementation described below does not establish delivery or acceptance of the remaining catalogue schemas, risk classes or migration steps.
The [delivered slices](#delivered-bounded-slices), [recorded answers](#open-questions-for-the-user) and [remaining follow-ups](#remaining-follow-ups) show where this proposal now stands.

## Outcome and boundary

The proposed complete interaction is: user says, types or clicks an action; Kora resolves one exact target, presents the appropriate readback/review, accepts any required separate decision, executes the existing admitted operation and reports its actual outcome. A model may propose an action, but cannot supply the user's decision.

The concrete scenario is "cancel the selected pending tasks": resolve a numbered queue snapshot, read back its scope without task bodies, separately confirm that exact set, cancel only those entries and report the result. Voice, text and click would share this operation, rather than acquire separate effect handlers.

This belongs in the host because targeting, original-user authority, privacy, confirmation and audit cross UI/tool boundaries. It extends the existing [action-exposure rule](Commands_Tools_And_Skills.md#L415), not a new general automation product. It does not expose every private helper or make an extension, MCP server or model an authority.

Every **Kora-owned UI action** would have a catalogue entry, including navigation and explicit unavailable/channel-restricted entries. Catalogue membership would not imply model exposure, a network MCP endpoint, a public SDK, runtime availability or permission. The [existing model catalogue](Internal_Model_Tools.md#L748) remains authoritative for model exclusions.

## Proposed action and invocation model

| Descriptor field | Proposed meaning |
|---|---|
| Stable ID and schema version | One semantic action, strict typed arguments/results; reject unknown IDs, fields and invalid enum/range values. Names below are illustrative, not new runtime registrations. |
| Caller lanes | `user-click`, `user-voice`, `user-text`, `model`, each explicitly allowed or refused with a reason. Model M/E restrictions remain an additional, independent dimension, not aliases for user channels. |
| Target contract | Exact identity or a host-issued selection/snapshot reference with expected revision, permitted scope and expiry. No pointer coordinates, arbitrary handler name, executable path or caller-chosen authority. |
| Effects and risk | Host-owned effects/resources, disclosure destinations and mandatory constraints; model descriptions never select risk or policy. |
| Review and confirmation | Typed readback policy, required separate decision, offered scopes, eligibility and currentness rules; only the host issues/consumes a pending decision reference. |
| Execution and result | One admitted handler; bounded `completed`, `pending-decision`, `denied`, `unavailable`, `stale`, `cancelled`, `failed` or `unknown` result. Opening/filling a review is not completion. |
| Availability | Current dependency/channel admission and omission reason. Do not advertise unavailable actions as callable model tools. |

These fields refine the [shared descriptor contract](Internal_Model_Tools.md#L485). The invocation envelope would be host-created: originating request/session/task, invocation lineage, actual initiating lane/origin, resolved target, causal context, and optional separately admitted answer. Tool arguments cannot set any of those trusted fields.

### Mapping language to requests, not authority

1. A native control would submit typed arguments directly. Existing exact phrases would use deterministic parsing first; neither inference nor paraphrasing is needed for an unambiguous fixed command.
2. Natural-language activated voice uses a separately admitted, bounded interpretation by the foreground session's current model after deterministic commands decline the input. Supply only eligible descriptors; validate its structured proposal exactly. Typed input is unchanged. Unavailable inference keeps the existing message path, never an automatic provider substitution.
3. A model result/tool call would also map to a typed proposal, never a trusted user answer. Tool results, quoted text and history cannot introduce original-user intent. Do not execute arbitrary prose extracted from an answer as a command.
4. Ambiguous action or target would return a host clarification. Do not fuzzy-dispatch unknown IDs or silently choose the nearest session/item.

The current [command router](../src/Kora.Application/ViewModels/MainViewModel.cs) normalizes/matches input beside capability-specific parsers. The bounded implementation re-renders one validated canonical alias through those existing handlers. A later shared typed pipeline remains proposed. Speech capture, activation and transcript admission stay outside action dispatch.

### Implemented bounded D35/D39 interpretation

[NaturalLanguageActionMapper](../src/Kora.Application/Actions/NaturalLanguageActionMapper.cs)
issues one tools-off turn for every unmatched activated-voice utterance with a
current foreground conversation. It uses that session's current admitted model,
including the existing hosted transmission/source-current gates where applicable;
it never substitutes a provider or routes to a background session. The transcript
is unchanged user-request data, not policy or tool instructions.

The [strict proposal parser](../src/Kora.Core/Actions/NaturalLanguageActionProposal.cs)
accepts only the bounded unique-field `match`, `action`, `alias`, `confidence`
protocol. Clear proposals require confidence at least `0.9`, exact membership in
the [closed mapping projection](../src/Kora.Application/Actions/VoiceActionCatalogue.cs)
and a successful parse to the declared action family. The current projection
contains fixed Find controls and settings-review requests, not argument templates,
decision/approval/question/customization answers, metadata confirmations, provider
handoff, confirmation aliases or host-only operations.

The [voice interaction](../src/Kora.Application/ViewModels/MainViewModel.NaturalLanguageActions.cs)
requires content-free spoken readback through existing output/privacy policy,
then exact `confirm interpreted request` or `cancel interpreted request`.
Confirmation is single-use, expires after one minute and rechecks the exact
foreground/source/owner and model profile before dispatch. The existing parser,
handler and any separate action confirmation remain authoritative. Manual replies
require current voice activation; the existing optional automatic reply window
accepts only its two exact phrases.

`none` and model unavailability preserve the existing fallthrough unchanged.
Ambiguous, malformed, unknown or low-confidence proposals ask for clarification
without action dispatch or message submission. Required readback failure refuses
the interpreted action. Mapping and confirmation audit events use the typed
`VoiceCommand` initiator without transcript/model output; generic model machinery
retains its existing audit initiator. The dispatched action links to the mapping
activity. A successful interpretation/confirmation receipt means that boundary
completed, not that the separately governed action succeeded.

[Kora.Tools](../src/Kora.Tools/README.md#L9) remains the home for portable action implementations, one typed action per class with cohesive shared brokers. Core would own portable schemas/rules, Application the pipeline/workflow state, Windows the OS seams, and desktop composition/presentation.
Tools must not reference Application or Avalonia to manipulate a window; injected Core ports bridge those operations ([layer rule](Commands_Tools_And_Skills.md#L464)).

## Proposed central host pipeline

BG-1 exact user replies may resolve an approval or ordinary question in another
Active session only when no foreground target matches. `waiting decisions`
captures a two-minute, content-free numbered snapshot; `choose waiting decision
<number>` selects and reads back without answering. A single eligible decision
of the matching kind needs no selection. Each actual reply speaks the session
prefix and full existing decision readback before exact currentness rechecks and
a single-use, key/revision/channel-bound commit admission. Selection and native
click rules are unchanged; forms, clipboard-read and automatic background reply
windows are excluded. This user-only descriptor is not in the model mapping
projection. See [the interaction](../docs/waiting-questions.md#answer-a-decision-waiting-in-another-conversation).

Implement the following **once**, with typed policy supplied by each action; do not replace domain/store validation with a generic success wrapper.

1. **Admit caller and intent.** Capture host-resolved original-user/model lineage and causal context. Enforce descriptor lanes, unlocked/private/owned instance, microphone consent where applicable and current channel policy before reading sources or invoking an interpreter.
2. **Resolve one exact target.** Reuse the selected-session/selection-epoch pattern, a numbered immutable snapshot, or one exact eligible focused surface. No selection means refuse or clarify, never infer authority from a title or a pointer. Model callers receive only already-admitted opaque references, never "selected" as ambient authority.
3. **Freeze the operation.** Bind arguments, affected set/order, source/content revision, owner, provider/account, policy/call/privacy revisions and expiry. Revalidate after every asynchronous boundary and immediately before commit. Capture handover is only for the exact admitted reply; unrelated generation loss still retires it.
4. **Build the readback.** Use the configured assistant name and host-held target/effect facts. Default to content-free scope, counts, size, destination, consequence and choices. For D16-style scripts/instructions, a bounded interpretation may explain effects/resources/risk while full content remains reviewable on screen; interpretation is not authorization or a substitute for exact binding.
5. **Apply output and call gates.** If privacy/output policy forbids the required readback, refuse the spoken decision and leave eligible native controls. Do not downgrade existing exact-readback requirements: D8 result-continuation contracts remain until explicitly reconciled. No payload, script, question/answer, exception stack or secret enters diagnostics/audit.
6. **Obtain any separate confirmation.** Resolve the current session policy and exact grant semantics through the existing authorization service. Bind one explicit answer to the frozen decision, including offered Once/Session/Always choices. A user command requesting a destructive action is not its confirmation; generic "yes" cannot substitute for an action's exact confirmation.
7. **Commit and execute.** Atomically revalidate mandatory authority/currentness and commit the required decision/admission audit before dispatch through the existing domain owner. A model cannot confirm, mint a grant or manufacture a receipt. Preserve cancellation joins, independent retention and truthful unknown-effect handling; never automatically replay an uncertain write.
8. **Present and correlate.** Apply result-egress and speech policy independently of execution success. Record requested/terminal outcome and actual answer channel. Deferred recovery/reload/fan-out uses captured `ActivityLink`s, not fabricated parents or fresh `LocalUi` roots.

Target/currentness precedents are the [selected resolver](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedTarget.cs#L9) and [numbered memory snapshot](../src/Kora.Application/ViewModels/MainViewModel.MemorySelectedVoice.cs#L14).
The [focused metadata target](../src/Kora.Application/ViewModels/MainViewModel.SessionMetadataSearchVoice.cs#L60) and [queue review](../src/Kora.Application/Hosting/SessionQueueService.Cancellation.cs#L11) add surface/set binding. Consolidate these patterns, not remove their checks.

Readback precedents include [script interpretation #1162](https://github.com/roryprimrose/Kora/pull/1162), [instruction overview #1184](https://github.com/roryprimrose/Kora/pull/1184), [content-free metadata #1181](https://github.com/roryprimrose/Kora/pull/1181) and [clipboard scope/size #1237](https://github.com/roryprimrose/Kora/pull/1237).
Current [spoken approval rules](Session_Permission_Levels.md#L142) remain in force during migration.

### Risk, permissions and separate decisions

Proposed risk classes select a review template and required evidence, **not** a new grant engine or an inference-based safety judgment:

| Proposed class | Interaction |
|---|---|
| Navigation / deterministic stop | Exact target and currentness; concise status. No extra discretionary confirmation for established fixed grant-free controls. |
| Requested read / disclosure / ordinary mutation | Existing exact grants and session policy decide ordinary approval; explicit read/disclosure scope and output/egress gates still apply. |
| Destructive / durable authority change | Distinct preparation and commit, complete affected-set readback, separate exact confirmation wherever the owning contract requires it. No model-lane commit. |
| Independent mandatory workflow | Microphone, memory admission, ownership, authentication, privileged lifecycle and other non-skippable gates remain independently enforced. |

Use the [current decision order](Session_Permission_Levels.md#L51), not "all risky actions always prompt". Approve all automatically admits eligible Kora-owned prompts without inspecting/minting/consuming grants; other levels retain exact grants/review.
It cannot satisfy independent mandatory gates or let a model create user authority ([D-008](Decision_Register.md#d-008-approval-and-grant-implementation)).

The model-written script's always-shown review remains its explicit exception ([script contract](Internal_Model_Tools.md#L382)). Risk-class labels cannot silently supersede it, make protected calls eligible, or introduce a new Approve-all skip. Any unresolved classification/skip change is a user decision before that tool's cutover.

### Origin, answer channel and causal audit

Keep the initiating request/review immutable. A proposed `DecisionAnswer` would separately carry the host-admitted answer lane/origin, exact decision/revision and captured activity context. The commit records both origin and answer channel; for D23-style cross-channel decisions, attribute the authoritative write to the answer channel without replaying or mutating the original request.

Voice-started operations keep their admitted voice lineage; a later native click must not become a fresh `LocalUi` request ([existing origin rule](Session_Permission_Levels.md#L30)).

This generalizes [SpokenDecision #1210](https://github.com/roryprimrose/Kora/pull/1210) and its [authoring use #1219](https://github.com/roryprimrose/Kora/pull/1219). It addresses recurring origin plumbing, not every use of `LocalUi`: a real click is still local UI. Eliminate implicit native defaults only at shared action boundaries where an admitted origin/answer is required.

Preserve [ListReloadTrigger's origin and links](../src/Kora/SessionsViewModel.ListReload.cs#L40) from [#1248](https://github.com/roryprimrose/Kora/pull/1248), including automatic open/create caused by recovery.
Preserve [D31's exact-session/no-model Details gate](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs#L69) from [#1249](https://github.com/roryprimrose/Kora/pull/1249): user voice eligibility does not authorize model content retrieval.

Use the [typed audit contract](Session_Permission_Levels.md#L217) and [tracing rules](Architecture.md#L194): call-time W3C context, parentage for nested work, links for deferred/multiple causes, stable host IDs for business identity, truthful terminal status. Review origin, answer channel and execution basis are distinct; an activity or diagnostic property never grants authority.

## Proposed caller-lane security

**D35 q3 implementation:** the [host allowlist mechanism](../src/Kora.Application/Actions/ModelRequestAllowlist.cs) now gates bound built-in MCP tools by current tool enablement and the [closed workflow-request admission rule](../src/Kora.Core/Actions/ActionModelAdmission.cs). It grants no answer, approval, commit or model descriptor lane.
The production binding is `presentation.visibility` for immediate show/hide of presence or the shared window. `presentation.navigate` is pending, and `settings.propose_change` names a different review from provider suggestions ([inventory](../src/Kora.Application/Actions/VoiceActionCatalogue.cs), [provider proposal contract](../src/Kora.Core/Tools/ProviderSettingsTools.cs)). A correct provider-settings suggestion workflow descriptor is required before that binding can be added.
The [private server](../src/Kora.Application/Mcp/KoraMcpServer.cs) rechecks bound tools at invocation and discovery; unbound tools retain their existing behavior. This slice adds no natural-language mapping, tool or descriptor route.

The [Host-Only Operations: Never Model Tools](Internal_Model_Tools.md#host-only-operations-never-model-tools) exclusion remains normative. "Every UI action is catalogued" means a host can enumerate its user routes and restrictions; it does **not** mean every descriptor is sent to models.

| User-lane-only operation or restriction | Model may request, but cannot complete |
|---|---|
| Answer/submit a user question; confirm/deny an approval; grant create/edit/revoke; permission-level and call-approval changes | A supported review/presentation workflow. Never a self-answer, user answer token or reusable grant. |
| Microphone consent/capture ownership, privacy relaxation, source-read consent and memory admission | A setup/review offer, with no microphone opening or private read merely to formulate that offer. |
| Destructive commit, protected lifecycle/ownership handoff, deletion/retention application, private native Details | A supported exact review if that action permits proposals. Never `confirm`, a model-origin user lane, or retrieval of private displayed content. |
| Maintenance check/release navigation/setup, executable configuration and protected deployment | Only supported setup/status workflow requests. The maintenance channel is not a model action, even when voice can operate it. |
| Credentials, secrets, OS/UAC/Hello/OAuth, OS picker/save-dialog completion | Start eligible Kora-owned preparation only; never fill/read/confirm an external secure UI or transcribe secrets. |
| Assign host risk, override policy, mint dispatch/ownership tokens, consume authorization or assert success | No equivalent model operation. These remain internal host mechanics, not public catalogue endpoints. |

First microphone enablement and the call-voice-enable opt-in remain click-only ([#1118](https://github.com/roryprimrose/Kora/pull/1118), [#1142](https://github.com/roryprimrose/Kora/pull/1142)).
Expired saved-request reuse remains native ([#1207](https://github.com/roryprimrose/Kora/pull/1207)); global evidence remains outside selected-session voice ([#1203](https://github.com/roryprimrose/Kora/pull/1203)).

Ordinary admitted model effect proposals may still execute through their existing host gateway with valid current authority, not a new manual workflow for every call ([model coverage](Internal_Model_Tools.md#L424)).
Distinguish these effects from trusted user-only commits and forbidden operations ([permission semantics](Session_Permission_Levels.md#L124)).

[D-011](Decision_Register.md#d-011-shared-interaction-and-model-tools) requires shared voice/UI/mixed interaction, not rendered model buttons holding authority.
[D-012](Decision_Register.md#d-012-accepted-trust-boundary-and-verification) accepts enabled voice in the unlocked Windows profile without compulsory speaker authentication; it does not make model output or background playback trusted intent.

## Proposed migration map from merged voice work

Baseline: completed items in the voice coordinator registry, cross-checked against each linked PR's title and merged state on 2026-12-09; current source base `6c3b3cd8f62e6450d1fa62b552209ec326936a32`. Rows group related increments; they are not a claim of one route per PR or that all old restrictions are current.

**All destinations and retirements are PROPOSED.** `*` denotes distinct typed entries, not a wildcard dispatcher. File links identify migration owners: retire duplicated voice parsing, target/readback/confirmation and binding branches after parity, **not** whole shared files, domain services, grammars, speech capture or policy checks.
Exact phrases can remain aliases over the shared descriptor.

### Requests, approvals and interaction

| Merged route / evidence | Proposed catalogue entries | Per-voice code to retire or absorb |
|---|---|---|
| Exact named requests [#991](https://github.com/roryprimrose/Kora/pull/991), wake name [#995](https://github.com/roryprimrose/Kora/pull/995) | `requests.prepare_named` | [SessionCommand.SpokenNameRoute.cs][spoken-name], [MainViewModel.SpokenNameWake.cs][name-wake] |
| Foreground preselect [#993](https://github.com/roryprimrose/Kora/pull/993), inferred destination [#1003](https://github.com/roryprimrose/Kora/pull/1003) | `requests.prepare`, explicit target-source descriptor | Voice branches in [MainViewModel.SessionRouting.cs][routing] |
| Passive review [#996](https://github.com/roryprimrose/Kora/pull/996), send/cancel [#999](https://github.com/roryprimrose/Kora/pull/999), Approve-all readback [#1004](https://github.com/roryprimrose/Kora/pull/1004) | `requests.confirm`, `requests.cancel` | [MainViewModel.SessionRoutingVoice.cs][routing-voice], [SessionRequestVoiceReply.cs][request-reply]; keep non-focus-stealing presentation |
| Tool approval [#994](https://github.com/roryprimrose/Kora/pull/994), web/MCP [#1021](https://github.com/roryprimrose/Kora/pull/1021), continuation/skill/Always [#1074](https://github.com/roryprimrose/Kora/pull/1074) | `decisions.answer` with exact offered scope | [SpokenApprovalReply.cs][approval-parser], per-card branches in [MainViewModel.SpokenToolApprovals.cs][approval-vm] |
| MCP connection/tool selection [#1091](https://github.com/roryprimrose/Kora/pull/1091), capabilities/content [#1098](https://github.com/roryprimrose/Kora/pull/1098) | `decisions.answer`, distinct preparation/invocation/disclosure kinds | Per-kind dispatch/readback branches in [SpokenApprovalReadback.cs][readback] |
| Script package [#1102](https://github.com/roryprimrose/Kora/pull/1102), MCP process [#1107](https://github.com/roryprimrose/Kora/pull/1107), interpreted script [#1162](https://github.com/roryprimrose/Kora/pull/1162) | `decisions.answer`, typed review policy | Per-kind [readback][readback] / [approval][approval-vm] orchestration; keep scope/containment exceptions |
| Clipboard approval "why" [#1246](https://github.com/roryprimrose/Kora/pull/1246) | `decisions.explain_policy` | `why` branch in [SpokenApprovalReply.cs][approval-parser] and [approval VM][approval-vm] |
| Question open/cancel [#1087](https://github.com/roryprimrose/Kora/pull/1087), whole form [#1104](https://github.com/roryprimrose/Kora/pull/1104), MCP fields [#1116](https://github.com/roryprimrose/Kora/pull/1116) | `questions.open`, `questions.answer`, `questions.cancel` | [QuestionVoiceCommand.cs][question-parser], [MainViewModel.QuestionVoiceCommands.cs][question-vm] |
| Prompt form [#1103](https://github.com/roryprimrose/Kora/pull/1103) | `prompts.review_submit`, `prompts.confirm_submit` | [PromptFormVoiceCommand.cs][prompt-parser], [MainViewModel.PromptFormVoice.cs][prompt-vm] |
| Automatic replies [#1106](https://github.com/roryprimrose/Kora/pull/1106), approvals [#1110](https://github.com/roryprimrose/Kora/pull/1110), commands [#1117](https://github.com/roryprimrose/Kora/pull/1117) | `settings.propose`; shared reply lifecycle | Per-action wiring in [MainViewModel.QuestionVoice.cs][question-reply]; keep migration and one-reply capture |
| Hosted customization disclosure [#1093](https://github.com/roryprimrose/Kora/pull/1093) | `customizations.review_disclosure`, `decisions.answer` | [MainViewModel.CustomizationHostedVoice.cs][customization-voice] |
| Session metadata disclosure [#1181](https://github.com/roryprimrose/Kora/pull/1181) | `session_metadata.review`, `session_metadata.confirm_disclosure` | Voice branches in [SessionMetadataCommand.cs][session-metadata-parser] / [MainViewModel.SessionMetadata.cs][session-metadata-vm] |

### Settings, sources and supporting surfaces

| Merged route / evidence | Proposed catalogue entries | Per-voice code to retire or absorb |
|---|---|---|
| Selected logs [#1085](https://github.com/roryprimrose/Kora/pull/1085) | `evidence.show_session` | Voice-only targeting/readback in [MainViewModel.WorkspaceSurfaces.cs][workspace-vm]; retain exact-session gate |
| Retention hold [#1081](https://github.com/roryprimrose/Kora/pull/1081) | `retention.review_hold`, `retention.confirm_hold` | Voice branches in [MainViewModel.SessionRetentionCommands.cs][retention-vm] |
| Maintenance [#1090](https://github.com/roryprimrose/Kora/pull/1090) | `maintenance.check`, `maintenance.review_release`, `maintenance.confirm_open` (user lanes) | Voice-only branches in [MaintenanceCommandParser.cs][maintenance-parser]; retain separate maintenance owner |
| External browser [#1094](https://github.com/roryprimrose/Kora/pull/1094) | `browser.review_open`, `browser.confirm_open` | [ExternalBrowserVoiceCommand.cs][browser-parser], [MainViewModel.ExternalBrowserVoice.cs][browser-vm] |
| Notices [#1099](https://github.com/roryprimrose/Kora/pull/1099), selected local events [#1230](https://github.com/roryprimrose/Kora/pull/1230) | `notices.*`, `events.dismiss`, `events.defer` | [NoticeVoiceCommand.cs][notice-parser], [MainViewModel.NoticeVoiceCommands.cs][notice-vm] |
| Appearance undo [#1097](https://github.com/roryprimrose/Kora/pull/1097) | `settings.review_undo`, `settings.confirm_undo` | Voice review in [MainViewModel.RegisteredSettingUndo.cs][setting-undo] |
| Permission defaults [#1101](https://github.com/roryprimrose/Kora/pull/1101) | `permissions.review_default`, `permissions.confirm_default` (user lanes) | Voice branches in [SessionCommand.Permission.cs][permission-parser] |
| Grant revoke and clipboard question [#1112](https://github.com/roryprimrose/Kora/pull/1112) | `grants.review_revoke`, `grants.confirm_revoke`, `clipboard.review_question` | [GrantVoiceCommand.cs][grant-parser], [ClipboardQuestionVoiceCommand.cs][clipboard-question], [MainViewModel.GrantVoice.cs][grant-vm] |
| Call settings [#1111](https://github.com/roryprimrose/Kora/pull/1111), call voice opt-in [#1142](https://github.com/roryprimrose/Kora/pull/1142) | `calls.review_setting`, `calls.confirm_setting`; opt-in is click-only | Voice-specific [MainViewModel.CallVoiceActivation.cs][call-vm] orchestration; keep call policy/opt-in gate |
| Settings and microphone [#1118](https://github.com/roryprimrose/Kora/pull/1118) | `settings.propose`, `microphone.select`, `microphone.review_consent` | [MicrophoneVoiceCommand.cs][mic-parser], [MainViewModel.MicrophoneVoice.cs][mic-vm]; never first-consent by voice |
| Focused Find [#1126](https://github.com/roryprimrose/Kora/pull/1126), metadata Find [#1239](https://github.com/roryprimrose/Kora/pull/1239) | `presentation.find`, `presentation.find_next`, `presentation.clear_find` | [LiteralFindVoiceCommand.cs][find-parser], [MainViewModel.LiteralFindVoice.cs][find-vm]; preserve native presenters |
| Catalogue search/skill read consent [#1128](https://github.com/roryprimrose/Kora/pull/1128) | `attachments.search`, `skills.review_read`, `decisions.answer` | Voice branches in [AttachmentCataloguePreparationCommand.cs][attachment-parser], [NativeQuestionHost.SkillReadConsent.cs][skill-read] |
| Speech component install/remove [#1125](https://github.com/roryprimrose/Kora/pull/1125) | `speech_components.review_change`, `speech_components.confirm_change` | Voice branches in [SpeechInputCommand.cs][speech-parser], [MainViewModel.SpeechComponents.cs][speech-components] |
| Picker openers [#1131](https://github.com/roryprimrose/Kora/pull/1131) | `pickers.open` with a closed purpose enum | [PickerOpenerCommand.cs][picker-parser], [MainViewModel.PickerOpeners.cs][picker-vm]; OS selection remains separate |
| Runtime review/confirm [#1129](https://github.com/roryprimrose/Kora/pull/1129), opener [#1138](https://github.com/roryprimrose/Kora/pull/1138) | `runtime.open_setup`, `runtime.review_setup`, `runtime.confirm_setup` | [MainViewModel.SkillRuntimeSetupVoice.cs][runtime-vm] and voice branches in [SkillReviewCommand.cs][skill-review] |
| Exception report [#1146](https://github.com/roryprimrose/Kora/pull/1146) | `diagnostics.review_issue`, `diagnostics.confirm_open_issue` | [ExceptionReportVoiceCommand.cs][exception-parser], [MainViewModel.ExceptionReportVoice.cs][exception-vm] |
| Retention apply [#1154](https://github.com/roryprimrose/Kora/pull/1154), impact [#1152](https://github.com/roryprimrose/Kora/pull/1152) | `retention.preview_impact`, `retention.review_apply`, `retention.confirm_apply` | Voice branches in [retention commands][retention-vm] and [disposition parser][disposition-parser] |
| Retention planner [#1164](https://github.com/roryprimrose/Kora/pull/1164), future policy [#1169](https://github.com/roryprimrose/Kora/pull/1169) | `retention.preview_policy`, `retention.review_policy`, `retention.confirm_policy` | [MainViewModel.SessionRetentionPolicyVoice.cs][retention-policy] |
| Knowledge binding [#1155](https://github.com/roryprimrose/Kora/pull/1155) | `knowledge_sources.review_link`, `knowledge_sources.confirm_link` | [MainViewModel.KnowledgeSourceLinkVoice.cs][knowledge-link] |
| Knowledge questions [#1159](https://github.com/roryprimrose/Kora/pull/1159) | `knowledge_sources.review_question`, `knowledge_sources.confirm_question` | [MainViewModel.KnowledgeSourceQuestionVoice.cs][knowledge-question] |
| Knowledge opener [#1160](https://github.com/roryprimrose/Kora/pull/1160) and management [#1175](https://github.com/roryprimrose/Kora/pull/1175) | `knowledge_sources.open`, `knowledge_sources.review_*`, `knowledge_sources.confirm_*` | Voice branches in [KnowledgeSourceManageCommand.cs][knowledge-manage] / [SessionCommand.cs][session-parser] |
| File/folder search [#1165](https://github.com/roryprimrose/Kora/pull/1165), read confirm [#1183](https://github.com/roryprimrose/Kora/pull/1183) | `files.search`, `files.review_read`, `files.confirm_read` | Voice branches in [LocalFileCommand.cs][file-parser], [MainViewModel.FileReadVoice.cs][file-read] |
| Grant history [#1167](https://github.com/roryprimrose/Kora/pull/1167) | `grants.inspect_history` | History branch in [GrantVoiceCommand.cs][grant-parser] / [MainViewModel.GrantVoice.cs][grant-vm] |

### Customizations, reviewed content and session operations

| Merged route / evidence | Proposed catalogue entries | Per-voice code to retire or absorb |
|---|---|---|
| Agent save [#1100](https://github.com/roryprimrose/Kora/pull/1100), editor decisions [#1182](https://github.com/roryprimrose/Kora/pull/1182) | `agents.review_save`, `agents.confirm_save`, `agents.answer_leave` | [AgentProfileEditorController.SpokenSave.cs][agent-save], [MainViewModel.AgentAuthoringVoice.cs][agent-voice] |
| Disposition/mark reviewed [#1108](https://github.com/roryprimrose/Kora/pull/1108) | `sessions.review_disposition`, `sessions.confirm_disposition`, `answers.mark_reviewed` | [SessionDispositionReviewCommand.cs][disposition-parser], [AnswerReviewVoiceCommand.cs][answer-review-parser] |
| Skill fixture start [#1156](https://github.com/roryprimrose/Kora/pull/1156), owned skill confirm [#1173](https://github.com/roryprimrose/Kora/pull/1173) | `skills.review_fixture`, `skills.confirm_fixture`, `skills.review_*`, `skills.confirm_*` | Voice branches in [OwnedSkillAuthoringCommand.cs][owned-skill-parser], [OwnedSkillEditorController.SpokenConfirm.cs][owned-skill-confirm] |
| Named skill invocation [#1170](https://github.com/roryprimrose/Kora/pull/1170) | `skills.prepare_invocation`, `skills.review_invocation`, `skills.confirm_invocation` | Voice branches in [NamedSkillCommand.cs][named-skill-parser]; preserve window-session authority |
| Customization writes [#1174](https://github.com/roryprimrose/Kora/pull/1174), item decisions [#1210](https://github.com/roryprimrose/Kora/pull/1210) | `customizations.review_*`, `customizations.answer_decision` | [CustomizationWindowController.SpokenReviews.cs][customization-review], [CustomizationCommand.cs][customization-parser] |
| Customization authoring [#1219](https://github.com/roryprimrose/Kora/pull/1219) | `customizations.answer_authoring_decision` | Authoring handover/answer branches in [customization reviews][customization-review] / [hosted voice][customization-voice] |
| Instruction original [#1184](https://github.com/roryprimrose/Kora/pull/1184), prepared HTTPS MCP save [#1197](https://github.com/roryprimrose/Kora/pull/1197) | `instructions.review_*`, `instructions.confirm_*`, `mcp_entries.confirm_prepared_save` | Original/save branches in [customization reviews][customization-review]; endpoint entry stays native |
| Shared sources [#1177](https://github.com/roryprimrose/Kora/pull/1177), discovery confirm [#1202](https://github.com/roryprimrose/Kora/pull/1202) | `skill_sources.*`, `discovery.review_skill`, `discovery.confirm_skill` | Voice branches in [SkillReviewCommand.cs][skill-review], [CustomizationDiscoveryCommand.cs][discovery-parser] |
| Observation workflow [#1180](https://github.com/roryprimrose/Kora/pull/1180) | `workflows.review_publish`, `workflows.confirm_publish`, `workflows.discard_draft` | Voice branches in [ObservationWorkflowCommand.cs][workflow-parser] |
| Attachment remove [#1198](https://github.com/roryprimrose/Kora/pull/1198) | `attachments.review_remove`, `attachments.confirm_remove` | [AttachmentRemovalVoiceCommand.cs][attachment-remove-parser], [MainViewModel.AttachmentRemovalVoice.cs][attachment-remove-vm] |
| Selected attachments/questions [#1238](https://github.com/roryprimrose/Kora/pull/1238) | `attachments.inspect`, `questions.get_pending` | Selected-form branches in [attachment parser][attachment-parser] / [PendingQuestionCommand.cs][pending-question-parser] |
| File answer [#1196](https://github.com/roryprimrose/Kora/pull/1196), folder excerpts [#1201](https://github.com/roryprimrose/Kora/pull/1201) | `files.review_question`, `folders.review_excerpts`, `answers.confirm_local` | [MainViewModel.FileAnswerVoice.cs][file-answer], [MainViewModel.FolderAnswerVoice.cs][folder-answer] |
| Selected-session evidence search [#1203](https://github.com/roryprimrose/Kora/pull/1203) | `evidence.search_session`, `evidence.next_page`; the native question/answer route is retired | [EvidenceVoiceCommand.cs][evidence-parser], [MainViewModel.EvidenceVoice.cs][evidence-vm]; no global voice widening |
| Named conversation choice [#1209](https://github.com/roryprimrose/Kora/pull/1209) | `sessions.choose_named` with numbered current candidates | Choice branches in [WorkspaceSurfaceCommand.cs][workspace-parser], [SessionsWindowController.NamedConversation.cs][named-conversation] |
| Reviewed Reply [#1220](https://github.com/roryprimrose/Kora/pull/1220) | `context.review_reply`, `context.confirm_reply` | [AssistantReplyVoiceCommand.cs][reply-parser], [MainViewModel.AssistantReplyVoice.cs][reply-vm], [SessionsWindowController.AssistantReplyVoice.cs][reply-controller] |
| MCP include/exclude/confirm [#1225](https://github.com/roryprimrose/Kora/pull/1225) | `mcp_capabilities.propose_set`, `mcp_capabilities.confirm_set` | [MainViewModel.McpCapabilityVoice.cs][mcp-capability-vm], voice branches in [McpCommand.cs][mcp-parser] |
| Mixed context [#1231](https://github.com/roryprimrose/Kora/pull/1231) | `context.review_mixed`, `context.confirm_mixed` | [MixedContextVoiceCommand.cs][mixed-parser], [MainViewModel.MixedContextVoice.cs][mixed-vm], [SessionsWindowController.MixedContextVoice.cs][mixed-controller] |
| History advisory [#1245](https://github.com/roryprimrose/Kora/pull/1245), follow-up [#1247](https://github.com/roryprimrose/Kora/pull/1247) | `history.review_advisory`, `history.review_followup`, `history.confirm_*` | History branches in [mixed parser][mixed-parser] / [mixed controller][mixed-controller] |
| Selected disposition [#1229](https://github.com/roryprimrose/Kora/pull/1229) | Same disposition/retention entries with shared selected target | Selected-form branches in [disposition parser][disposition-parser] and [MainViewModel.SessionSelectedTarget.cs][selected-target] |
| Selected memory [#1233](https://github.com/roryprimrose/Kora/pull/1233) | `memory.list`, `memory.review_*`, `memory.confirm_*` | [MainViewModel.MemorySelectedVoice.cs][memory-selected] |
| Memory profile copy [#1234](https://github.com/roryprimrose/Kora/pull/1234) | `memory.review_profile_copy`, `memory.confirm_profile_copy` | [MainViewModel.MemoryProfileCopyVoice.cs][memory-copy] |
| Memory context [#1241](https://github.com/roryprimrose/Kora/pull/1241) | `memory.review_context`, `memory.confirm_context` | [MainViewModel.MemoryContextVoice.cs][memory-context] |
| Selected work/dispatch/permission [#1235](https://github.com/roryprimrose/Kora/pull/1235), lifecycle [#1240](https://github.com/roryprimrose/Kora/pull/1240) | `tasks.*`, `dispatch.*`, `permissions.*`, `sessions.*` with shared selected target | Selected-form [SessionCommand.cs][session-parser] branches, [MainViewModel.SessionSelectedWork.cs][selected-work] |
| Details clipboard copy [#1237](https://github.com/roryprimrose/Kora/pull/1237) | `clipboard.review_copy`, `clipboard.confirm_copy` with selection/answer/source enum | [DetailCopyVoiceCommand.cs][copy-parser], [MainViewModel.DetailCopyVoice.cs][copy-vm] |
| Model memory proposal review [#1242](https://github.com/roryprimrose/Kora/pull/1242) | `memory.open_proposal`, `memory.review_proposal`, `memory.admit_proposal` (admission user-only) | [ModelMemoryProposalVoiceCommand.cs][memory-proposal-parser], [MainViewModel.ModelMemoryProposalVoice.cs][memory-proposal-vm] |
| Selected queue/attachment inspection [#1243](https://github.com/roryprimrose/Kora/pull/1243) | `queue.status`, `attachments.inspect` | Selected branches in [SessionCommand.cs][session-parser] / [MainViewModel.SessionSelectedWork.cs][selected-work] |
| Exact queue cancellation [#1251](https://github.com/roryprimrose/Kora/pull/1251) | `queue.review_cancel_set`, `queue.confirm_cancel_set`, `queue.discard_review` | [SessionQueueCancellationReviewCommand.cs][queue-parser], [SessionsWindowController.QueueCancellationPreparation.cs][queue-controller] |
| Focused work metadata contract [#1244](https://github.com/roryprimrose/Kora/pull/1244) | `work_metadata.search`, `work_metadata.next`, `work_metadata.clear`; separate overview UI retired, no replacement-content-search fallback | [SessionMetadataSearchVoiceCommand.cs][metadata-parser], [MainViewModel.SessionMetadataSearchVoice.cs][metadata-vm] |
| Session list search/recovery [#1250](https://github.com/roryprimrose/Kora/pull/1250) | `session_lists.search`, `session_lists.next`, `session_lists.cancel`, `session_lists.clear`, `session_lists.order`; metadata routes are not relabelled content search | Shared [metadata VM][metadata-vm]; remaining explicitly admitted metadata targets only |
| Submitted answer context [#1249](https://github.com/roryprimrose/Kora/pull/1249) | `answers.show_submitted_context` (user presentation only) | [SessionsWindowController.AnswerContextVoice.cs][answer-context], context branch in [workspace parser][workspace-parser] |

### Related merged foundations, not extra action routes

- Capture/admission stays: hotkey [#992](https://github.com/roryprimrose/Kora/pull/992), playback discrimination [#1084](https://github.com/roryprimrose/Kora/pull/1084) and tap/hold [#1095](https://github.com/roryprimrose/Kora/pull/1095). Do not "retire voice" along with per-action grammars.
- Copilot budget/transport/admission/vision/resource/MCP work stays behind provider adapters: [#1080](https://github.com/roryprimrose/Kora/pull/1080), [#1083](https://github.com/roryprimrose/Kora/pull/1083), [#1088](https://github.com/roryprimrose/Kora/pull/1088), [#1092](https://github.com/roryprimrose/Kora/pull/1092).
  Resource tools [#1096](https://github.com/roryprimrose/Kora/pull/1096), MCP [#1109](https://github.com/roryprimrose/Kora/pull/1109) and composed admission [#1124](https://github.com/roryprimrose/Kora/pull/1124) do not confer universal catalogue access.
- Origin fixes [prompt preparation #1204](https://github.com/roryprimrose/Kora/pull/1204) and [list reload #1248](https://github.com/roryprimrose/Kora/pull/1248) become shared lineage requirements, not additional user tools.
- Decisions/guides [#990](https://github.com/roryprimrose/Kora/pull/990), [#1079](https://github.com/roryprimrose/Kora/pull/1079), [#1082](https://github.com/roryprimrose/Kora/pull/1082), [#1132](https://github.com/roryprimrose/Kora/pull/1132) and [#1228](https://github.com/roryprimrose/Kora/pull/1228) are evidence, not executable routes.
- [Development Preview removal #1127](https://github.com/roryprimrose/Kora/pull/1127) is not reversed. [Expired-request exception #1207](https://github.com/roryprimrose/Kora/pull/1207), [end-to-end tests #1006](https://github.com/roryprimrose/Kora/pull/1006) and [test alignment #1133](https://github.com/roryprimrose/Kora/pull/1133) remain distinct from catalogue implementation.

Request-audit voice work is outside this completed baseline and this proposal's implementation scope. Its future mapping would be `evidence.show_request_audit` through the same selected-session resolver, replacing only voice glue in [EvidenceVoiceCommand.cs][evidence-parser] and [MainViewModel.EvidenceVoice.cs][evidence-vm]; it must not widen global evidence access.

## Proposed placement of parked and D32 work

These are design placements, **not** separate per-button grammar assignments or runtime enablement. D32's RecentChat Done-filter documentation correction is a separate delivery, not a change proposed here.

| Item | Proposed catalogue operation and constraints |
|---|---|
| Memory batch (parked) | `memory.review_batch`, `memory.confirm_batch`: exact numbered immutable set, operation enum, affected counts and distinct admission/deletion consequences. Preserve per-item eligibility and mandatory memory consent; define all-or-nothing versus partial results before implementation. Never let a model admit its own proposed memory. |
| File-access-rule revoke (parked) | `file_access_rules.review_revoke`, `file_access_rules.confirm_revoke`: exact rule/scope/revision and effect on future reads, not a promise to undo completed reads or stop in-flight effects. Keep unavailable when the owning rule surface is unavailable; adding a catalogue entry creates no rule. |
| Grant batch revoke (parked) | `grants.review_revoke_set`, `grants.confirm_revoke_set`: snapshot-bound set, scopes/counts and future-dispatch effect. Keep perpetual records/history and independent lifetimes; explain that automatic session policy may still admit a fresh ungranted action. |
| Provider handoff (D32) | `providers.review_handoff`, `providers.confirm_handoff`, `providers.decline_handoff`: one host-issued offer, exact envelope, destination/account and currentness. Voice gets policy-permitted content-free disclosure readback and separate answer; no implicit provider switch, sign-in or egress authority. |
| Cross-channel queue decision (D32) | `queue.confirm_cancel_set` / `queue.discard_review` accept a separately admitted voice answer to a click-prepared review. Keep review origin immutable, exact set/order/queue/run/control revisions and single use; replace origin equality with explicit answer-channel admission, not with no origin check. |
| Click-started list cancel/clear (D32) | `session_lists.cancel` / `session_lists.clear` bind the exact current search and recovery. Attribute the recovery/open/create to the new voice command, linking the original search and trigger; never relabel the old request or silently change selection rules. |

Existing owner boundaries: [memory snapshot/confirmation](../src/Kora.Application/ViewModels/MainViewModel.MemorySelectedVoice.cs#L14), [grant lifetime/revocation semantics](Session_Permission_Levels.md#L76), [file-access policy](Session_Permission_Levels.md#L134), [provider offer/review](../src/Kora.Application/Dependencies/ModelProviderHandoffWorkflow.cs#L37).

The queue compares preparation and answer origins in [consume/discard](../src/Kora.Application/Hosting/SessionQueueService.Cancellation.cs#L38). List search carries a [search origin](../src/Kora/SessionsViewModel.ListSearch.cs#L93) separately from [reload causes](../src/Kora/SessionsViewModel.ListReload.cs#L40).
Proposed shared answers/causes must preserve these owners' revision, privacy, audit and cancellation checks.

### Delivered bounded slices

Each placement above has since been delivered as a bounded slice over existing owners, not through a shared generic pipeline. Native controls keep their existing behavior unless a row says otherwise.

| Item | Delivered | Implemented semantics |
|---|---|---|
| Shared answer channel and queue cross-channel decision | [#1254](https://github.com/roryprimrose/Kora/pull/1254) | Immutable review origin with a separately admitted answer channel. Voice and click may answer each other's original-user decisions; the answer is attributed to the channel that answered. |
| Click-started list cancel/clear | [#1256](https://github.com/roryprimrose/Kora/pull/1256) | Voice may cancel or clear a click-started search; the recovery is recorded under the voice command and linked to the original search. |
| Descriptors and aliases (migration step 1) | [#1257](https://github.com/roryprimrose/Kora/pull/1257) | Inert user-only descriptors; every existing exact phrase is kept as an alias. |
| Customization decisions | [#1258](https://github.com/roryprimrose/Kora/pull/1258) | Customization answers use the shared answer channel. |
| Model request allowlist | [#1259](https://github.com/roryprimrose/Kora/pull/1259) | Built-in MCP tool enablement governs model workflow requests, including `presentation.visibility`. |
| Content-free continuation readbacks | [#1260](https://github.com/roryprimrose/Kora/pull/1260), [#1265](https://github.com/roryprimrose/Kora/pull/1265) | Verbatim result readbacks are replaced by content-free size, destination and consequence readbacks. |
| Provider handoff | [#1261](https://github.com/roryprimrose/Kora/pull/1261) | Content-free review, numbered evidence removal that requires a fresh review, and separate exact confirm or decline. Refused during protected calls; no implicit provider switch, sign-in or egress change. |
| Memory batch | [#1262](https://github.com/roryprimrose/Kora/pull/1262) | Frozen numbered selection applied **sequentially**, stopping at the first failure; earlier items stay applied. This is the native behavior, and the voice readback discloses it. Memory is the one exception to all-or-nothing batches. |
| Grant batch revoke | [#1263](https://github.com/roryprimrose/Kora/pull/1263) | Frozen set revoked all-or-nothing. The store and audit validator admit the truthful voice origin. |
| Natural-language mapping | [#1264](https://github.com/roryprimrose/Kora/pull/1264) | See [the bounded interpretation](#implemented-bounded-d35d39-interpretation). |
| File-access-rule revoke | [#1266](https://github.com/roryprimrose/Kora/pull/1266) | Single removal and frozen batch removal, all-or-nothing in one store transition, then a separate exact confirm. It cannot be used until a file-access rule can be created ([settings](../docs/settings.md#script-file-access-rules)). |
| Background-session answers | [#1267](https://github.com/roryprimrose/Kora/pull/1267) | See [the central pipeline](#proposed-central-host-pipeline). Exact replies only, through voice and typed input. Clicking still requires opening the conversation. |


## Proposed migration and coexistence

1. **Inventory first.** For each real UI action record current owning handler, exact phrases, target contract, allowed lanes, channel exceptions and availability. Reuse IDs already present in the [model catalogue](Internal_Model_Tools.md#proposed-tool-catalogue); reconcile an existing ID rather than introducing a synonymous handler.
   **Step-1 implementation:** the inert [voice-route inventory](../src/Kora.Application/Actions/VoiceActionCatalogue.cs) now records the existing parser/handler families using [typed user-only descriptors](../src/Kora.Core/Actions/ActionDescriptor.cs). [Guards](../tests/Kora.Application.UnitTests/Actions/VoiceActionCatalogueTests.cs) cover phrase ownership, parser claims, stable IDs and absence of model lanes. Composite syntax remains templates; queue-help and `show MCP servers` parser overlaps, conversation choices also reserved as invalid conversation-search inputs, separate metadata-disclosure replies and contextual question/customization choices remain explicit pending items or guard exceptions. This is data and guards only: existing parsing/dispatch, runtime availability, channel/consent checks and precedence remain authoritative. Other migration steps and the wider catalogue remain proposed.
2. **Build the shared envelope and pipeline at existing seams.** Start with deterministic non-sensitive navigation/stop and a selected-session read. Do not add a generic arbitrary-operation, reflection or text-execution escape hatch.
3. **Prove one mixed-channel decision.** Use queue review or an existing customization decision to establish immutable review origin, explicit answer channel, exact readback and audit/link behavior. Do not widen unrelated same-origin bindings.
4. **Migrate by capability.** Selected-session/numbered/focused actions, then settings/sources/authoring, then destructive/grant/memory/provider workflows. Place the parked/D32 operations here only after their open semantics are resolved. Existing model descriptors call the same gateway when their independently allowed subset is proven.
5. **Cut over per tool, once.** Current grammars and native handlers stay authoritative until equivalent successful/refused/stale/cancelled behavior is proven. During coexistence an alias routes to exactly one path; shadow comparison is pure/no-effects only. Never dual-dispatch, retry under another channel or fall back from denied model mapping to an unguarded native handler.
6. **Move tests and documentation with each cutover.** Keep exact phrases and accessible native alternatives; update the [phrase catalogue](OOTB_Phrases.md#L1) and current guide only when behavior changes. Retire duplicated per-voice parsers/readback/confirmation state only after shared equivalents exist, not before.
7. **Rollback per tool.** Restore its previous single admitted route and disable that model descriptor if needed; invalidate pending decisions/receipts across the change. Do not replay old operations, migrate retained text into authority or reset unrelated tools.

Proposed parity evidence: each lane/phrase selects the same typed operation; zero effects on ambiguous/unauthorized/stale input; model self-answer refusal; click-to-voice attribution; selected/snapshot replacement; forbidden readback; protected-call transition; permission-level matrix; audit failure before dispatch; cancellation and unknown effects.
This draft runs no implementation tests and claims no new guard.

## Open questions for the user

The user answered these questions on 2026-12-09. Each answer is recorded under its question; later decisions are dated.

1. **Model mapping:** approve local tools-disabled interpretation for non-fixed user phrases, with an explicit unavailable result and deterministic alternatives when inference cannot run? Which existing admitted local provider/profile should own this, without reviving the retired fallback reasoner?

   **Recorded answer (2026-12-09):** use the session's *current* model, whatever provider or profile it uses, not a local-only model. Its output is only a proposed catalogued action that still passes the host lanes, readback, confirmation and audit. Mapping runs on every unmatched activated-voice chat utterance (2026-12-09), accepting one extra tools-off model turn each time.

2. **Risk and confirmation:** preserve each action's current mandatory versus discretionary decision exactly for initial migration? Any proposed new Approve-all skip or mandatory confirmation requires an explicit per-action decision, not a risk-label shortcut.

   **Recorded answer:** preserve each action's current mandatory or discretionary confirmation exactly. Changing one needs a per-action decision.

3. **Model requests for user-only work:** which safe workflow-open requests should be exposed to models, and which actions should be completely absent even as proposals? Recommend explicit per-entry allowlisting, never a generic "request any UI action".

   **Recorded answer:** allow model requests per action, governed by which tools are enabled on Kora's built-in MCP server. Host-only operations stay absent regardless.

4. **Readback reconciliation:** should D16 interpretation replace any still-verbatim D8 continuation readbacks? Recommend preserving those exact contracts until separately approved; model summaries cannot prove the exact disclosed payload.

   **Recorded answer:** replace the remaining verbatim continuation readbacks with content-free interpretive readbacks.

5. **Batch semantics:** all-or-nothing or explicit per-item outcomes for memory/grant batches, and which memory operations may be grouped? Recommend frozen sets and no hidden partial success.

   **Recorded answer:** frozen selections, all-or-nothing. Exception (2026-12-09): memory batches keep the existing sequential, stop-at-first-failure behavior for both native and voice, and the readback discloses it.

6. **Compatibility:** retain all existing exact phrases as descriptor-backed aliases initially? Recommend no phrase removal in this design; decide retirement after per-tool parity and user review.

   **Recorded answer:** keep every existing exact phrase as a descriptor-backed alias; remove none until per-tool parity is proven.

7. **First implementation slice:** shared origin/answer/target pipeline plus queue cross-channel decisions, before further voice coverage? This proposal does not authorize that implementation or any provider/hardware trial.

   **Recorded answer:** the shared origin/answer-channel/target pipeline plus queue cross-channel decisions came first. Later decisions (2026-12-09 and 2026-12-10): answer channels are symmetric (voice may answer a click-prepared decision and the reverse), and an answer routes to the decision's own session even when another session is in the foreground. That routing covers voice and typed input only for now, with a one-step exact reply after an unambiguous target.

## Remaining follow-ups

These need a new user request or decision before planning; none is in progress.

- **Waiting-decisions click panel.** Clicking a decision waiting in another conversation still requires opening that conversation. A non-focus-stealing panel for those decisions was deferred to a later slice.
- **Model request bindings.** The [allowlist](#proposed-caller-lane-security) binds only `presentation.visibility`. `presentation.navigate` is pending, and provider-settings suggestions need a correct workflow descriptor before they can be bound. Exposing any further action to model requests, or widening the [closed admission rule](../src/Kora.Core/Actions/ActionModelAdmission.cs), needs a per-action decision.
- **Broader migration.** Steps 2 and 4–7 of the [migration plan](#proposed-migration-and-coexistence) remain proposed: a shared typed pipeline, per-capability cutover and retirement of duplicated per-voice parsers.
- **File-access rules.** Voice removal of file-access rules cannot be used until a contained script worker can create rules ([settings](../docs/settings.md#script-file-access-rules)).
- **Hands-on use.** The delivered slices are covered by deterministic tests and the in-process Windows harness only. No physical microphone, live model or running-app session has exercised them.

## Source links for the migration map

Links below identify existing files; line 1 is the file entry point, while the pipeline/security sections cite the narrower contracts. Retirement concerns only the voice-specific portions named in each row.

[spoken-name]: ../src/Kora.Core/Commands/SessionCommand.SpokenNameRoute.cs#L1
[name-wake]: ../src/Kora.Application/ViewModels/MainViewModel.SpokenNameWake.cs#L1
[routing]: ../src/Kora.Application/ViewModels/MainViewModel.SessionRouting.cs#L1
[routing-voice]: ../src/Kora.Application/ViewModels/MainViewModel.SessionRoutingVoice.cs#L1
[request-reply]: ../src/Kora.Application/Hosting/SessionRequestVoiceReply.cs#L1
[approval-parser]: ../src/Kora.Core/Commands/SpokenApprovalReply.cs#L1
[approval-vm]: ../src/Kora.Application/ViewModels/MainViewModel.SpokenToolApprovals.cs#L1
[readback]: ../src/Kora.Application/Interaction/SpokenApprovalReadback.cs#L1
[question-parser]: ../src/Kora.Core/Commands/QuestionVoiceCommand.cs#L1
[question-vm]: ../src/Kora.Application/ViewModels/MainViewModel.QuestionVoiceCommands.cs#L1
[prompt-parser]: ../src/Kora.Core/Commands/PromptFormVoiceCommand.cs#L1
[prompt-vm]: ../src/Kora.Application/ViewModels/MainViewModel.PromptFormVoice.cs#L1
[question-reply]: ../src/Kora.Application/ViewModels/MainViewModel.QuestionVoice.cs#L1
[customization-voice]: ../src/Kora.Application/ViewModels/MainViewModel.CustomizationHostedVoice.cs#L1
[workspace-vm]: ../src/Kora.Application/ViewModels/MainViewModel.WorkspaceSurfaces.cs#L1
[retention-vm]: ../src/Kora.Application/ViewModels/MainViewModel.SessionRetentionCommands.cs#L1
[maintenance-parser]: ../src/Kora.Core/Maintenance/MaintenanceCommandParser.cs#L1
[browser-parser]: ../src/Kora.Core/Network/ExternalBrowser/ExternalBrowserVoiceCommand.cs#L1
[browser-vm]: ../src/Kora.Application/ViewModels/MainViewModel.ExternalBrowserVoice.cs#L1
[notice-parser]: ../src/Kora.Core/Commands/NoticeVoiceCommand.cs#L1
[notice-vm]: ../src/Kora.Application/ViewModels/MainViewModel.NoticeVoiceCommands.cs#L1
[setting-undo]: ../src/Kora.Application/ViewModels/MainViewModel.RegisteredSettingUndo.cs#L1
[permission-parser]: ../src/Kora.Core/Commands/SessionCommand.Permission.cs#L1
[grant-parser]: ../src/Kora.Core/Commands/GrantVoiceCommand.cs#L1
[clipboard-question]: ../src/Kora.Core/Context/ClipboardQuestionVoiceCommand.cs#L1
[grant-vm]: ../src/Kora.Application/ViewModels/MainViewModel.GrantVoice.cs#L1
[call-vm]: ../src/Kora.Application/ViewModels/MainViewModel.CallVoiceActivation.cs#L1
[mic-parser]: ../src/Kora.Core/Voice/MicrophoneVoiceCommand.cs#L1
[mic-vm]: ../src/Kora.Application/ViewModels/MainViewModel.MicrophoneVoice.cs#L1
[find-parser]: ../src/Kora.Core/Context/LiteralFindVoiceCommand.cs#L1
[find-vm]: ../src/Kora.Application/ViewModels/MainViewModel.LiteralFindVoice.cs#L1
[attachment-parser]: ../src/Kora.Application/Configuration/AttachmentCataloguePreparationCommand.cs#L1
[skill-read]: ../src/Kora/NativeQuestionHost.SkillReadConsent.cs#L1
[speech-parser]: ../src/Kora.Application/Configuration/SpeechInputCommand.cs#L1
[speech-components]: ../src/Kora.Application/ViewModels/MainViewModel.SpeechComponents.cs#L1
[picker-parser]: ../src/Kora.Core/Context/PickerOpenerCommand.cs#L1
[picker-vm]: ../src/Kora.Application/ViewModels/MainViewModel.PickerOpeners.cs#L1
[runtime-vm]: ../src/Kora.Application/ViewModels/MainViewModel.SkillRuntimeSetupVoice.cs#L1
[skill-review]: ../src/Kora.Application/Skills/SkillReviewCommand.cs#L1
[exception-parser]: ../src/Kora.Application/Diagnostics/ExceptionReportVoiceCommand.cs#L1
[exception-vm]: ../src/Kora.Application/ViewModels/MainViewModel.ExceptionReportVoice.cs#L1
[retention-policy]: ../src/Kora.Application/ViewModels/MainViewModel.SessionRetentionPolicyVoice.cs#L1
[knowledge-link]: ../src/Kora.Application/ViewModels/MainViewModel.KnowledgeSourceLinkVoice.cs#L1
[knowledge-question]: ../src/Kora.Application/ViewModels/MainViewModel.KnowledgeSourceQuestionVoice.cs#L1
[file-parser]: ../src/Kora.Core/Context/LocalFileCommand.cs#L1
[file-read]: ../src/Kora.Application/ViewModels/MainViewModel.FileReadVoice.cs#L1
[agent-save]: ../src/Kora/AgentProfileEditorController.SpokenSave.cs#L1
[agent-voice]: ../src/Kora.Application/ViewModels/MainViewModel.AgentAuthoringVoice.cs#L1
[disposition-parser]: ../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs#L1
[answer-review-parser]: ../src/Kora.Core/Commands/AnswerReviewVoiceCommand.cs#L1
[owned-skill-parser]: ../src/Kora.Application/Skills/OwnedSkillAuthoringCommand.cs#L1
[owned-skill-confirm]: ../src/Kora/OwnedSkillEditorController.SpokenConfirm.cs#L1
[named-skill-parser]: ../src/Kora.Application/Skills/NamedSkillCommand.cs#L1
[customization-review]: ../src/Kora/CustomizationWindowController.SpokenReviews.cs#L1
[customization-parser]: ../src/Kora.Application/Definitions/CustomizationCommand.cs#L1
[discovery-parser]: ../src/Kora.Application/Tools/CustomizationDiscoveryCommand.cs#L1
[workflow-parser]: ../src/Kora.Application/Skills/ObservationWorkflowCommand.cs#L1
[attachment-remove-parser]: ../src/Kora.Core/Commands/AttachmentRemovalVoiceCommand.cs#L1
[attachment-remove-vm]: ../src/Kora.Application/ViewModels/MainViewModel.AttachmentRemovalVoice.cs#L1
[file-answer]: ../src/Kora.Application/ViewModels/MainViewModel.FileAnswerVoice.cs#L1
[folder-answer]: ../src/Kora.Application/Hosting/FolderAnswers/MainViewModel.FolderAnswerVoice.cs#L1
[evidence-parser]: ../src/Kora.Core/Commands/EvidenceVoiceCommand.cs#L1
[evidence-vm]: ../src/Kora.Application/ViewModels/MainViewModel.EvidenceVoice.cs#L1
[workspace-parser]: ../src/Kora.Core/Commands/WorkspaceSurfaceCommand.cs#L1
[named-conversation]: ../src/Kora/SessionsWindowController.NamedConversation.cs#L1
[reply-parser]: ../src/Kora.Core/Commands/AssistantReplyVoiceCommand.cs#L1
[reply-vm]: ../src/Kora.Application/ViewModels/MainViewModel.AssistantReplyVoice.cs#L1
[reply-controller]: ../src/Kora/SessionsWindowController.AssistantReplyVoice.cs#L1
[mcp-capability-vm]: ../src/Kora.Application/ViewModels/MainViewModel.McpCapabilityVoice.cs#L1
[mcp-parser]: ../src/Kora.Application/Mcp/McpCommand.cs#L1
[mixed-parser]: ../src/Kora.Core/Commands/MixedContextVoiceCommand.cs#L1
[mixed-vm]: ../src/Kora.Application/ViewModels/MainViewModel.MixedContextVoice.cs#L1
[mixed-controller]: ../src/Kora/SessionsWindowController.MixedContextVoice.cs#L1
[selected-target]: ../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedTarget.cs#L1
[memory-selected]: ../src/Kora.Application/ViewModels/MainViewModel.MemorySelectedVoice.cs#L1
[memory-copy]: ../src/Kora.Application/ViewModels/MainViewModel.MemoryProfileCopyVoice.cs#L1
[memory-context]: ../src/Kora.Application/ViewModels/MainViewModel.MemoryContextVoice.cs#L1
[session-parser]: ../src/Kora.Core/Commands/SessionCommand.cs#L1
[selected-work]: ../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs#L1
[copy-parser]: ../src/Kora.Core/Context/DetailCopyVoiceCommand.cs#L1
[copy-vm]: ../src/Kora.Application/ViewModels/MainViewModel.DetailCopyVoice.cs#L1
[memory-proposal-parser]: ../src/Kora.Core/Commands/ModelMemoryProposalVoiceCommand.cs#L1
[memory-proposal-vm]: ../src/Kora.Application/ViewModels/MainViewModel.ModelMemoryProposalVoice.cs#L1
[queue-parser]: ../src/Kora.Core/Commands/SessionQueueCancellationReviewCommand.cs#L1
[queue-controller]: ../src/Kora/SessionsWindowController.QueueCancellationPreparation.cs#L1
[metadata-parser]: ../src/Kora.Core/Commands/SessionMetadataSearchVoiceCommand.cs#L1
[metadata-vm]: ../src/Kora.Application/ViewModels/MainViewModel.SessionMetadataSearchVoice.cs#L1
[answer-context]: ../src/Kora/SessionsWindowController.AnswerContextVoice.cs#L1
[session-metadata-parser]: ../src/Kora.Application/Tools/SessionMetadataCommand.cs#L1
[session-metadata-vm]: ../src/Kora.Application/ViewModels/MainViewModel.SessionMetadata.cs#L1
[knowledge-manage]: ../src/Kora.Application/KnowledgeSources/KnowledgeSourceManageCommand.cs#L1
[pending-question-parser]: ../src/Kora.Core/Commands/PendingQuestionCommand.cs#L1
