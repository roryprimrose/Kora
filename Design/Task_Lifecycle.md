# Task Lifecycle and Recovery

The [approved source-bound Details presentation control](Decision_Register.md#exact-opted-in-details-presentation-question---2026-11-06) is a separate non-executing host task.
It never advances to DispatchRecorded, enters a worker/provider queue, renews activity or modifies its original completed task.
Accepted Yes precedes confirmed native reveal; unconfirmed reveal is not success, and retirement never claims cancellation of original work ([store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.DetailsOffers.cs)).

Status: durable task observation, admitted model-turn execution and reviewed
work/application lifecycle controls are implemented. The complete effect queue,
worker termination and script-backed skill lifecycle remain gated.
The [roadmap](Implementation_Roadmap.md#current-delivery) owns current delivery;
the fixed local-version queue below is retained internal compatibility.

Related: [Architecture](Architecture.md), [Security and Data Flows](Security_Data_Flows.md), [Acceptance Criteria](Acceptance_Criteria.md).

## State Model

The [native exact-session conversation foundation](Interaction_And_Sessions.md#delivered-exact-session-conversationcomposer-foundation--2026-10-12)
atomically retains the fresh original user body and task IntentRecorded with
required typed audit before configured provider-neutral admission. Its current
no-qualified-model outcome is a terminal **Unavailable** task and separate
HOST Unavailable conversation status, never Succeeded execution or an invented
assistant answer. A separately qualified local admission now reaches the
[bounded admitted answer workflow](Interaction_And_Sessions.md#bounded-admitted-local-answer-execution---2026-10-20).
It records DispatchRecorded on that same original task before the single-use
host run, then atomically commits validated assistant content, exact terminal
task and required audit. No second control session/task or approval is invented.
Cancellation/timeout after dispatch conservatively retains Unknown certainty;
source/commit uncertainty cannot publish an answer and dispatched restart is
Unknown without replay. No runtime is newly qualified or effect dispatch enabled.
[Explicit session management](Decision_Register.md#manage-historical-conversations-and-stop-on-mark-done---2026-12-29)
does not require retrying a [verified historical attempt](Security_Data_Flows.md#native-history-retry-boundaries).
Only deliberate native Mark done stops the captured answer and cancels waiting
messages. It waits for terminal receipts. Neither this nor a subsequent Restore
changes earlier outcomes, replays work or permits automatic archive or deletion.
When a prior native Copilot dispatch recovers without an answer, the exact
recovery record can support those explicit actions. An independent message
requires its own gesture and [fresh admission](Security_Data_Flows.md#native-history-retry-boundaries);
the earlier request stays Unknown and is never sent as automatic context.

Unsent conversation text is input, not pending execution or a saved document.
It is saved when its conversation closes or Kora exits and restored when next
opened; save/clear receipts do not renew authority or meaningful activity.
Restart recovers an incomplete original submission as Interrupted (or Unknown
only for actual dispatch uncertainty), retaining its content without retry,
draft auto-submit or request replay. Uncertain commit/receipt remains held and
visible; no new worker/queue/cancellation authority is inferred.

The delivered fixed read-only queue records Pending, Running (admitted
dispatch, not independent proof of an effect), Succeeded/Failed, exact
pre-admission Cancelled/Removed and restart Interrupted/Unknown projections.
Expiry is a visible non-dispatchable pending projection, not a silent deletion.
The [reviewed current-run replacement](Work_Management.md#authoritative-work-ledger) removes one exact expired stored Pending entry, retaining Removed queue history and a Cancelled old task.
A separate fresh request/task becomes IntentRecorded/Pending at session tail with current confirmed future pending lifetime. Original IDs/deadlines/prerequisites remain unchanged; existing dependents stay blocked on the old task. No expiry extension, replay, automatic dispatch or previous-run recovery is added.
Queued identities and revisioned task transitions share the atomic required
authority audit. A lost or rejected receipt remains unverified, never an
inferred success, cancellation or automatic retry.

See [the bounded queue contract](Work_Management.md#delivered-deterministic-local-version-queue).
The active budget begins only on admitted dispatch, not during queue time or
an existing pre-dispatch admitted question wait. The fixed synchronous version
read admits no in-task wait, effect/resource lease or runtime callback; general
wait/deadline cancellation and effect/provider qualification remain unavailable.

The [internal compatibility settings](User_Configuration.md#delivered-bounded-fixed-local-version-queue-settings-r10r13) retain pending capacity 1-10/default-reset 10 and fixed read-only slots 1-2/default-reset 1 for future internal admission only; public scheduling/configuration routes are removed.
Lowering capacity does not evict/reclassify pending work; lowering slots does not cancel/reinterpret active work.
Pending lifetime is 1-120 integer minutes/default 30 for future enqueues; active budget is 1-60 integer minutes/default 5 captured at future admission, including old pending work without changing its pending metadata. Already-admitted/Unknown/terminal records retain original precise deadlines; legacy admissions remain five minutes.
The actual monotonic callback budget and persisted UTC projection share original dispatch authority. Equal/late versions are suppressed; cancellation drains callbacks and uncertainty quarantines, not physical termination/replay ([durable enforcement](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteSessionQueueTests.ActiveDeadline.cs)).
The broader proposed limit table below does not enable current-task/apply-now extensions or general two-slot execution.

Assistant startup and release/debug takeover obey [Instance Coordination](Instance_Coordination.md): one exclusive active owner, explicit quiescent transfer, and no task/grant/listening replay on return.

The revised MVP permits bounded concurrent Kora sessions, one executing task per session, plus per-session pending work and an independently responsive management lane.
Session Active/Done lifecycle and persistence are separate from task outcomes; see [Human Interaction and Persistent Sessions](Interaction_And_Sessions.md).
Requests enter a ledger as Queued or Needs Clarification before dispatch to Preparing.
Voice capture/transcription feeds management independently of the active task's state.
Voice capture and playback have their own states; stopping playback does not necessarily stop task execution.
Task Idle does not mean the microphone is closed: a separate voice state can be Wake Listening after consent.

```text
Queued -> Preparing
            |
            +-> Awaiting Clarification -> Preparing
            +-> Awaiting Approval -> Preparing / Running
            `-> Running
                  |
                  +-> Awaiting Approval -> Running
                  +-> Completed
                  +-> Failed
                  `-> Cancelling -> Cancelled / Outcome Unknown
```

Any non-terminal state can fail or receive cancellation.
An approval denial cancels the pending action; the task can continue only if a safe alternative is explicitly selected.
There is no implied retry with another destination.

Speech output moves independently through queued, speaking, stopped, and finished states.
Partial visual output may appear during Running and remains labelled incomplete until terminal success.
Queueing, contextual routing, dispatch, and status semantics are defined in [Work Management](Work_Management.md).

## Explicit failed-conversation recovery

The native failed-request review admits a deliberately new ordinary request,
not replay or a transition of its predecessor. An exact retained version-2 USER
message and matching terminal task revision supply immutable input and recorded
original provider selection. They do not supply current execution, consent or
egress authority. Legacy/pre-dispatch failures without that provider record
remain explicitly unavailable; unknown, interrupted, cancelled, timed-out,
successful and live sources cannot be relabelled confirmed failure.

Review freezes the current original-session provider/account/profile
expectation under existing private control and the ordinary 60-second review
lifetime. Separate one-shot confirmation carries the typed failed source through
ordinary acceptance, the settled FIFO lane and final host source validation.
Source/task/message revision, session, provider/default/profile/account and
privacy changes require fresh review or denial, including immediately before
physical dispatch. Existing model-context expiry and each hosted final-byte
consent remain independent. No original context deadline is invented or renewed.

The original terminal failure and user input remain unchanged; one new task
retains only its genuine new terminal answer/outcome. Held lanes still require
their existing explicit Resume, and queue bounds, resource ownership, joins,
late-output suppression, audit and retention are unchanged. No live-predecessor
Application lifecycle review counts the new attempt once through its ordinary
submission lifetime, whether running or pending. Confirmed shutdown holds
admission and joins the original producer; it neither replays the failed task
nor dispatches a cancelled pending retry. No live-predecessor
exemption, handoff transaction, automatic retry/backoff, fallback, mutating-tool
replay, composer replacement, disk autosave or new permission is introduced.

## Bounded agent observation result inspection

Canonical local agent submissions explicitly opt into the existing six-ID retained observation path ([agent consumer](../src/Kora.Application/Hosting/SessionConversationService.Agents.cs)). A genuine successful final answer retains its exact host callback bytes with its original conversation request, independently of model prose. Other reviewed custom-context routes remain excluded ([submission](../src/Kora.Application/Hosting/SessionConversationService.cs)).

The existing Sessions native/named observation links inspect that exact historical item without querying the tool again, including after restart or Done. Runtime availability and `ToolLoopQualified=false` are recorded observations, not enablement or execution authority. The reader retains its existing no-copy, no-speech, no-context/egress and private-source withdrawal rules ([reader](Information_Display.md#detailed-information-surface)).

Denied, unavailable, unknown, cancelled or unconfirmed agent terminals do not acquire an assistant answer or retain earlier callback output as successful evidence. Retained input/task/status remains inspectable. Recovery uses a fresh original-source/task/session review and separate invocation confirmation, not consumed consent or replay of the failed task ([user operation](../docs/agent-results.md)).

## Request Interpretation and Tool Results

[Commands, Tools, Skills, and Model Interaction](Commands_Tools_And_Skills.md)
defines the shared voice/typed app -> model -> app path.
Preparing resolves relevant tool definitions and enabled pinned skill summaries.
A skill selection resolves a workflow, not an approval or an independent script
dispatch. Every tool/task proposal reaches host validation and its applicable
grant gate before Running.
Awaiting Clarification supplies missing intent/inputs; it never satisfies
Awaiting Approval. Approval replies stay bound to the host proposal.

The [bounded local observation clarification](Interaction_And_Sessions.md#local-read-only-conversational-clarification---2026-10-26) waits inside the same dispatched conversation task and physical provider ownership. One exact SingleChoice answer resumes the same provenance-bound loop; complete prior tool exchanges, unique call IDs, monotonic rounds and cumulative bytes/calls/deadline are not reset. The existing 15-second turn deadline includes the question wait ([adapter](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.cs), [transport](../src/Kora.Windows/Dependencies/WindowsOllamaToolTransport.cs)).

Cancellation withdraws continuation and late output immediately but retains physical resource ownership until the question/voice/provider operations actually join. Stale session/generation/profile/source, expired or foreign question receipts cannot resume or retain an answer. No request replay, approval conversion or successful-effect claim follows a choice or cancellation ([host execution](../src/Kora.Application/Dependencies/ModelTurnHost.cs), [native join](../src/Kora/NativeQuestionHost.Conversation.cs)).

Running records correlated structured observations/receipts and returns
approved bounded results to the task runtime for continued reasoning.
The final model answer is presentation, not evidence of a completed effect.
Denied/cancelled/failed/unknown results remain explicit; cancellation prevents
late calls and responses from resuming the task.
Exact local commands can query or control the same host services without
inference; effect-specific approval still applies.

The bounded R05 [question](../src/Kora.Application/Interaction/HostQuestionService.cs)
and [authorization](../src/Kora.Application/Interaction/HostAuthorizationService.cs)
services now commit answers/approvals/consumption against exact host
request/session/task/question/proposal revisions through an atomic
storage/audit abstraction. They have no dispatch callback and do not advance
an actual task to Running. A foundation approval/use receipt is neither an
execution token nor evidence of an observed effect.
The [R04/R05 durable adapter](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.cs)
now consolidates task/question/audit authority under one existing private
lease, held from committed-intent validation through the single COMMIT. Questions/grants,
typed audit, lifecycle generations and current host observations commit in a
single interaction database. Done/resume/authority removal invalidate old
scoped authority; Active restart preserves generation, but previous-run
snapshots must be freshly host-resolved. Perpetual records remain independent.
This is not the general task queue or pre-effect gateway: native immutable
review, live source resolution and adapter/worker immediate revalidation
must still block new admission before actual dispatch. Failed audit/storage commits produce no
admitted receipt; OperationCanceledException means rolled back, while lost
commit certainty throws a storage error and prohibits blind retry.
Real effect cancellation, interrupted-run reconciliation, native review and
immediate pre-effect revalidation remain production integration gates.

The delivered bounded local-version exception places its native question
before `DispatchRecorded`. A host-owned current-run wait binds the exact
task/question and session generation; labels are not admission authority.
The exact answered-key gateway alone commits dispatch. Native selected-task
and exact typed/activated-voice cancellation share the workspace workflow and
atomically commit terminal `Cancelled`, the revised cancelled question,
target observation revocation and required typed audit. Generic task writes
cannot bypass that gateway. Previously dispatched and Unknown work remain
unavailable for cancellation; ordinary callbacks/SDK acknowledgements never
certify termination. Restart recovers incomplete work without replay or
reactivating previous-run waits. No general queue, worker termination,
task deletion or runtime management follows from this exception.

The [native terminal publication boundary](Interaction_Fallback.md#synchronized-native-terminal-publication---2026-10-12) synchronizes closed state with its receipt across cancellation, decisions, denial and failure. An original continuation cannot report Denied after committed cancellation won publication; earlier withdrawal remains fail-closed. Later clearing still invalidates answer dispatch eligibility and never establishes physical termination.

## Wake Listening and Command Capture

Voice states are Muted, Wake Listening, Awaiting Conversational Reply,
Capturing Command/Reply, Transcribing, Session Locked, and Unavailable.
Wake Listening is the primary ready state after explicit setup consent; push-to-talk is optional.
The [microphone consent and enablement matrix](Security_Data_Flows.md#microphone-consent-and-enablement-matrix)
governs first launch, ordinary restart, unlock/resume and failure recovery.
Saved ongoing consent is not transient enablement: consent withdrawal persists,
while manual disablement and recovery holds last for the run.
If speech/wake dependencies are missing, the host reports Unavailable and opens [Environment Setup](Environment_Setup.md), rather than claiming listening readiness or falling back to cloud capture.
No configured/usable microphone opens a native device-choice question with mouse answers under [Interaction Fallback](Interaction_Fallback.md).
Endpoint loss invalidates capture/transcript generations and offers recovery without cancelling unrelated task work; reconnection never silently restores capture.

- Say a currently active name ("Kora" by default) to activate, then speak the command either immediately or after the activation cue.
- Only the local wake detector processes ambient audio. A rolling pre-roll of at most 2 seconds remains in memory and is overwritten continuously.
- On activation, preserve trailing command audio from the buffer; exclude the wake word and unrelated pre-activation audio from transcription.
- Provide a visible capture transition and a short non-speech cue that does not clip the command or re-trigger detection.
- Wait up to 5 seconds for command speech, then abandon an empty activation without calling the runtime or reading context.
- End a spoken command after 1 second of trailing silence, or at the 60-second capture limit.
- Unsolicited requests, late follow-ups after reply eligibility expires, and
  speech with no unique host question start with the current active name or
  optional push-to-talk.
- After Kora speaks a unique host-owned foreground question, it may enter
  Awaiting Conversational Reply for the configured 15-second default. During
  that bounded turn, schema-valid replies omit the name. One accepted answer,
  timeout, cancellation, target change, or gate loss closes capture; another
  host question creates a new turn rather than extending the old microphone.
- During running tasks, local controls are handled immediately. The independent manager routes other requests to the explicitly addressed/clearly related Active session or a new session, while the host scheduler enforces concurrent-slot and resource limits.
- During TTS, keep local wake detection active with playback echo rejection. User activation stops TTS and captures the command; it does not by itself cancel the task.
- When Windows exposes a supported system-output/loopback reference, correlate all device playback, not only Kora TTS, and reject commands attributable to local media or conference output. If that proof is unavailable, disclose the limitation and prefer headset/PTT for disruptive controls.
- If playback rejection cannot be established, suspend TTS and explain why; wake activation remains available with visual output.
- After capture/transcription, return to Wake Listening if consent is still active, independently of task execution or approval waits.
- A mute control closes microphone capture and clears buffered audio. Voice cannot unmute a closed microphone; use the explicit UI/control.
- Lock, sign-out, or suspend closes the microphone and clears audio buffers.
  Normal authoritative unlock restores only the previously enabled mode after
  confirmed closure and fresh microphone-matrix gates: PTT readiness or a
  separately qualified fresh wake-only generation, never interrupted capture.
  Sign-out, suspend/resume and other recovery failures require explicit re-enabling.
- Windows Locked/Disconnected/Unknown state overrides all activation requests; locked-session microphone policy is independent of the skill that requested a lock.

Wake detection is not identity verification or permission to execute an action.
The [accepted trust boundary](Security_Data_Flows.md#trust-boundaries) does not require authenticating every speaker or disabling consequential voice merely because system-output correlation is unavailable.
Optional learning uses only separately consented new activated-command samples under [its local profile contract](Security_Data_Flows.md#optional-local-frequent-speaker-learning), never ambient wake audio or archived conversations.
Rename/alias-mode changes follow [Custom Activation Names](Activation_Name.md): validate the whole active set, commit a new audio generation atomically, and invalidate removed-name callbacks without changing consent.
Optional local speaker verification is only a profile-owner confidence signal for privacy decisions; it never supplies an approval or action grant.
False activations with no valid command end locally; recognised commands still pass normal context and action controls.
Conversational reply audio follows the same memory-only transcription
lifecycle as activated command audio and is bound to the exact host question
generation. It is never general ambient transcription or authority to route a
new request.
When owner-aware private speech is enabled, sensitive status and context use a
neutral visual notice for `Uncertain`, `NotOwner`, or `Unavailable` confidence,
rather than spoken disclosure. Absent/disabled protection leaves
baseline voice under normal content/output/call policy; missing verification
alone never adds a mandatory speaker check.
Safety-preserving stop-speech, mute, pause-dispatch, and lock controls remain available without owner matching.
Lock intentionally prioritises confidentiality over availability and remains
callable without speaker authentication, but under the proposed common
execution gate it still needs action-specific approval. Priority dispatch
does not bypass the gate. Today exact direct lock is ungated and
model-suggested lock requests approval; media-loopback rejection, availability
disclosure, and false-activation tests also matter.

## Voice Controls

| Intent | Behaviour |
|---|---|
| "Stop speaking" | Stop TTS and clear its playback queue; task continues |
| "Cancel task" | Pause the identified task/tool dispatch immediately; exact affected-work voice or UI confirmation completes cancellation/revocation |
| "Lock the machine" | Proposed: invoke the fixed bundled lock skill through the common action-specific gate as a priority session control; enforce microphone shutdown on the actual Windows lock event. Today exact direct lock calls the Windows API without that gate |
| "Shut down the computer" / "Restart the computer" | Open a fixed local power proposal; require matching action-specific voice or UI confirmation, safe handling of all sessions, mandatory OS checks, and a cancellable host countdown |
| "Hide Kora" / "Show Kora" | Change presentation only; do not mute, exit, or alter active work |
| "Exit Kora" / "Restart Kora" | Graceful app lifecycle action; explicitly confirm affected pending/active work, never substitute computer restart |
| "What are you currently working on?" | Report the active task, observed stage, and blocker without interrupting execution |
| "What do you have left to do?" | Report known remaining active steps and queued work; explicitly identify unknowns |
| "Do that next" | Contextually move the uniquely identified pending task next; clarify ambiguous targets |
| "Cancel the queued documentation update" | Remove the identified pending entry; do not cancel unrelated work |
| "Clear the queue" | Pause the addressed dispatch and present affected entries; require exact voice or UI confirmation before removing dispatch eligibility, not history |
| "Resume the queue" | Resume paused dispatch after revalidation and any required uncertainty decision |
| "Pause the queue" | Stop new dispatch while the current task continues |
| "Stop all work" | Delivered: reversible host full-set review across sessions, separate matching-original-channel confirmation, exact pending withdrawal/running cancellation and physical terminal joins; keep Kora open, preserve existing lane holds and retained history |
| "Stop" | Stop TTS immediately and pause new dispatch; destructive task cancellation requires the separate confirmed cancel flow |
| "Repeat the summary" | Replay the current safe summary without rerunning tools |
| "Use the clipboard" | Capture a new snapshot; do not reuse an old snapshot silently |
| "Explain the next item" | Navigate the existing result without rerunning the original task |
| "This session is done" | Resolve live work explicitly, then archive with history retained and session grants revoked |
| "Delete this session" / "Clear this conversation" | Pause its work, preview the exact retained data, and confirm by voice or UI before lifecycle-safe deletion |

Equivalent visual controls are always available.
Questions/clarifications accept mouse-based typed choices under the same prompt identity, expiry, validation, and approval rules, including when voice input is unavailable.
The intents above are spoken after a current active name ("Kora" by default, for example "Kora, stop") or optional push-to-talk.
See [OOTB Phrase Catalogue](OOTB_Phrases.md) for aliases, confirmation phrases, application lifecycle, and maintenance commands.
Push-to-talk during TTS stops playback before capturing a new utterance.
Wake-triggered interruption during TTS is included from Slice A; general wake-word-free barge-in is not.
Windows session lock is a narrowly host-admitted lifecycle control, not another general task executor.
See [Bundled Skills](Built_In_Skills.md) for script identity, error handling, and locked-session behaviour.
Its [standalone binding rule](Built_In_Skills.md#standalone-lock-work-session-binding)
creates and commits a new control work session without routing inference;
Session approval needs that Active identity, never a selected-window shortcut.
For [power proposals](Security_Data_Flows.md#management-power-proposal-authority),
M/E submit intent only; the host owns all-session review, approval, countdown
and fixed-action dispatch through the admitted gateway/worker.
Kora may also initiate eligible speech without a user utterance; see [Proactive Interaction](Proactive_Interaction.md).
Unsolicited responses require a current active name or optional PTT.
Schema-valid replies during a live host-opened conversational turn are the
bounded exception and route only to that trusted prompt, never an unbounded
listening window.
Every speech path applies [Call-Aware Speech](Call_Aware_Speech.md), including requested answers and audible activation cues.
The user can configure the call policy verbally or request one identified response aloud; visual fallback remains available while gated.

## Transcription and Clarification

- Show recognised text before actions and expose a voice correction path.
- Do not rely on a confidence score that the selected engine cannot actually supply.
- If an action target, quantity, destination, or approval is ambiguous, ask for clarification.
- Read back the resolved high-impact action and show its exact parameters.
- Background audio or uncertain "yes" must not satisfy an unrelated approval.
- Optional speaker confidence can enforce an explicitly selected spoken-approval/private-output preference, but matching alone is not approval or strong authentication.
- Voice approvals address the presented foreground proposal; explicit UI responses address their visible valid card. Both bind the same session/task/proposal revision and expiry.

Routine non-action answers need not add a confirmation prompt after every utterance.
The primary clipboard flow already contains a context/destination review when remote processing is required.

## Defaults and Bounds

These are initial proposed defaults and must remain visible/configurable where appropriate:
Supported user-adjustable ranges and verbal operations are defined in [User Configuration](User_Configuration.md); fixed safety controls remain non-overridable.

| Limit | Default | Behaviour at limit |
|---|---|---|
| Ambient wake pre-roll | 2 seconds | Overwrite oldest audio; never persist or transmit it |
| Speech start after activation | 5 seconds | Abandon empty activation locally and return to Wake Listening |
| Command endpoint | 1 second trailing silence | Stop capture and transcribe the activated command |
| Activated/PTT utterance | 60 seconds | Stop capture, notify user, transcribe captured audio |
| Plain-text clipboard snapshot | 256 KiB UTF-8 | Reject with size and options; no silent truncation |
| Individual model-bound tool result | 64 KiB UTF-8 | Return bounded excerpt/reference and mark truncation explicitly |
| Active task | 5 minutes excluding user approval/clarification waits | Cancel work and report deadline |
| Approval/clarification wait | 2 minutes | Expire request and cancel pending action |
| Tool invocation | 60 seconds unless registered otherwise | Cancel invocation; classify side-effect certainty |
| Local worker cancellation grace | 5 seconds | Terminate its tracked process tree if still running |
| Spoken summary | At most 3 sentences and 80 words | Offer voice navigation for details |
| Pending request queue | 10 entries, configurable | Explain capacity and ask which work to defer/remove; no silent eviction |
| Pending request lifetime | 30 minutes | Expire execution eligibility, notify user, release active context references; retain history |
| Session automatic archive | 24 inactive hours; configurable | Mark Done only after live/uncertain work is safely resolved; preserve history |
| Session automatic deletion | 30 inactive days; configurable | Lifecycle-safe removal of session content/artifacts/indexes; passive browsing does not reset activity |
| Concurrent session tasks | Proposed 2; configurable within verified limits | Queue fairly and expose provider/resource blockers; do not exceed the admitted budget |
| Management inference | 15 seconds | Report timeout and offer explicit queue/replace clarification; local controls remain available |

Context packing respects the selected runtime's actual limits.
Required input that will not fit causes an explicit error or a user-approved reduction; it is not silently dropped.
When a referenced result is unavailable to a runtime, Kora offers a permitted bounded selection rather than an inaccessible reference.

The [delivered ordinary turn check-in interval](User_Configuration.md#delivered-future-ordinary-conversation-deadline) is a host-owned device preference, not the retired compatibility queue product.
Its consumed subset excludes clarification turns, which keep their fixed budgets.
Newly dispatched ordinary turns capture the interval once, never while pending, and only while the immutable original context is still current ([dispatch](../src/Kora.Application/Hosting/SessionConversationService.Execution.cs)).

Ordinary turns have **no whole-turn limit** ([decision](Decision_Register.md#turn-lifetime-check-ins---2026-11-28)).
After each interval of active time the host posts a non-blocking check-in; the turn keeps running. Keep going, keep going for chosen minutes and keep running until done are audited answers that reschedule or remove later check-ins.
Stop is the ordinary audited running-conversation cancellation: late success is suppressed, owned resources are joined and the terminal outcome is truthful; logical cancellation is not physical provider termination.
An unanswered check-in retires with the turn and is never replayed
([check-in owner](../src/Kora.Application/Hosting/OrdinaryTurnCheckIns.cs), [regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.CheckIns.cs)).

Blocking user decisions inside a running turn are host waits. Permission cards have no time limit (`HostInteractionLifetime.UntilAnswered`) and retire only on answer, cancellation, or loss of request, session or ownership.
While one is open, the turn's context expiry, runtime deadline, check-in interval and transport deadline pause, and resume afterwards ([turn clock](../src/Kora.Core/Dependencies/ModelTurnLifetime.cs)).
Fixed-limit turns (clarification, specialized source and maintenance workflows) keep their limits, measured in active time.

## Cancellation Semantics

Cancellation:

1. Marks the task cancelling and blocks new invocations.
2. Revokes unused approval tokens.
3. Clears the task's command audio, stops its own playback where active, and requests its runtime/tool cancellation without stopping another session's work.
4. Stops tracked local workers after their grace period.
5. Suppresses late output from changing the visible final state.
6. Records action receipts and any uncertain side effects in the originating session; other sessions' speech/work are not implicitly cancelled.

Task cancellation clears command audio but does not revoke wake-listening consent; return to Wake Listening unless muted, locked, or unavailable.
Stopping all microphone listening is a separate explicit mute operation.
Cancelling active work preserves the queue but pauses automatic dispatch; cancellation does not immediately start the next request.
Replacement waits for execution quiescence and resolution or explicit acknowledgement of uncertain remote effects.

Closing the ordinary submitted-conversation owner closes new admission before
requesting cancellation. A failing cancellation callback does not release that
owner: shutdown still joins every captured submitted worker and its physical
provider/resource completion before disposing lane admission and the lifetime
source. The callback failure is diagnosed without its content and propagated
after cleanup; repeat disposal observes the same failed terminal operation,
not a retry or successful shutdown. Pending requests cannot dispatch and late
answers cannot become retained success during that join
([regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.PendingShutdown.cs)).
If a submitted worker itself faults, shutdown still joins physical work and
retains that failure; it cannot invent a terminal receipt for the failed worker.

Native **Refresh running work** observes only the running owner, not the
independent submitted-work lane. Finding no running owner preserves the observed
pending requests, exact pending selection, recovery Resume and manual-hold
controls. The user can still deliberately cancel an exact held pending request
without dispatching it or changing unsent input.

An awaited running inspection may publish only into its original private
revision, exact selection and current inspection attempt. A newer observation,
Stop, navigation or source retirement fences both late results and late errors;
an obsolete failure cannot erase a newer Stop or joined terminal receipt.
A current failure explicitly withdraws its unconfirmed running target, and a
fresh deliberate read recovers it. The shared Sessions/compact owner and
[behavioral regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.RunningInspection.cs)
preserve existing exact-task audit and physical-join rules; no provider,
permission, retention or runtime enablement changes.

Cancellation cannot undo a completed write or prove a remote operation never ran.
If a remote service acknowledges only request cancellation, Kora reports that remote completion may still occur.
Late receipts can refine the action record without turning a cancelled task into a successful one.

R02 observed a non-cooperative admitted tool completing after SDK abort
acknowledgement. Block new dispatch and provider egress for the cancelled
generation; quarantine uncertain inference and retain Outcome Unknown until
receipt/reconciliation. See the [runtime continuation](Runtime_Provider_Feasibility.md)
and [management envelope](Work_Management.md#management-operating-envelope-and-degraded-mode).

## Failure and Retry Rules

| Failure | Required response |
|---|---|
| Microphone unavailable | Show device error; offer device selection; do not switch to cloud capture |
| Wake detector unavailable | Show verbal activation as unavailable and offer repair/setup; optional PTT remains usable but does not satisfy the Slice A release gate |
| Playback echo rejection unavailable | Suspend spoken output, explain the device limitation, and retain wake activation and visual responses |
| Clipboard unavailable/empty | Explain capture result; offer retry after user changes source |
| Speech/model runtime missing | Show setup requirement and affected capabilities |
| Authentication expired | Suspend affected call; use supported sign-in flow |
| Context transmission denied | Keep content local; offer a compatible local runtime or cancel |
| Tool denied or schema changed | Do not invoke; explain the denied scope or required review |
| Runtime disconnected | Retain incomplete output with failure label; no silent provider switch |
| Write target changed after approval | Reject stale action and regenerate/review proposal |
| Tool timeout after possible write | Mark outcome unknown and offer read-only reconciliation |
| Worker crash | Fail its invocation, contain UI impact, show diagnostic reference |

At most one automatic retry is allowed for a classified transient read-only operation, within the original deadline and unchanged permissions.
Management inference is a stricter exception: no automatic retry is allowed;
the host final request gate must block SDK retry attempts independently of
error hooks under [Work Management](Work_Management.md#management-operating-envelope-and-degraded-mode).
Do not automatically retry writes, process executions, or requests with unknown outcomes.
A write may be retried only after reconciliation and a fresh user decision, unless the tool has a tested idempotency contract.

## Builder Lifecycle

The MVP Builder creates and improves declarative user skills by voice; it never updates Kora's code.
See [Skill Authoring](Skill_Authoring.md).

1. Clarify the voice request and registered tool dependencies.
2. Read the selected user skill revision, or begin a new staged package.
3. Generate/refine a proposal and show its diff with a spoken summary.
4. Run built-in structural/dependency validation and simulated examples.
5. Approve the exact revision and revalidate the unchanged base and safe destination.
6. Save through the bounded skill-store writer; track partial application explicitly.
7. Separately review and enable the validated revision for future invocations.
8. Admit any real trial as its own task under ordinary permissions.

If validation fails, retain the proposal and failure result; do not save or enable it.
Rollback is another write and must not overwrite unrelated edits.
Editing a user skill does not activate it automatically; activation requires dependency/policy validation.
The MVP never launches a build, writes application code, or modifies tool implementation/configuration to satisfy a skill dependency.
Future external repository build/test, commit, or push capabilities each require separate approvals and application-integrity enforcement; none may target Kora.

## Restart and Recovery

The bounded R04 composition persists exact local version-query requests with
fresh host request/session/task IDs, intent, dispatch and a terminal receipt.
The receipt establishes that this offline local query returned; it is not an
OS-effect receipt, API-acceptance receipt or proof that speech playback ended.
Required request evidence is admitted before dispatch and terminal evidence
before success commit. A terminal evidence/commit failure leaves the dispatched
record eligible only for Unknown recovery, not replay.
Startup recovery admits independent correlated audit/diagnostic evidence before
committing intent-only Interrupted or dispatched/unverified Unknown, in a
fresh trace retaining the durable host IDs. A cancellation acknowledgment or
late callback cannot produce a success receipt. The batch is limited to 100;
additional incomplete work produces an explicit startup/recovery failure.
The subsequent durable interaction slice supplies a bounded grant/question
store and minimal session authority; it still supplies no general session/task
queue or automatic retention/deletion implementation. Readable pending history
does not bypass recovered Interrupted/Unknown task state, and reopening a
store cannot dispatch or consume anything.

Restart does not resume actions or replay approval tokens.
Session history, artifacts, requests, and content-bearing ledger evidence are restored for reading on restart, not automatically dispatched.
An app restart applies the ordinary automatic listening policy after fresh
readiness checks and saved ongoing consent under the
[microphone matrix](Security_Data_Flows.md#microphone-consent-and-enablement-matrix);
persisted device preferences select the route but do not bypass ownership,
session, permission, device, asset, or call-policy gates.
Persisted task metadata marks interrupted non-terminal tasks as interrupted, with unresolved side effects where applicable.
Permitted retained conversation/context snapshots remain available under session retention and current source access, but reuse requires freshness, policy, and egress review.
Offer read-only reconciliation for a persisted remote operation ID when the connector supports it.

Recovery must never manufacture a successful result from missing evidence.
