---
title: Session Permission Levels
status: Exact-session policy and native controls implemented; production reviewer and broader execution qualification unavailable
date: 2026-10-10
---

## Purpose and Authority

Let the user choose how Kora authorizes actions in one identified Kora work session: **Review all**, **Model review**, or **Approve all**. Apply the same decision path to direct commands, native UI actions, model tools, MCP calls, generated scripts, stored scripts, and script-backed skills. A permission level is session policy, not a permission grant.

This document owns level semantics, the reviewer protocol, and call-time approval-channel behavior. [Grant types and inheritance](Security_Data_Flows.md#grant-types-and-inheritance) continues to own exact grant applicability/lifetimes; [interaction and sessions](Interaction_And_Sessions.md#structured-questions-and-mixed-channel-replies) owns question routing and shared voice/UI drafts.

The [exact authorization service](../src/Kora.Application/Interaction/HostAuthorizationService.cs) and [session policy module](../src/Kora.Application/Interaction/SessionPermission/HostAuthorizationService.SessionPermission.cs) retain grant-first Review all/Model review and grant-free Approve all admission. The [2026-11-26 amendments](Decision_Register.md#grant-free-approve-all-session-mode---2026-11-26) do not enable unqualified scripts, transports or models.

## Delivered Bounded Implementation

The [native guide](../docs/session-permission-levels.md) describes exact Active-session Read/Review/Confirm/Cancel controls in both session surfaces. Version 13 of the private authority store explicitly migrates older sessions to Review all, persists selected policy independently of grants, and resets it with Done/deletion. Resumption cannot revive it. Audit and admission commit together; policy changes retire pending cards, observations and undispatched receipts.

The [external-page](../src/Kora.Application/Network/LocalWebPageInvocation.cs) and [MCP consumers](../src/Kora.Application/Mcp/McpInvocation.cs) use the same decision and pre-effect policy revalidation. Approve all skips Kora-owned review and disclosure prompts, not endpoint/account validation or byte/egress gates. Help and deterministic stop controls remain unchanged; an unavailable independent Model review reviewer still requires user approval.

The live call-policy gate serializes exact answer/admission commit with call/setting changes. Native Calls settings provide explicit reviewed spoken-approval enable/disable; default is Off and known older settings migrate Off. Applicable grants and session levels are not withdrawn on call entry. This is deterministic implementation evidence, not automatic detector, physical voice, provider, containment or installed-runtime qualification.

Exact original-user `session permission status/review/confirm/cancel` commands
complete the same policy operation through typed input or activated voice.
Review binds one current Active conversation, policy revision, original channel,
private source and a 60-second lifetime. Separate same-channel confirmation is
single-use and revalidates original admission through the existing policy/audit
commit. Voice requires current assistant-name activation and remains unavailable
during protected calls. Native confirmation cannot relabel voice or model input;
the command route retains its original voice audit channel instead.
Cancel, expired/stale/revoked sources, read completion after retirement and
uncertain commit never grant permission or replay work.
When the current level is Approve all, the exact review command commits the protected change without a separate human confirmation, using the current policy as its audited basis. Other levels keep the two-command operation. See the [complete operation](../docs/session-permission-levels.md#typed-and-activated-voice-changes)
and [real-store regressions](../tests/Kora.Windows.IntegrationTests/SessionPermissionTests.Commands.cs).

Direct and model-proposed [Lock](Built_In_Skills.md#initial-skill-lock-the-machine)
share the exact package-grant path rather than named model-action preferences.
Approve all automatically approves the exact Kora-owned script review without evaluating or minting a grant; contained-runtime admission remains independent. Review all and Model review retain exact script/grant review. Original voice lineage
survives native approval and the owner's intentional capture/resource closure.

## Agreed Product Decisions

- Genuinely new sessions start at the device-local Settings default, initially Review all. Never inherit another session's policy; changing the preference leaves existing sessions unchanged.
- Persist an explicitly selected level for the same Active work session across application restart. Done atomically resets it to Review all; resuming that session does not restore its former level. Deletion removes its policy state, not independent Always grants.
- Use a separate, tools-disabled reviewer call for Model review, not the executing model's self-assessment. Concern, uncertainty, invalid responses, and reviewer failures require user approval.
- Outside calls, deliberate voice and native UI can approve Once, This session, or Always. Mandatory authentication remains independent of input channel.
- During protected calls, disable spoken approvals by default, configurable through settings. Keep existing grants and the selected level unchanged; calls do not force fresh approval or downgrade the level.
- Combine exact action approval and associated data-disclosure consent in one host-owned card when both describe the same operation. Record their authorities separately.
- Approve all skips discretionary action analysis and Kora-owned action, process, script, protected-control, result-continuation and data-disclosure prompts. It does not disable identity, ownership, containment, authentication, microphone, memory, privileged lifecycle, audit or prohibited-effect boundaries.

## Levels and Decision Order

Resolve current mandatory authority and the exact session level first. In Approve all, do not inspect grants for applicability or consume/create them. In Review all/Model review, an applicable exact grant takes precedence; a stored Active record alone is insufficient ([authorization owner](../src/Kora.Application/Interaction/SessionPermission/HostAuthorizationService.SessionPermission.cs)).

| Situation after mandatory validation | Review all | Model review | Approve all |
|---|---|---|---|
| Exact applicable grant covers the operation | Use grant; no action review | Use grant; no reviewer call | Do not evaluate grant; audited automatic admission |
| No applicable grant; no independent consent is missing | Ask user | Review exact operation; Safe allows, Concern/Uncertain asks | Allow without discretionary safety analysis or ordinary prompt |
| Kora-owned disclosure consent is required | Combined approval/consent card | Combined card, even if reviewer says Safe | Audited automatic consent for exact final request; no human prompt |
| Mandatory gate fails or action is prohibited/unavailable | Deny or block with recovery | Deny or block with recovery | Deny or block with recovery |
| Approval required while spoken approval is disabled by call policy | UI approval | UI approval | Automatic Kora approval; independent mandatory workflows remain |

1. Resolve original-user intent and durable session/task/invocation identity. Clarify ambiguity before authorization; untrusted content cannot introduce new intent.
2. Resolve an immutable host-owned operation proposal and its implementation, resources, effect, parameters, identity, destination, transformation, deadlines, and policy revisions. Validate the execution profile and independent boundaries.
3. In Approve all, skip grant observation/applicability/use and commit trusted automatic approval. In other levels, observe changed content and retire affected exact authorization; old bytes returning never restore it.
4. In Review all/Model review, look up applicable grants and separate required consent. Partial authority cannot authorize the entire operation.
5. For missing action authority, apply the selected session level. A required consent/mandatory confirmation card takes precedence; do not make a redundant reviewer call when user confirmation is already unavoidable.
6. If asking, present one exact host-owned card and bind the answer to its proposal/question revision. A rejection, cancellation, expiry, ambiguous reply, or unavailable approval channel produces no authority.
7. Immediately before dispatch, atomically revalidate session/control generation, level revision, grant/consent revisions, proposal/content, accepted decision lineage, cancellation, and mandatory policy; commit required authorization/use audit and a single-invocation admission receipt. Call-based voice eligibility is checked at answer acceptance, not used to revoke a committed decision.
8. Dispatch only through the admitted host implementation; record observed success, failure, cancellation, denial, or unknown outcome. Return bounded results through the separate result-egress gate.

Read-only help, non-sensitive policy inspection, and deterministic stop/mute/pause controls retain their fixed grant-free policies. All effectful actions, including requested reads/capture, use the applicable gateway. An ordinary command, skill selection, or UI invocation expresses intent, not implicit approval; explicit host approval controls are distinct.

Host effect classification remains necessary to enforce prohibited effects, data handling, and action-specific OS/lifecycle constraints. Approve all does not invoke a discretionary safety classifier or model reviewer; it still validates those constraints. It accepts eligible high-risk actions without ordinary review, not arbitrary unregistered execution or a global grant.

## Grant and Consent Semantics

When user approval is needed, offer **Once**, **This session**, **Always**, and **Reject**, with no affirmative choice preselected:

- Once authorizes exactly one invocation and is consumed atomically.
- This session creates an exact operation-bound grant for the identified Active work session; Done/deletion ends it and resume does not restore it.
- Always creates an independent persisted exact grant with no expiry, retention, or eviction; changed approved content permanently revokes authorization without silently deleting its record.

Reuse the existing [exact grant contract](Security_Data_Flows.md#grant-types-and-inheritance); do not promote legacy action-name preferences to script/content-bound grants. Offer reusable scopes only when the actual operation can be represented exactly; never grant unspecified future files, effects, scripts, accounts, or destinations.

Automatic Safe and Approve-all admissions create **no grant**. Approve all additionally does not evaluate, consume, edit or retire existing admission grants. Each automatic admission has a one-invocation receipt and trusted audit; normal grant bookkeeping remains in Review all/Model review ([transaction](../src/Kora.Application/Interaction/InteractionTransaction.cs)).

The combined action/disclosure card shows exact sources or snapshots, transformation, destination/account, effect, parameters, script/dependency identities where relevant, and proposed duration. One explicit answer can authorize both, but action authorization and disclosure consent have separate typed bindings and audit identities.

Do not broaden disclosure merely because Always was selected. Show the exact reusable disclosure scope where policy supports it; otherwise identify disclosure as once-only even if the action grant is reusable. A later changed payload, source, or destination must pass consent again. An existing action grant with missing disclosure consent needs only the consent card, not a replacement action grant.

Microphone enablement, credential entry, OS/UAC/provider authentication, memory admission, and privileged lifecycle confirmations keep their independently required workflows. Action policy never supplies those authorities. [Runtime egress enforcement](Security_Data_Flows.md#runtime-egress-enforcement) still applies to reviewer/model, MCP requests, redirects, and every result status.

Grant management and permission-level/call-approval-setting changes are protected original-user control operations. Current Approve all automatically approves their exact Kora-owned prompt with a fail-closed audit; Review all/Model review retain explicit confirmation. Management does not create an admission grant or confer model self-authorization ([control owner](../src/Kora.Application/Hosting/SessionWorkspaceService.SessionPermission.cs)).

Every automatic approval records the [typed audit](../src/Kora.Core/Auditing/AutomaticApprovalAudit.cs): exact request/session/task, proposal/action/effect, binding/content digests, current policy revision, skipped-prompt category, approve-all basis and grants-not-evaluated. Disclosures bind destination/account/profile and actual request-body digests, never raw content.

Hosted [final-request admission](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs) is automatic at every level per the [single-Submit decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27); in Approve all it also writes the typed digest audit for each captured physical request, including follow-ups/retries and selected definitions. Remote [MCP disclosure](../src/Kora.Windows/Mcp/McpHttpConnection.cs) hashes immutable SDK-produced bytes immediately before SendAsync, including protocol notifications. Audit failure or stale policy prevents egress.

## Model Reviewer

Kora creates a separate review request with tools, MCP, shell access, skill loading, approval callbacks, and action execution disabled. The reviewer cannot continue the task or create requests/grants. Do not supply the executing conversation wholesale, use its instruction stack, or expose hidden model reasoning.

Supply only the bounded exact host-resolved operation and relevant allowed evidence:

- Canonical action/source/version and invocation; targets, affected data/destination/account, privileges, reversibility, and enforced execution constraints.
- Generated/stored script snapshots and complete declared script set, plus identified tracked modules/executables and unresolved dependencies.
- Minimal original-user intent and permitted source provenance; not ambient audio, credentials, grant-store contents, or unrelated sessions.

Treat script comments, tool descriptions, external content, and model-provided explanations as untrusted evidence, not reviewer instructions. Host framing and parsing own the protocol. Keep content outside instruction fields; no prompt text is itself a security boundary.

The proposed typed result is `Safe`, `Concern`, or `Uncertain`, plus bounded user-visible reason codes/summary and the host-issued review request identity. Kora binds the result to its own immutable proposal, not echoed model hashes or IDs. Reject unknown verdicts, oversized output, invalid schema, mismatched identity, expired results, or stale policy/content.

Only a valid **Safe** result can satisfy missing ordinary action authority, and only for that exact invocation. Safe is an advisory model judgment used by the host-selected policy, not proof of safety, a lower host risk class, independent consent, or a reusable approval. Display that distinction and the relevant review evidence in session history.

Concern and Uncertain lead to the normal approval card with the bounded concern. Reviewer unavailable, error, timeout, insufficient context, privacy-restricted evidence, or malformed response also leads to approval with an explicit failure/unavailability reason. Cancellation terminates the attempt instead of opening a late prompt.

Use the existing admitted provider selection, bounded inference/deadline/cancellation budgets, and local-only policy. No automatic hosted fallback, context truncation disguised as complete review, installation, quota escalation, or retry to seek a Safe answer. If the required evidence cannot fit the admitted review budget, report incomplete review and ask the user.

The reviewer uses separately admitted inference/context consent, not recursive action Model review. Obtain new disclosure consent before sending review evidence. A hosted reviewer cannot inspect an upload's file contents just to decide whether uploading them needs consent.

Do not cache Safe verdicts across invocations or reuse them for retries, child actions, changed scripts, or another session. Record reviewer/provider/version and protocol revision with the verdict, but never infer that review is guaranteed safe or authentication.

## Scripts, Commands, Tools, and MCP

All admitted routes converge on the same authorization decision; adapters cannot translate Approve all into an SDK permission callback that bypasses host controls. Compound workflows authorize each distinct effectful operation. Grants or verdicts for a parent step do not authorize a new tool, changed parameters, or expanded sources/destination.

For scripts, review the exact host-held bytes, not a skill name, generated explanation, or old editor version. Bind declared/identified dependencies, interpreter, arguments, working directory, resources, privilege, and destination. Changed bytes invalidate pending authority in every level; Approve all may authorize a freshly resolved eligible proposal, never the stale one.

Use immutable verified snapshots or protected handles to prevent replacement between resolution and execution. Follow the admitted runner's [dependency and execution constraints](../docs/skill-and-task-execution-design.md#task-execution-gate); best-effort transitive discovery is not universal mediation of every OS command a script can construct.

Model review cannot prove arbitrary scripts safe. Unknown effects/dependencies produce Concern/Uncertain or a mandatory admission denial. Approve all does not enable an unsupported runner. Native/resource/privacy restrictions remain enforced even when ordinary review is skipped.

A contained script's request for a file or folder follows the [script filesystem access grant contract](Security_Data_Flows.md#script-filesystem-access-grants---2026-12-05). Protected locations and Never allow rules apply at every level. Review all and Model review use a matching allow rule or show the file-access card; Model review does not call the reviewer for it. Approve all admits only the exact requested non-broad path for that one request and creates no rule. Ambient-profile scripts get no card.

For MCP, bind server/transport, tool/schema/version, canonical arguments, account, resources, destinations, and effect. Server text cannot assert grants or verdicts. Redirects, schema changes, new targets and follow-up calls require fresh resolution. Discovery, startup, authentication, transport traffic and result transmission keep their own admission boundaries.

## Voice Approval and Protected Calls

The device-local Boolean setting **`calls.allowSpokenApprovals`**, default **Off**, displayed as **Allow spoken approvals during calls**, controls spoken approval and associated disclosure consent, not voice activation, ordinary commands, feedback, or speech output. During protection, spoken Always additionally requires the independent default-Off **Allow spoken Always approvals during calls** setting; neither flag enables the other ([authorization channel gate](../src/Kora.Application/Interaction/HostAuthorizationService.cs), [scope policy](../src/Kora.Core/Authorization/HostAuthorizationPolicy.cs)).

Under [D8 and its D35 readback update](Decision_Register.md#mcp-continuation-skill-and-always-spoken-approvals---2026-11-29-d8), Kora-owned host-operation, web-page, MCP tool-call (including skill-bound) and already-eligible screen/inventory approval cards accept deliberate `Kora, approve once`, `Kora, approve for session`, `Kora, approve always` and `Kora, deny` when that exact card offers the corresponding scope.
Always creates the same persisted perpetual grant as native Always, recording the actual voice channel. A tool-result continuation remains Once-only and requires the content-free interpretation below, not verbatim result playback ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

Read back the exact web URL/host, MCP server/tool, or screen tool and destination provider, and the card's disclosure summary before answering the same captured card, through existing speech-output/privacy policy. If that policy forbids the complete readback, refuse the spoken route and leave native controls available. Bind presentation data to the exact proposal/card and revalidate after playback ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs), [reply owner](../src/Kora.Application/ViewModels/MainViewModel.SpokenToolApprovals.cs)).

Skill MCP invocation readback also names the skill. Tool-result continuation readback names server, tool, text character/line counts, structured-data presence and character/line counts, local or named-provider destination, and Once-only scope. It states that the complete result is shown on screen and will not be spoken ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).
Result text, JSON keys/values, paths and identifiers stay on the exact card. Speech-output/privacy refusal leaves native controls available; decline does not undo an already completed read. Binding, expiry, separate approval phrases, choices and protected-call gates are unchanged ([reply owner](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).

D8e also covers selected-provider tool-result continuations, with the destination provider named in the exact readback. D8f covers governed-Submit metadata consent after naming the subject session, with Once/Session/Always only where offered. Governed page and MCP invocation cards retain the same voice rules ([decisions](Decision_Register.md#mcp-continuation-skill-and-always-spoken-approvals---2026-11-29-d8)).

The 2026-12-03 D9 decision supersedes earlier native-only restrictions for Kora-owned interactions, not external authentication/credential/UAC prompts. Implementation is incremental; existing native-only behavior remains until each bounded route is implemented. No voice route may bypass exact single-target readback, speech/privacy refusal, currentness, typed voice-channel audit or protected-call policy ([product admission](MVP_Scope.md#approved-core-outcomes)).

MCP Connection and tool ToolSelection approval stages now accept Once/Session/Always where offered, or Deny. Readback names the server, exact destination and account/local profile; selected-tool review adds the tool name and schema SHA-256 summary. Connection/discovery and selection remain distinct from invocation authority. The native question call site binds the same readback and revalidates the captured card after playback ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

MCP resource, resource-template and prompt selection/invocation approval cards accept the same offered scopes and Deny. Readback names the server, capability kind/name and outgoing argument names with "values shown on screen", never argument values ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).
Content-continuation cards remain Once-only: name the server, capability kind/name, text character/line counts, block count, resource-identity and template-role counts, and local or named-provider destination. Full content, resource identities and role values stay on screen, never spoken; exact capability metadata and content remain bound to the captured card ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

Bundled fixed-script package cards accept Once/Session/Always where offered, or Deny, after complete package name/version, fixed action, manifest/entry/helper and declared-file identity readback through speech/privacy policy ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).
Refused playback leaves native controls available. Currentness and protected-call gates apply at answer acceptance; typed audit preserves the actual voice channel. Separate computer-power consent is unchanged ([package presenter](../src/Kora/NativeQuestionHost.BundledControl.cs)).

MCP local process launch and owned-root cleanup cards accept spoken Once or Deny only.
Each separate card requires readback of its server, process action, executable path,
held binary/directory identity, working directory and literal argument count (values
shown on screen). Argument and environment values are never spoken. Cleanup readback
preserves its root-only termination and uncertain-exit ownership limits. Speech/privacy
refusal leaves the native card available; exact currentness, protected-call checks and
typed voice-channel audit apply. Voice grants remain Once-only and are consumed without
relabeling their channel ([readback](../src/Kora.Application/Interaction/SpokenApprovalReadback.cs)).

Inventory item selection and argument entry remain separate inputs, not spoken approvals. Eligible MCP argument inputs use one to four bounded string fields, preserving required/optional semantics and omitting blank optional values. Spoken field entry and whole-form submission retain exact readback, speech/privacy, currentness and protected-call gates; serialized arguments are validated before use. Other schemas retain native JSON entry ([input owner](../src/Kora/McpNativeReview.cs)).

External authentication/credential/UAC prompts remain outside Kora voice control.

Script file-access cards accept spoken "allow once", "allow for this session", "allow always", "never allow" and "deny", optionally "for the parent folder" or "for the selected folder", after readback of the script, access, target, full path and scope. Spoken Never allow is perpetual and follows the spoken Always call setting. "Choose another folder" may open the picker; completing it stays a click ([contract](Security_Data_Flows.md#script-filesystem-access-grants---2026-12-05)).

These routes never add source content, arguments or results to diagnostic/audit sinks ([review eligibility](../src/Kora.Application/Mcp/McpReview.cs)).

A protected call includes manual I'm in a call mode, supported enabled Active/Suspected evidence, or enabled Unknown/stale/failed evidence. Teams is an example, not the only supported communication context. With no configured detector/manual state, report detection unavailable and retain normal input rules; do not claim an undetected call is known clear.

When Off during protection:

- Reject spoken approval submissions with a visible explanation; retain the exact pending card for UI approval. Do not consume a grant, change its duration, defer the rejected answer, or reinterpret it through the executing model.
- Continue using applicable existing grants and the selected session level. Safe/Approve-all admissions may run without user approval; blocking speech is not a global execution pause.
- Preserve normal voice commands where independently eligible. This setting does not disable listening, mute speech, or enable call-time capture.
- Reject voice-originated permission-level relaxation during protection. D9 admits the separate exact call-settings voice review only with complete policy-permitted readback, independent voice confirmation and currentness checks; no UI click relabels original voice ([shared owner](../src/Kora.Application/ViewModels/MainViewModel.InCallFeedback.cs)).

When explicitly enabled, allow deliberate voice approval under normal exact-target, readback, expiry and action-specific confirmation rules. During a protected call, an Off setting cannot authorize its own spoken relaxation: require fresh UI initiation and explicit downgrade confirmation. Outside protection, the D9 voice route retains native enable preconditions and separately confirms complete downgrade readback. Feedback and speak-once never enable approvals ([policy](../src/Kora.Application/Communication/CallCommunicationPolicy.cs)).

Recheck call evidence and setting revision atomically at voice answer acceptance. Call entry invalidates an unaccepted voice answer when the setting is Off; it does not revoke an already committed exact grant or invalidate an already accepted user decision solely because the channel is now unavailable. Other content/policy/cancellation checks still apply before dispatch.

Running-turn check-in replies (`keep going`, `keep going for N minutes`, `keep going until done`, `stop this turn`) follow the same rule: during a protected call they are admitted only when spoken approvals are enabled, still need exact single-target readback, and otherwise use the native check-in buttons ([check-ins](Interaction_And_Sessions.md#running-turn-check-ins---2026-11-28)).

Call clearance never accepts rejected speech, answers a card, reopens capture, restores an ended grant, or replays work. UI approval remains available subject to independent unlocked/ownership/presentation policy. While locked, neither channel can approve.

This supersedes `calls.ignoreReusableGrants`: calls restrict the approval channel instead of forcing Once or ignoring reusable grants. The [manual-call implementation](Call_Aware_Speech.md#delivered-bounded-manual-mode---2026-10-07) keeps its independent capture, output and unknown-evidence protections.

## Session UX, Lifecycle, and Races

Permission cards opened from inside a running turn block with **no time limit** ([decision](Decision_Register.md#turn-lifetime-check-ins---2026-11-28)). Their proposals and questions use [`HostInteractionLifetime.UntilAnswered`](../src/Kora.Core/Interaction/HostInteractionLifetime.cs) and retire only on answer, cancellation, or loss of request, session, generation, privacy, call or host ownership; every existing admission check still applies. While a card is open its turn is in a host wait (`using (turn.BeginHostWait())`, or `ModelTurnLifetime.Current?.BeginHostWait()` from a tool callback): context expiry, runtime deadline, check-in interval and transport deadline pause and resume after the decision. This applies to local web-page approval and in-turn MCP reviews; hosted final requests are admitted automatically with audit and have no per-send card. New in-turn card owners adopt the same lifetime and wait scope.

Show the effective level persistently in the compact session view and Sessions workspace, alongside the exact session name/ID. Show protected-call voice eligibility separately: **Spoken approvals disabled during call; UI available**. Never display a fourth effective level or silently replace Approve all with Review all.

The session selector offers three choices with explanations. Approve all carries a prominent warning: **Actions without grants will run without safety review or ordinary approval in this session. No grants will be saved. Independent consent and mandatory protections still apply.** Do not embed an affirmative control in model-authored prose.

Changes name the exact session and old/new level and commit against its current revision. Typed and voice changes require explicit original-user confirmation; picking a level in the native chat composer is itself the original-user decision and applies immediately ([W4](Decision_Register.md#simplified-session-chat-workbench---2026-11-27)). Allow deterministic voice selection outside restricted call conditions and equivalent native UI. Switching windows never changes another session's policy. Provider mode and permission level remain separate controls.

Keep policies in authoritative versioned session storage, not a profile-wide default or provider configuration. Validate known enum/schema and Active-session identity. A known older schema without the feature migrates explicitly to Review all; an unknown/corrupt saved value raises an explicit storage/policy error and blocks dispatch instead of silently selecting any level.

Level changes atomically increment the policy revision and retire undispatched admission receipts, reviewer results, and pending approval cards bound to the previous revision. Report stale interactions and re-evaluate when work is explicitly continued. Do not turn a previously rejected/expired/cancelled proposal into an automatic run merely because the user changes level.

Queued/background steps resolve the originating session's current policy at dispatch, never the foreground session's policy. Done/delete cancels pending reviews/approvals and blocks further admission; Done resets the level in the lifecycle transaction. Already dispatched effects use truthful cancellation/unknown handling, not claims of rollback.

Restart restores validated Active-session policy and applicable exact grants, not volatile verdicts, pending dispatch receipts, consumed Once grants, audio, or interrupted execution. Fresh user continuation re-resolves work. Grant revocation blocks subsequent matching use; Model review/Approve all may still authorize a fresh eligible ungranted proposal under their selected semantics.

Explain revocation versus execution policy clearly. **Revoke grant** is not **stop this action** while an automatic level remains selected. Keep deterministic pause/cancel accessible and offer Review all when the user wants future ungranted actions to require approval; never create a hidden deny-list from grant removal.

## Audit and Correlation

Full audit means every authorization decision and lifecycle outcome is correlated and inspectable, not that raw script, audio, payloads, secrets, or hidden reasoning are recorded. Extend the [trusted typed audit path](../src/Kora.Application/Interaction/HostAuthorizationService.cs) and versioned store schema; ordinary diagnostic properties or file mirrors cannot mint authority.

Record requested and terminal outcomes for:

- Level changes/reset, call spoken-approval setting changes, and rejected/stale control requests.
- Grant matching/use/miss/inapplicability/revocation and explicit Once/Session/Always decisions.
- Reviewer start/completion/failure, validated verdict or rejection, and exact proposal identity.
- Automatic level-based admissions, required consent decisions, denials, cancellation, and dispatch/outcome reconciliation.
- Voice/UI presentation and answer channel, call/setting revision and eligibility, conflicts/expiry, and associated consent authorities.

Use host-owned session/task/request/invocation/proposal IDs and generation/revisions, exact binding digest, decision basis (`existing-grant`, `user-once`, `user-session`, `user-always`, `model-safe`, `approve-all`, `mandatory-denial`), grant/approval/consent IDs when present, level/policy revision, reviewer identity/version and bounded reason codes.

Never invent a grant ID for an automatic admission or infer physical identity from voice/UI. Keep safe labels and digests rather than raw sensitive arguments, paths, scripts, transcripts, tool outputs, or credentials in diagnostic/audit fields. Authorized reviewed artifacts live in the separately governed session artifact store.

Use the layer ActivitySource and source-generated companion logging for implementation. Propagate admitted W3C context through asynchronous review/dispatch; use ActivityLink for deferred work and host-owned durable IDs for business correlation. Model/provider trace fields cannot select a session or grant authority.

Commit policy/grant/consent changes and required admission audit atomically before reporting success or permitting dispatch. Audit/store failure blocks admission; uncertain commits require inspection/recovery without replay. A committed dispatch decision is not an effect receipt; loss of terminal certainty remains Unknown.

## Architecture and Delivery

| Layer | Responsibility |
|---|---|
| Core | Typed level/session policy, decision basis, immutable review request/result and approval eligibility; reuse exact binding and grant validation |
| Application | Shared authorization orchestration, protected level changes, reviewer adapter invocation, combined approval/consent, lifecycle and audit coordination |
| Tools / Definitions | Existing per-action effects and immutable definitions; no policy/grant/reviewer authority |
| Windows | Existing protected store/atomic transactions, admitted script/native mechanisms, device/call observations; no Windows APIs in portable policy |
| Desktop | Session selector/badges, exact approval cards/readbacks, settings and recovery; view models delegate policy decisions |

Implement at the existing authorization/inference/storage seams; do not build a second grant engine or duplicate domain validation. Production automatic admission needs a typed one-invocation authorization basis, not fake OperationGrant records or ordinary diagnostic success messages.

The [roadmap](Implementation_Roadmap.md#ordered-outstanding-work) owns remaining
delivery under D-008/R05, R10/R12, R08/R13, R15 and R11/R16. The policy,
session migration, native controls and bounded reviewer protocol above are not
a pending implementation checklist. Production reviewer qualification and
coverage of each executing route remain open.

Enable a route only after its maintained acceptance checks and independent
runtime/execution/consent gates pass. Preserve atomic lifecycle/control audit,
combined consent, original-channel admission and explicit unsupported states;
neither an experiment nor stale UI grants authority.

## Required Acceptance

The maintained [session permission-level gate](Acceptance_Criteria.md#session-permission-level-gate) is normative. Cover the level/grant matrix for commands, UI, model tools, MCP and generated/stored/multi-script workflows; exact authority and mandatory denials; reviewer isolation and privacy; voice/call combinations; combined consent; races and lifecycle; truthful audit and unknown effects.

Tests use xUnit v3, AwesomeAssertions, fake reviewers/call observations/time/execution and disposable private stores. Real Teams/acoustic/runtime/runner acceptance remains separate from deterministic policy tests. Do not execute destructive scripts, reboot, upload private content, or make unapproved provider calls just to qualify this design.
