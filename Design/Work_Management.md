# Work Management and Request Queue

Status: authoritative work inspection, exact conversation controls and reviewed
cancellation/application lifecycle are implemented; resource-allocation seams
do not qualify production concurrency or model-assisted management. The fixed
local-version queue remains internal compatibility, not a public scheduler.
The [roadmap](Implementation_Roadmap.md#current-delivery) owns delivery status.

Related: [Interaction and Sessions](Interaction_And_Sessions.md), [Architecture](Architecture.md), [Task Lifecycle](Task_Lifecycle.md), [Security and Data Flows](Security_Data_Flows.md), [Acceptance Criteria](Acceptance_Criteria.md).

## Product delivery boundary

The [approved realignment](MVP_Scope.md#approved-retirement-and-simplification) retires productisation of the fixed diagnostic-read scaffold.
Preserve its internal lifecycle/authority checks and inspect/cancel existing work safely; do not create further user-facing diagnostics plans, prerequisite/replacement/reordering preparation or capacity-setting variants as substitutes for useful conversation/tool tasks.

Normal work surfaces should answer what is running, waiting, blocked or pending and let users manage admitted work through shared voice/UI operations. Internal IDs/revisions remain host bindings rather than the required ordinary spoken vocabulary.
Public fixed-read scheduling is removed. The retained internal boundary below does not qualify full task execution or authorize expansions.

## Scheduled sessions

[Accepted design](Decision_Register.md#scheduled-sessions-and-missed-replies---2026-12-27). An automation is one self-contained prompt and a schedule, with its own saved model selection. A reminder is a prompt, not another kind of job. "Remind me in 30 minutes to call John" stores the intent to **notify** the user, not to place a call.

### Create and manage

Use **Workbench > Automations**, voice or session text to list, create, edit, pause, resume, skip, run now or delete. Show state and links to retained runs. Clarify ambiguous targets, dates and references. Review the exact typed or generated prompt, schedule, time zone, next run, model and any online processing before confirming. Saving does not submit the prompt.

- "In 30 minutes" means elapsed time. "At 2:30 pm today" means one instant, not tomorrow if already past. "Weekdays at 9 am" means Monday to Friday; "daily at 3 am" includes weekends.
- Keep recurring wall time in the confirmed zone across travel and offset changes. Skip a nonexistent clock time and use the earlier occurrence of a repeated time. Record instants in UTC and show local times with the schedule zone.
- Start from the originating chat's selection or, for direct creation, the confirmed new-chat default. Save the [service, account binding, model, effort and context](../src/Kora.Core/Providers/ProviderProfileTuple.cs), not credentials or a reference to changing defaults. This selection is independent of [picker favourites](Model_Providers_Memory_And_Knowledge.md#pinned-models).
- Edits affect future runs, not already-created sessions. Revalidate the saved revision before claiming work. Pause or delete prevents new starts, not cancellation or deletion of existing work. Resume schedules future occurrences without backfilling the pause. Skipping consumes just the addressed occurrence.

**Manual editor design target:** [Add and Edit](UI_Workspace_And_Windows.md#automations)
place review in the editor itself. Explicit Save confirms the displayed
definition without a second page. For an elapsed delay, show the projected
run if saved now and anchor the delay to Save, not opening the editor.
This does not remove review for voice or chat proposals.

### Due and missed occurrences

Only the owning running Kora instance evaluates due times. No wake, unlock or separate service is implied. Reconcile on startup and resume as well as while running. For each automation consider the latest unclaimed due occurrence in the missed group, record earlier ones as skipped and never drain a backlog.

| Situation | Required result |
|---|---|
| PC asleep, off or Kora closed at 3 am; available by 3:30 am inclusive | Automatically start only the latest eligible occurrence, at most once. |
| Available at 3:31 am | Offer **Run now** or **Skip** for the latest missed occurrence. No automatic submission. |
| Another run of this automation is still active | Do not overlap it. Recheck the original due time and eligibility when free; do not restart the 30-minute clock. |
| Already claimed, interrupted or outcome uncertain | Reconcile the original claim and receipts. Never treat it as missed or repeat a possible effect. |

Claim each occurrence once across concurrent checks, clock rollback and restart. Persist the claim and bind a fresh session **before** model submission. Copy only the reviewed prompt and model configuration, not the creating chat's history, unsent text, attachments or grants. Apply [scheduled session authority](Security_Data_Flows.md#scheduled-session-authority).

### Blocked runs

A blocked start is **not missed**. Keep the selection visible. Follow [model recovery](Model_Providers_Memory_And_Knowledge.md#unavailable-selected-or-default-models): warn about a still-usable retiring model; never substitute a service, account, model or option. Explain the verified reason and offer the relevant sign-in, availability check or model change.

The original run session owns the issue; Automations links to it. Group subsequent due times blocked by that same unresolved problem without creating daily failure sessions or notices. Once eligible again, resume at the next scheduled time. Fixing a 3 am refusal at 3:10 am does not submit it. **Run now** is a separate deliberate request with fresh checks, never a side effect of repair.

Keep failed, cancelled and unknown outcomes distinct from confirmed non-submission. Follow [restart and reconciliation](Interaction_And_Sessions.md#persistence-and-restart). Unreviewed output alone neither blocks the next run nor causes a retry.

## Passive selected-conversation search - 2026-10-13

The [exact-conversation search](Interaction_And_Sessions.md#delivered-passive-exact-conversation-lexical-search--2026-10-13) reads admitted retained conversation fields under its own role/source contract. Work/AllWork/task/question summaries remain body-free authoritative projections; old receipt history is not retroactively populated with composer messages.

Search, Next, Cancel and Clear issue no control intent, renew no meaningful activity, run no cleanup and change no queue/task/approval/provider/retention authority. Done remains readable without Resume. Query edits and result closure leave memory composer/dirty-draft decisions and current foreground question/voice target independent.

### All Work selected metadata literal Find

The separate All Work UI and its selected-metadata Find binding are retired.
Shared admitted metadata Find and snapshot literal-scanning contracts remain for
their independent consumers. Expanded Sessions instead searches admitted retained
conversation content and locates exact occurrences under its
[conversation/search contract](Interaction_And_Sessions.md).
Neither search nor match navigation grants answer, approval, execution, speech,
clipboard or model-source authority.

## Delivered deterministic local-version queue

The [workspace command boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.Commands.cs) refuses new public diagnostic admission, dispatch, reorder, requeue and pause/resume, including hand-built commands.

Existing records retain exact reviewed inspection/cancellation/removal/clear, without replay or deadline rewriting ([grammar](../src/Kora.Core/Commands/SessionCommand.cs), [commands](../docs/commands-records-and-devices.md#deterministic-local-version-queue)).

The internal scheduler, fixed read actions, private store/domain, configuration validation and historical audit remain maintained infrastructure and test seams, not a public task runner. Direct version/capability/readiness queries are unchanged. General model/tool task management remains the separate proposed outcome below.

### Delivered atomic selected pending cancellation - 2026-10-12

Existing pending entries retain exact-set review and separate atomic confirmation through the [session queue service](../src/Kora.Application/Hosting/SessionQueueService.cs). Selection never includes running effects or another session; cancelled dependents do not disappear, original deadlines/history remain and Unknown stays held.

### Delivered passive cross-session work observation - 2026-10-11

The separate Work/Attention UI is retired. The independently consumed
`SessionWorkspaceService.ReadWorkOverviewAsync` and its domain/storage contracts
remain bounded independent observations, never an atomic global inventory or
all-clear. Source validation, explicit omissions, unavailable/output-bound rows
and passive-read restrictions remain unchanged.

Sessions retains authoritative selected-session task/queue inspection and
reviewed cancellation. Its **Stop all work** control delegates to the same host
review, separate original-channel confirmation and actual resource joins;
closing the UI withdraws presentation, not ownership of an accepted join.

### Waiting-question overview through typed and activated voice requests

The current conversation shows live questions and permission requests in other
sessions, ahead of nonblocking completion/failure notices. Deliberate native
navigation and typed/current-name-activated **open next request** share the
exact-target route. It captures the original live question/presenter, request
currency, access and source identity before deferred lookup; replacement,
expiry, selection or private/control changes refuse rather than retarget.
Each session keeps its own unsent text. Navigation never answers, approves,
resumes, speaks private content or starts capture; full original authentication,
review/readback and channel rules remain with the question.

The retired **show sessions needing an answer** overview request stays reserved
and gives Sessions guidance, not a false saved-work read or model fallback.
**Sessions** opens Chat. **open all work** selects the requests view in
[Activity](../src/Kora/SessionInteractionView.Reviews.cs) for the current conversation.
It does not dispatch or cancel work, or assert that all sessions are idle.
**Refresh requests** and **Check selected request** read current state;
**Stop all work...** requires a separate cross-conversation review. Existing
shared metadata voice contracts are not silently relabelled content search.
See the [user guide](../docs/waiting-questions.md).

## Delivered native authority observation

The [bounded R18 visual broker](Proactive_Interaction.md#delivered-r18-trusted-local-visual-broker---2026-10-09)
consumes these same fixed-profile queue/task/question facts, not model progress
or response text. Broker status/review/dismiss/defer touches only bounded
suppression metadata; it cannot alter FIFO, dependencies, deadlines, receipts,
question targets, meaningful activity, grants or manual dispatch. Category
limits and unavailable broker storage never establish work eligibility or
disable the independent authoritative work snapshot.

The [R14 selected-session work surface](UI_Workspace_And_Windows.md#delivered-authoritative-sessions-work-surface---2026-10-09)
adds a bounded atomic `SessionWorkSnapshot` over delivered queue/task/question
authority. Native and `queue list` use the same host/store snapshot and configured
limits; dispatch eligibility calls the same domain policy as fair scheduling.
All live queue entries plus 25 recent receipts, up to 50 nonqueue task records
and 50 pending question identities carry explicit omitted counts and a complete
64 KiB ceiling. Current admission deadlines derive from their exact audit
receipt, not presentation time. Passive refresh never extends activity or
dispatches; selection never answers or retargets a question. Unknown, blocked
heads, retired admission and no-replay recovery remain distinct observations.
The remaining lanes below are proposed, not enabled by this native increment.

## Two Independent Lanes

Kora has a work-management lane and a task-execution lane.
Management remains available while the executor is planning, waiting for approval, running a tool, or cancelling.
A bounded scheduler admits one task per Kora session and multiple independent sessions concurrently; management inference is not a task executor.
The execution limit is configurable within verified capability, initially proposed as two, with resource leases and per-session isolation.

The management lane:

- Routes general requests to a new session unless clearly related to an Active session; explicit session targeting wins.
- Interprets requests against the addressed session's task and queue.
- Proposes queue additions, edits, ordering, removal, replacement, or clarification.
- Submits explicitly admitted typed host lifecycle proposals, including
  shutdown/restart, without approval or execution authority.
- Answers current-work and remaining-work questions from an authoritative ledger.
- Routes approval replies to the correct task and request.

Execution lanes perform admitted session tasks' isolated model/tool workflows.
Management cannot run task tools, acquire arbitrary context, or approve task actions.
Host-owned, explicitly requested context capture still uses the context broker.

The app -> model -> app contract in
[Commands, Tools, Skills, and Model Interaction](Commands_Tools_And_Skills.md)
does not expand management authority. Management receives the minimal
authoritative ledger/status snapshot and proposes typed management operations;
it does not load skill instruction bodies or inherit executable-tool definitions.
The task runtime performs admitted skill/tool iteration and receives approved
structured results. Direct status presentation and runtime state queries reuse
host-owned query services while enforcing each caller's data scope.
Approval replies are correlated to the existing host prompt, not interpreted
by management inference as permission to create a grant.

The delivered [general-request destination operation](../docs/session-routing.md#untargeted-requests)
separately discloses the exact original input and bounded Active metadata before
optional local-only relatedness advice. The user can instead choose an exact
destination without advice or cancel. Destination acknowledgment and ordinary
submission remain separate; advice consent cannot authorize an answering provider,
source transfer, queue editing or task replacement
([routing admission](../src/Kora.Application/Hosting/SessionRouting/SessionRoutingService.cs)).

## Contextual Decisions, Not a Fixed Queue Prompt

Use the model to decide what a new utterance means when context makes that decision clear.
Do not ask "queue or replace?" on every request.

| User request explicitly addressing a busy session | Expected interpretation |
|---|---|
| "Also explain this other exception" | Queue a separate task if its source is clear |
| "Do that before the documentation update" | Reorder the identified pending tasks |
| "Forget the documentation update" | Remove the uniquely identified queued task |
| "Stop this and explain the new exception instead" | Cancel the active task and prepare its replacement |
| "What are you currently working on?" | Report active task, stage, and any wait/blocker |
| "What do you have left to do?" | Report known remaining active steps and queued tasks |
| "Change that one" with several possible targets | Ask a targeted clarification |

These are examples, not permission to cancel or replace work merely because a new task seems more interesting.
The model proposes typed operations with task IDs and an expected ledger revision.
Kora verifies that targets exist, the proposal matches the user's request, and applicable constraints are satisfied.
Ambiguous targets, unclear replacement intent, dependencies, or unavailable context require clarification.
Never silently merge, drop, or change the meaning of a request.
Acknowledge accepted decisions with the task label and queue position; the user can correct them.

Exact stop/cancel controls and basic ledger status have a deterministic local path.
They do not wait for the management model, task runtime, tool, or network.

The delivered addressed remaining-work operation completes a passive host answer through **What work remains?** on one selected native conversation or the [exact typed/current-name activated grammar](../docs/commands.md#ask-what-remains-in-one-conversation).
Setup status remains separate; neither Work-panel navigation nor opening All Work substitutes for the answer ([native owner](../src/Kora/SessionsViewModel.RemainingWork.cs)).

The [query owner](../src/Kora.Application/Hosting/SessionConversationService.RemainingWork.cs) captures body-free pending and running facts together under the existing conversation owner gate, then fences durable task/question facts and volatile revisions again.
The [projection](../src/Kora.Application/Hosting/SessionRemainingWorkAnswer.cs) distinguishes durable/source times, known host steps, ordinary FIFO positions/holds/expiry, pending questions and unresolved Unknown/Interrupted records.
Manual ordinary dispatch, failure/cancellation recovery and application lifecycle holds are observed independently; the passive answer neither releases a hold nor renews an original deadline.

The sources are not a fictitious globally atomic plan. Omitted records, accepting originals, absent workers and unavailable steps remain explicit; missing volatile ownership never proves durable completion.
Changed sources refuse publication rather than inferring absence. Execution, queue state, source activity, retention and grants are unchanged; no provider/model/tool/resource dispatch is part of this query ([query](../src/Kora.Application/Hosting/SessionConversationService.RemainingWork.cs)).

### Reviewed local remaining-work answer

The optional native model operation selects one source conversation and a different existing Active idle answer conversation.
Its [ledger-specific review](../src/Kora.Application/Hosting/RemainingWorkManagementReview.cs) discloses the unchanged question, complete body-free evidence, model policy, exact local catalogue selection, destination and answer retention before separate one-use confirmation.

The [owner](../src/Kora.Application/Hosting/RemainingWorkManagement.cs) admits one local tools-none attempt with a 32 KiB complete input, 4 KiB complete output and independent fifteen-second caller deadline. Unfinished inference and cancellation callbacks retain ownership until physical join. There is no remote route, automatic retry, provider fallback, history assembly or management mutation.

The original source observation expires after ten seconds and is never renewed by review or confirmation. Changed source facts, private authority or expiry refuse publication even if the provider returns.
Longer inference may therefore finish without a publishable answer; the fifteen-second deadline is an upper bound, not a promise of source validity ([source owner](../src/Kora.Application/Hosting/SessionConversationService.RemainingWork.cs)).

Only complete bounded ordinary task/question observations without diagnostic queue records qualify. Every exact task identity/revision, question and volatile lane/source/private fence is revalidated.
The separate answer's canonical writes can advance the global authority head, so this operation compares the complete addressed source records instead; the deterministic global-head validator remains unchanged ([scoped validation](../src/Kora.Application/Hosting/SessionConversationService.ManagementAnswer.cs)).

The answer destination retains the original question and genuine ASSISTANT answer through [canonical reviewed-source submission](../src/Kora.Application/Hosting/SessionConversationService.cs), with actual terminal readback or truthful unavailable/unconfirmed output.
Evidence itself remains volatile; answer text may repeat disclosed metadata. This does not change the no-save local-context contract or permit cross-session history/attachment reuse.

The [dedicated composition](../src/Kora/RemainingWorkManagementComposition.cs) has no qualified adapter by default and cannot borrow ordinary execution qualification. Qualified fakes exercise implementation only. MG1/PV1 capacity/account/SDK/native/billed-cost evidence remains independent E/Q, not blanket implementation prerequisites. No profile or `work.clear` authority is enabled.

The [native opt-in](../src/Kora/SessionsViewModel.ManagementAnswer.cs) starts disabled for each new private view. Disabling it revokes outstanding review/answer presentation; asynchronous physical joins remain owned. No device preference or management-mode permission is created.

See the [native interaction](../docs/sessions-window.md#optional-local-model-answer-about-remaining-work). Exact manual status/stop and typed/current-name activated remaining-work answers remain independent; this model-disclosure increment is native-only.

The proposed bundled session-lock skill has a narrowly host-admitted priority
control path; this does not grant management inference executable-tool access
or waive the future action-specific approval gate. Today direct exact lock
calls the Windows API without that gate; model-suggested lock asks for approval.
See [Bundled Skills](Built_In_Skills.md).
Standalone lock uses [durable control-session binding](Built_In_Skills.md#standalone-lock-work-session-binding)
without routing inference; window selection never supplies Session authority.
For [power proposals](Security_Data_Flows.md#management-power-proposal-authority),
the deterministic host lifecycle controller owns all-session review,
approval/countdown and gated fixed-worker dispatch. M/E propose only.
If management inference fails or is unavailable, show the limitation and ask explicitly how to handle an ambiguous new request.
Local-only mode does not call a remote management model.

## Management Operating Envelope and Degraded Mode

The [bounded native conversation consumer](Interaction_And_Sessions.md#delivered-exact-session-conversationcomposer-foundation--2026-10-12)
is not a fixed-read queue profile or a provider execution slot. It creates
fresh exact-session original-user task/content intent atomically, refuses
other live/Unknown/question work and invokes current configured turn admission.
No model exists in the production catalogue; retained user content receives a
truthful unavailable task/HOST status. There is no adapter execution, bootstrap
fallback, aggregate session quota, automatic retry or retained-history context.
Queue counts/settings/readiness do not grant provider/resource permission.

The management lane is optional inference around a mandatory deterministic host core.
The delivered bounded session core now accepts exact typed/activated-voice
`session list/status/inspect/create/rename/done/resume`, with `session help`,
through the existing guarded durable workspace service. IDs and explicit
revisions, never titles or selected windows, address controls. Reads describe
only existing authority and task/question records; they do not infer progress,
queue work, generally cancel effects or restore approvals. Fresh user lineage/control
intents, live privacy/ownership/origin/revision checks and lifecycle blockers
remain required. Protected-call voice mutations are explicitly unavailable.
See [the bounded syntax](../docs/commands-window-tasks.md#bounded-exact-id-session-commands).
This closes no scheduler, inference, concurrency or full work-routing gate.

The delivered exact task extension adds factual `task status/inspect` by
session/task ID and explicit revision/generation/question-bound cancellation
of only the already admitted current-run local-version pre-dispatch wait.
Native selection-bound inspect/cancel uses the same workspace workflow, not
a model or separate executor. Task/question/audit authority is consolidated
into one transactional store; answer/cancel/admission races cannot produce
a dispatch after committed cancellation. Previously dispatched, terminal,
Unknown, expired, foreign and previous-run work is not silently cancelled.
No remaining-step inference, scheduling, workers, task tools or replay is
added. See [the exact controls](../docs/commands-window-tasks.md#bounded-exact-id-session-commands).

Exact session list/select/new/Done/delete and cancel/stop/pause/clear commands, direct session/task-ID operations, queue listing, and factual ledger status never require management inference.
When inference is unavailable or budget-limited, an ambiguous request receives native choices such as Queue, Replace current, or Cancel; it is never guessed, dropped, or treated as task approval.

Initial per-profile limits:

- At most one management inference request in flight.
- Input selection and the complete serialized outbound model body are each capped at 32 KiB UTF-8 bytes, including system/framing/history overhead; the complete typed proposal JSON is capped at 4 KiB UTF-8 bytes. Output overflow or schema failure degrades explicitly, never truncates into a committed proposal.
- The host inference deadline is 15 seconds from dispatch, independent of SDK send/abort acknowledgement or provider completion. Setup/authentication are separately cancellable host flows, not hidden inside that allowance.
- No automatic provider retry is admitted. The initial single-inference management profile forwards at most one inference attempt per request, enforced at the final request boundary; an explicit user retry is a new bounded request. Typed management proposals still reach host validation, but a result-to-model continuation would require a separately proved budget/profile.
- Remote management is capped at 30 calls per rolling hour. Reaching the cap activates deterministic degraded mode and reports when capacity returns.
- Provider cost/quota/rate-limit responses never consume task approvals, switch providers, or borrow the execution session.
- Queue/status controls remain responsive while the provider is offline, signed out, throttled, over budget, or prohibited by local-only policy.

Provider enablement requires evidence that independently schedulable task and management sessions are allowed by the pinned SDK/API behavior, account tier, terms, and rate limits.
Record the tested version/tier and estimated worst-case management usage; do not claim concurrent management when the provider serialises or forbids it.
Users can disable model-assisted management, in which case deterministic choices are always used.

R02's loopback proof passed the byte/deadline boundaries and independent
conversations, but observed SDK retry attempts despite the error-abort hook;
the final request gate blocked them. These observations support the host
envelope above, not an approved hosted provider. Start with a fresh isolated
management conversation per request; cumulative-history reuse requires its
own budget/isolation evidence. Unconfirmed termination quarantines the
affected inference request/conversation rather than releasing its slot based
only on SDK acknowledgement; deterministic controls remain available.

[R02-MG1 and R02-PV1](Implementation_Roadmap.md#r02-runtimeprovider-follow-up-gates)
separate .NET host-envelope proof from account/provider permission, actual
concurrency, service quotas and billed-cost validation. The
[technical continuation](Runtime_Provider_Feasibility.md#management-remains-optional-and-host-bounded)
does not expand the experiment's status-only schema into production approval
or execution authority. Implement deterministic management first; do not
make it wait for hosted-model enablement.

The separate [actual .NET MG1 proof](../experiments/r02-dotnet-management-proof/README.md)
now passes for the explicitly approved **released NuGet SDK 1.0.16** and the
unchanged RT1 native 1.0.90 minimal HTTP/stdio bytes. The original source-built
RT1 artifact did not reproduce here; its hashes and historical evidence were
not rewritten. The user approved the released profile separately, and all 45
RT1 control-point regressions were repeated before MG1. No byte equivalence
between those SDK artifacts is claimed.

MG1 measures complete UTF-8 requests at 32768/32769 bytes and complete typed
JSON at 4096/4097 bytes, real held inference and stalled native abort
acknowledgement, 30 actual failed runtime attempts plus a new request at the
exact rolling-hour boundary, cancellation/deadline/retry admission races and
an independent manager while two execution conversations remain held.
Unknown computation/effect termination remains quarantined after SDK
acknowledgement; local choices/status/cancel do not wait for it. A socket
closure is only connection evidence, not physical computation stop or rollback.
R13 must carry these limits into host-owned dispatch, target/revision validation
and truthful receipts using R04 identities/audit/no-replay contracts. The
fixture has no production ledger, task slots, resource leases, account capacity
or approval authority; RT2/PV1 and production admission remain separate.

## Authoritative Work Ledger

The host ledger records admitted intent, original session/task identities, observed state, questions, decisions and terminal outcomes. Queue policy and source revisions remain authoritative inside the host; ordinary controls do not expose engineering predicates as a separate product.

Retired fixed-read replacement workflows do not create new tasks. Retained history and safe cancellation remain governed by the [compatibility boundary](#delivered-deterministic-local-version-queue). The [workspace service](../src/Kora.Application/Hosting/SessionWorkspaceService.cs) and private store, not model text or presentation selection, resolve authority.

## Queue and Dispatch

### Ordinary submitted conversation turns

The [ordinary conversation owner](../src/Kora.Application/Hosting/SessionConversationService.Pending.cs)
accepts another explicitly submitted request to an exact existing Active
conversation while its previous turn runs. Acceptance physically retains the
immutable original USER body and task intent with the existing typed audit.
Qualified admission captures the original provider/account/model, policy,
serialized context and reviewed instruction sources before reporting queued
position. Unqualified providers return their existing unavailable outcome,
never a success-shaped queued fallback. Questions, approvals, hosted review,
MCP and other specialized operations retain their separate admission fences.

Arrival order is authoritative, with at most ten pending requests per session
using the existing domain maximum. There is no new queue-settings product,
allocator, reorder surface, eviction or aggregate storage quota. The existing
100-message session and complete input bounds still apply. Concurrent admission
to the same session is explicitly refused until the first acceptance completes,
not silently replayed. Independent sessions have independent admission lanes.

#### Stop and send

An ordinary prompt can instead use [**Stop and send**](Decision_Register.md#send-while-an-answer-is-running---2026-11-29).
The single exception to arrival order is that this prompt is placed directly
behind the turn dispatching at its acceptance, ahead of earlier pending prompts,
which keep their relative order. Acceptance uses the same retention, admission,
limits and expiry as Queue. Only after the prompt is accepted does the host
request cancellation of that one dispatching turn through the existing audited
running-turn cancellation, waiting for its lease if source revalidation has not
yet registered it. A refused or terminally denied prompt stops nothing.

The owning [cancellation lease](../src/Kora.Application/Hosting/ConversationCancellationLease.cs)
serializes cancellation admission with the dispatch commit and exact readback.
If cancellation wins first, the original intent completes as Cancelled without
provider dispatch; if dispatch wins, cancellation re-observes only that same
lease's committed task revision. Explicit cancellation controls reject a stale
target at entry, but a Stop admitted against the current exact target follows
that lease's own intent-to-dispatch transition while waiting. Private control,
source, session, generation, freshness, task and typed audit are revalidated
before acceptance; neither route may follow a different lease
([regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.StopAndSend.cs)).
Neither provider execution nor cancellation-callback joins hold this transition.

That accepted cancellation does not set the failure dispatch hold. A stopped
turn that ends in any other non-success outcome, a cancellation that is not
accepted, and existing manual, failure, clear and lifecycle holds still hold
dispatch. When cancellation is not accepted, the prompt remains accepted behind
the still-running turn and the caller receives an explicit not-stopped outcome
([outcome](../src/Kora.Application/Hosting/ConversationStopOutcome.cs)). The
Settings Send default, the Send arrow, the Voice default and a leading spoken
phrase select the mode; none renews authority or skips the queue's own holds.

Eligibility is bounded by both the existing thirty-minute pending default and
the **unchanged original context/source authorization expiry**, whichever is
earlier. In particular, ordinary local input still has its original fifteen-second
context lifetime; queueing does not turn it into thirty-minute consent.
Expiry retains a denied HOST/task outcome without resource acquisition or
provider dispatch. A fresh explicit request/review is required, not automatic
deadline extension. The active provider budget remains owned by the runtime
and begins at dispatch.

#### Fresh review of expired ordinary local text

The [fresh-review operation](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)
supports one retained USER originally submitted through **Answer locally (no tools)**,
with host-recorded bare ordinary text provenance and exact **Denied / ContextExpired**
before any execution record. The [source contract](../src/Kora.Core/Conversation/ExpiredOrdinaryRequestSource.cs)
requires both the immutable message and matching terminal task evidence. Task status
alone never establishes no dispatch. Both sources must belong to the current Active
session generation; history from before Done/Resume remains readable but cannot
create this review. Legacy/unclassified rows, ordinary tool-capable
Send, hosted, file, clipboard, MCP, reviewed context, instruction/evidence-bearing,
interrupted, dispatched and uncertain sources are unavailable through this operation.

In the expanded Sessions conversation, select one actual current original USER row,
review its complete unchanged body, no-dispatch evidence, historical source channel,
exact Active target and current local provider/profile, then separately confirm one
genuinely NEW native ordinary request. The [native review](../src/Kora/SessionsViewModel.ExpiredOrdinary.cs)
does not prepare a composer or retry the old identity. Historical model/account/profile
values absent from the source remain explicitly unknown, never inferred from current
defaults. The new record attributes the original request/channel separately from its
fresh LocalUi initiator; a voice source cannot acquire renewed voice authority by click.

Review/decline performs no retention, activity renewal, task admission, provider call
or resource acquisition. Confirmation uses the [ordinary FIFO transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Conversation.cs),
new host request/task IDs, unchanged body and normal limits. The new fifteen-second
context starts at the NEW confirmation, not review or historical submission. The old
request/task, expiry, HOST outcome and history remain unchanged. An expired new request
also cannot renew itself or dispatch automatically. Time spent revalidating confirmation
consumes this same new context lifetime; validation does not reset its deadline.

The bounded subset consumes no old context, memory, instructions, evidence, consent
or grants. An applying session instruction requires its independent current source-use
route, not silent omission or implicit reapproval. Source/task/session generation/
metadata, selected original, unsent input revision, native input/capture, privacy,
ownership, call, current provider/profile/policy and held-lane revisions remain frozen
until acceptance. Once physically accepted, receipt presentation may retire the
selected historical row without revoking the accepted worker. Its exact stored
source/task/session, input revisions, privacy, ownership, provider and original
deadlines still revalidate through dispatch and terminal retention. Genuine input
edits remain revocation, not presentation changes or renewed authority.
Changes, cancellation, review expiry or replay require fresh review. One-task output
selection cannot be combined with this source-review route; its independent ordinary
request review remains unchanged. Manual and recovery dispatch holds remain independent:
confirmation may join their held FIFO but clears neither. **Release manual dispatch hold**
and **Resume held dispatch** each invalidate an older fresh review; release applicable
holds first, then review again. [Portable regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ExpiredOrdinary.cs)
and [native/private-store regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ExpiredOrdinary.cs)
exercise actual expiry through new admission and a genuine fake-runtime answer without
enabling production providers, recreating diagnostic queue commands or claiming a
historical resource join.

Only successful, confirmed terminal retention after the preceding physical
resource join permits automatic next dispatch. Failure, pending/active
cancellation or uncertainty holds the addressed lane; **Resume held dispatch**
is deliberate and cannot renew original authority. The exact ledger transaction
also refuses a later request before an earlier live intent or alongside another
dispatched turn. Unknown/unclassified work and pending questions cannot become
queue authority. The existing runtime allocator alone owns execution resources;
pending turns acquire no lease and the queue never waits globally for other
sessions.

Before dispatch, the same original source/session/generation/metadata,
privacy/control, provider policy/profile/qualification and context fences run
again. No later global setting, foreground selection, new history, grant or
unseen prior answer is substituted. Invalidated authority becomes an explicit
denied or unconfirmed/held recovery outcome, never a renewed grant or fallback.
Deferred execution uses a fresh activity linked to the captured admitted context
while retaining the host-issued request/channel and trusted typed audit.
Bodies and reviewed sources are not telemetry.

Sessions and compact conversation share factual pending position, the submitted
USER input, exact selected pending cancellation and held/resume controls.
The same [lane owner](../src/Kora.Application/Hosting/SessionConversationService.Pending.cs)
also supports an independent, deliberate **Pause ordinary dispatch** for one
exact Active conversation, including a healthy lane with no pending requests.
It suppresses the next ordinary start decision after the physical terminal join;
a turn already selected for dispatch or running continues unchanged. New
submissions retain the same provider qualification, immutable original source,
FIFO, message/byte bounds and original authorization expiry. Native waiting
rows show their original expiry, not a renewed deadline.

**Release manual dispatch hold** clears only the typed original-user manual
reason. **Resume held dispatch** clears only the separate failure/cancellation
recovery hold; when both exist, both require their own deliberate operation.
Neither action clears storage, Unknown, permission, source, consent, privacy or
expiry fences. An expired/invalid head cannot be skipped to dispatch a later
request. Expiry is denied without acquiring resources; fresh input/review is
required, never renewal or replay. Manual start decisions are not action approval.

Independent pending expirations may finish concurrently, but each terminal
receipt and readback remains bound to its exact original request, task, session
and channel. Another request's terminal state cannot confirm or replace it.
The fixture captures the exact request-local receipt before awaiting its typed
terminal-completion hook; concurrent completions cannot retarget that capture.
The fixture serializes capture and terminal publication separately, with the
original admission callback checked by the pre-terminal hook after the await.
Revocation there leaves the original message/task pair unchanged, even when
another request has already completed.
Both terminal rows derive from that one immutable receipt through the shared
request-local helpers, preserving the original generation, sequence and UTC
timestamp as well as identity and body. Awaited concurrent-expiry regressions
check exact terminal revisions and both retained message and task readbacks.
The request-local fixture regressions cover both [interleaved expirations](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ManualDispatch.cs)
and [pending/executing terminal interleavings](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Pending.cs)
for UI and activated-voice origins, without provider execution or retained answers.

The [exact typed/activated-voice adapter](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)
uses `session dispatch status|pause|resume <session-id>` and the same admitted
manual-control action as native Sessions/compact. Current input, channel,
private control, exact session/generation/metadata, host-run admission and lane
revision are host bindings; no model is needed or authorized to create this
control. Done is not resumed, no session is created and pause/release itself
does not renew activity, change history/context, grant permission or invoke a
provider. The holder is volatile to this host run and generation, not durable
authority; restart recovery of older pending work is unchanged.

This is ordinary conversation control, **not** the retired public fixed-read
diagnostic queue pause/resume, reorder or settings product. Those command
operations remain denied. There is no global pause, second scheduler, new
queue policy setting or task-stepping execution approval. See the
[user controls](../docs/sessions-window.md#ordinary-conversation-dispatch-hold)
and [behavioral regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ManualDispatch.cs).

Cancellation wins atomically against dispatch, preserves submitted history and
unrelated requests, and has zero provider/egress/resource effects for that
pending turn. Active cancellation stays with the existing running-turn owner.
The [exact pending cancellation owner](../src/Kora.Application/Hosting/SessionConversationService.Pending.cs)
retains its initiating original-user admission through terminal commit and readback,
using the existing canonical pending-only session/metadata guard rather than
borrowing the original submission's independent source. Source retirement or a
changed target before commit leaves the original intent unconfirmed, without a
cancelled receipt. Source retirement after commit leaves the durable Cancelled
record intact but refuses confirmed readback; it is not rollback or retry.
Both cases retain the recovery hold and leave running/unrelated work untouched
([UI/voice boundary regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Pending.cs)).
The [native Mark done decision](Decision_Register.md#manage-historical-conversations-and-stop-on-mark-done---2026-12-29)
is a separate user initiation. Pin the original running lease, queue revision
and ordered waiting set at the gesture. Deny new dispatch for that session,
stop and join the current answer, then cancel the captured waiting requests
through their workers. Preserve message text and audited cancellation receipts.
Any change, partial failure or uncertain receipt prevents Done. Restore cannot
rebind the old queue. The separate pending-clear review is unchanged.
Logical cancellation and caller observation retirement do not release physical
resources; the service retains and joins its workers, quarantining uncertain
late output through the runtime. Restart uses existing Interrupted/Unknown
history recovery and never replays pending requests.

The composer clears only after real accepted intent, then remains available
for another request or independent memory-only unsent text. Selection changes
after acceptance do not retarget submitted work; results remain in the original
conversation. This is bounded implementation, not new provider/hardware
qualification, foreground-relative voice authority, effect execution or
revival of the retired diagnostic scheduler.

### Delivered Stop All submitted work

`stop all work` and the explicit native All Work control share the existing
host-owned full-set review and physical-join owners. This is not a bounded
overview operation: opening, Refresh, Find, selection and close remain passive.
Separate current original-channel confirmation is required before exact pending
withdrawal/running cancellation. The reversible review hold releases only its
own reference; acceptance retains joins through view closure and failures.
Already dispatched compatibility reads finish rather than pretend to cancel.
Results identify completed, partial-unconfirmed, stale, cancelled or truly empty
reviews, never a persistent global pause or future cancellation grant.
See [interaction contract](Interaction_And_Sessions.md#stop-all-submitted-work-while-staying-open).

### Clear ordinary pending work only

The [ordinary lane owner](../src/Kora.Application/Hosting/SessionConversationService.PendingClear.cs) completes a distinct **Clear queue** operation for one explicitly addressed Active conversation. It is not Stop All, active-turn cancellation, or the retired public fixed-read diagnostic scheduler.

Review captures every current never-dispatched pending identity, FIFO position, count, original expiry, session generation/metadata and lane revision in a complete body-free snapshot. Original bodies remain separately inspectable through the existing conversation reader. Review/discard changes no dispatch hold, task, history, grant, retention or provider state ([native regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.PendingClear.cs)).

Separate original-source confirmation closes admission/dispatch only for that lane's transaction. The canonical [terminal transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Conversation.cs) additionally requires the exact current session/metadata and an undispatched intent; the existing workers retain Cancelled USER/task/audit receipts and join their readback. Running or already-dispatching work and other conversations are not cancelled.

New arrivals, dispatch, expiry, ownership/private/control/channel/call/input changes invalidate review rather than selecting replacements. Acceptance cannot renew any original request, acquire a provider/resource lease or clear an independent manual/recovery hold. Partial durable effects and unconfirmed readback are enumerated per original; no rollback, replay, physical-stop or durable all-clear is inferred ([boundary regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.PendingClear.cs)).

Native Sessions/expanded conversation and [exact typed/activated commands](../docs/commands-records-and-devices.md#clear-one-ordinary-conversations-pending-work) share this owner. An activated review can be separately confirmed natively without replacing its original voice source; a new capture that retires that source requires fresh review. Model/source prose confers no control authority ([routing regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.PendingClear.cs)).

Clearing reviewed pending work retains an existing manual hold and the cancellation recovery hold independently; releasing either cannot release the other. Changing a manual hold invalidates the captured lane review ([composition regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.PendingClear.cs)).

Terminal observer failures are logged and retained as unconfirmed completion, not faulted orphan workers or successful clearing. Confirmation joins the captured workers through terminal notification delivery. Failure of the final clear notification preserves every per-original outcome with a partial/unconfirmed operation result; durable originals remain inspectable and no replay is permitted ([observer regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.PendingClear.cs)).

Passive remaining-work inspection does not consume or invalidate a pending-clear review. Confirmed clearing invalidates the earlier remaining-work observation; a fresh answer reports the remaining running owner and independent dispatch holds without cancelled FIFO entries, new writes or an inferred all-clear ([native composition regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.PendingClear.cs)).

### Broader proposed management policy

- Proposed initial capacity: 10 pending entries, configurable. Full means ask the user to remove/defer work; never evict silently.
- Default order is arrival order. Contextual reordering requires a clear user instruction and acknowledgement; the delivered bounded route is the separately reviewed exact adjacent pending pair above.
- A task needing clarification keeps its position and blocks dispatch at that position until clarified, removed, or explicitly deferred.
- Explicit dependencies must succeed before dependent work starts. Failed, cancelled, expired, or unknown prerequisites block dependent dispatch.
- A queue entry's execution eligibility expires after 30 minutes waiting by default; notify the user and release active context references, retaining its request/expiry as session history. Extending/requeuing requires a new decision and context revalidation. User-configured lifetimes follow [User Configuration](User_Configuration.md).
- The active-task deadline begins when dispatched, not while queued.
- Normal successful completion dispatches the next ready entry automatically by default, after policy/context revalidation; user-selected manual dispatch adds a start decision. Queuing or approving dispatch is not action approval.
- Failure, cancellation, or unknown side effects pause automatic dispatch and explain why. The user can resume or explicitly choose a replacement.
- A cancellation request immediately pauses the addressed dispatch; deliberate exact voice or UI confirmation completes cancellation while preserving unrelated pending entries.
- "Clear the queue" for ordinary conversation requests uses the delivered pending-only operation above; reviewed removal is from dispatch, not history.
- "Stop all work" uses the delivered reversible full-set review above; it does not clear retained history.
- "Pause the queue" blocks new dispatch without suspending/cancelling the active task; resume still revalidates dependencies/policy.
- A replacement waits for host-side execution quiescence. If remote work may still be running, report the uncertainty and require an explicit decision before dispatching more work.
- Scheduling mutations, execution-slot acquisition, and canonical shared/exclusive resource leases are atomic host operations. Concurrent proposals with stale revisions are re-evaluated, not blindly replayed.
- Writes to different declared resources can proceed concurrently; conflicting reads/writes, OS lifecycle, and unknown effects require enforced exclusive coordination or rejection.

## Context and Approval Timing

Bind explicit "this clipboard" requests to the requested immutable snapshot at admission; do not read a later clipboard value silently.
If source selection is ambiguous, clarify before capturing it.
Session/queue interpretation receives only permitted bounded descriptors and the context required to identify the work, not all snapshots or tool outputs.
Raw clipboard, retrieved documents, tool results, rendered content, and skill instruction bodies are never sent to management inference.
Host-derived task IDs, safe labels, state, dependencies, and the authenticated user management utterance are structurally separated; untrusted task labels cannot become management instructions.
Any inferred cancellation, replacement, removal, or reordering proposal pauses at explicit voice or UI confirmation rather than mutating the ledger directly.

At dispatch, revalidate context existence/expiry, identities, dependencies, tool capabilities, policy, and any changed write base.
Missing/expired context requires a fresh selection or recapture decision.
Approval to add/reorder a task is not approval to transmit its content, execute a tool, apply a patch, or commit.
Task action approvals are obtained at the relevant execution point and are never shared with another queued task.

## Interaction and Recovery

Native question terminal state and completion now share a [private publication boundary](Interaction_Fallback.md#synchronized-native-terminal-publication---2026-10-12). Concurrent original/external committed-cancellation channels retain the actual Cancelled receipt; an earlier genuine withdrawal or failure still wins. Later privacy/source closure clears presentation without relabelling committed work or granting dispatch authority.

Management status uses the same visual/TTS presenter but has its own response identity.
An explicit status question takes speech priority; task execution continues and its visual progress remains visible.
Call-aware policy still gates that speech; priority does not bypass suppression or a separate prompt's approval identity.
Do not overwrite an approval card with a queue acknowledgement, or interpret a queue clarification reply as action approval.
Only one voice prompt is foreground at a time, with session/task/prompt IDs, revision, and expiry.
Changing voice focus withdraws generic spoken eligibility; explicitly addressed valid UI cards remain usable in other sessions.
The [cross-window focus contract](UI_Workspace_And_Windows.md#selection-voice-focus-notifications-and-concurrency) specifies target presentation, clearing/expiry, late updates and no automatic handoff to another session's pending question.
A verbally targeted background approval is re-presented/revalidated before accepting its action-specific confirmation.
Do not silently extend an action approval's expiry while managing the queue.

Deleting a session first pauses its work, then requires exact affected-work/data voice or UI confirmation and the lifecycle checks in [Interaction and Sessions](Interaction_And_Sessions.md).
Done archives, dismissal hides, and deleting removes retained content; these are different operations.
Restart restores readable request/ledger history with interrupted/unknown work, never automatically replays queues or approval tokens.
Pending-request/context execution expiry does not erase durable history or extend session retention.

## Required Concurrent Session Execution

### Ordinary-session resource allocation implementation

The [host allocator](../src/Kora.Application/Dependencies/RuntimeResourceAllocator.cs) issues single-use, owner-checked resource leases before [ordinary retained dispatch](../src/Kora.Application/Hosting/SessionConversationService.Execution.cs). Legacy qualification admits only one exclusive execution across unknown physical resources, including hosted single-flight runtimes; it never implies capacity two.

The ordinary-conversation maximum is now a separate [validated device-local preference](../src/Kora.Core/Configuration/ConversationExecutionLimit.cs), bounded to one or two (default desired maximum two). It does not reuse or reopen retired fixed-version queue settings.
[Settings and original typed/activated commands](../src/Kora.Application/ViewModels/MainViewModel.ConversationExecution.cs) review the exact current/proposed maximum and shared scope, then separately confirm through the [same audited preference owner](../src/Kora.Application/Configuration/ConversationExecutionConfigurationService.cs).
Review and registration do not dispatch, evict or cancel work.

Each resource admission captures an immutable budget. Waiting work revalidates current confirmed preferences before reservation and dispatch; its ceiling is the smaller of captured and current demand.
Raising the preference cannot expand an already captured budget; lowering it never cancels executing work, but blocks future dispatch until resources fit.
Reservation order does not imply execution order: an older reserved lease must also fit around every already dispatched lease, including cancellation-ignoring work awaiting physical join.
Saved-state drift or unconfirmed writes hold new admission, not active joins ([allocator](../src/Kora.Application/Dependencies/RuntimeResourceAllocator.cs), [consumer regressions](../tests/Kora.Application.UnitTests/Dependencies/RuntimeResourceAllocatorTests.Configuration.cs)).

The [typed host resource observation](../src/Kora.Core/Conversation/ConversationResourceStatus.cs) distinguishes configured/captured maximum, exact qualified ceiling, effective ceiling, lease/wait counts and FIFO/configuration/resource blockers.
The native conversation shows the last factual admission check, not model progress or a promise of free capacity.
Settings cannot claim a qualified effective capacity before exact runtime/profile admission; provider limits and unclassified exclusive resources still win ([presentation](../src/Kora/SessionsViewModel.ConversationCancellation.cs)).

The trusted [runtime qualification seam](../src/Kora.Application/Dependencies/IRuntimeCapacityQualification.cs) can supply current exact provider/account/profile/runtime-generation evidence for two independently owned transports and canonical shared/exclusive resource identities. The allocator rejects unknown identities, shared-resource/profile conflicts, duplicate session ownership and reused active transports. It bounds FIFO waiting to ten requests and at most fifteen seconds, within original context expiry.

Waiting/running/Stop use the [same exact-request cancellation owner](../src/Kora.Application/Hosting/SessionConversationService.Cancellation.cs). Cancellation does not release resources before physical join; each original request joins only its own lease. Failed joins or release-audit failures quarantine affected resources, preventing reuse rather than claiming cancellation or rollback. Required content-free acquisition/release/quarantine audit uses the existing typed audit sink.

[Reviewed tool-skill submissions](../src/Kora.Application/Hosting/SessionConversationService.ToolSkills.cs) use that same retained-execution join, not an additional host-wide wait. Caller shutdown retains source ownership until the exact dispatched turn joins. Resource admission refusal retains the exact unavailable receipt without dispatching a provider or fetching a page; an unconfirmed owned join still prevents terminal success.

Reviewed stop-and-delete observes the same exact resource join before deletion. A failed physical join or required resource-release audit remains **Stop unconfirmed**, not work-stopped success; confirmed resource closure with an unconfirmed terminal receipt remains **Work stopped; not deleted**. Neither outcome permits deletion or waiting on another session's resource.

This is implementation, not new profile qualification. [Production composition](../src/Kora/OllamaModelProviderFactory.cs) supplies only existing independently qualified single-execution registrations; no production two-capacity qualification source is composed. [Deterministic consumer regressions](../tests/Kora.Application.UnitTests/Dependencies/RuntimeResourceAllocatorTests.cs) exercise admitted capacity two without enabling or advertising it for physical hardware/providers. Exact two-capacity enablement evidence remains required.

Bounded independent session execution, including writes to different resources, is required in the revised Slice A3 design.
Unrestricted parallel agents or multiple concurrent tasks within one session are not implied.

Before enabling it, prove session/task-context isolation, per-task cancellation, enforced resource conflict coordination, dependency checks, provider concurrency budgets, and fair scheduling.
Read-only tasks can still disclose data or contend for model/hardware resources; each retains its own egress controls.
Writes to a shared repository/resource remain exclusive, with base revalidation against outside changes.
Approval prompts remain session/task-scoped; only speech targeting is serialized, not explicitly addressed UI responses.
The ledger keeps identity independent of queue position and records observed resource-wait/provider-limit blockers without inventing progress.
