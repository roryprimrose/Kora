# Proactive Voice Interaction

Status: bounded trusted local visual broker, run-consented completion and catch-up speech, and separately opted-in new AI notification speech. These paths do not establish general proactive conversation or live audio qualification.

R17/R18's delivered release foundation is a **passive native notify-only
status**, not this general proactive broker or voice capability. Settings/
Tray maintenance review explicitly permits public metadata for this run,
checks canonical stable/beta releases with bounded cadence/backoff, shows
verification age and supports reviewed canonical-page navigation and a
version-specific 24-hour per-run snooze. It never opens a window, takes focus
or speaks unsolicited. Privacy/ownership/protected-call closure invalidates
checks and navigation; no unlock/call-end replay exists. Remote notes are
not rendered, and models/tools cannot supply a feed, availability or URL.
The additional local broker below does not enable voice deferral/replies or
general reminder preferences. See the [maintenance limits](Distribution_And_Updates.md#delivered-bounded-r17r18-native-foundation).

Related: [Task Lifecycle](Task_Lifecycle.md), [Work Management](Work_Management.md), [Distribution and Updates](Distribution_And_Updates.md), [Security and Data Flows](Security_Data_Flows.md).

## Delivered R18 trusted local visual broker - 2026-10-09

`AuthorityLocalEventSource` reads the existing bounded atomic selected-session
work snapshot, never model text. Its fixed admitted sources are local-version
queue ready/current/success/failure/blocked/Unknown states, the exact genuine
current-run local-version pending question, and already-verified cached
maintenance availability. Done/removed subjects, expired/retired admissions,
earlier FIFO entries, interrupted work, unclassified questions and stale or
snoozed maintenance cannot manufacture an event. Snapshot omissions remain
explicit; absence is not an inferred success or detector observation.

The host event has stable content-free ID, source/type/category, exact session,
optional task and source subject IDs, session generation, source/related
revisions, original source origin, UTC observation/expiry and fixed priority.
Broker revisions advance on coalesced source changes and dismiss/defer commits.
Summaries are bounded fixed host statements: no task titles, question text,
remote notes, user content or model phrasing. Queue deadlines remain their
original 30-minute lifetime; questions keep their original expiry; maintenance
expires six hours after its actual verified observation. Observation is not
execution, approval, a renewed deadline or reusable authority.

`LocalEventBroker` serializes observation and exact actions, re-reading the
authority under its owning storage lease and holding the maintenance cache
lock across the suppression commit. Source/profile/origin/generation/revision,
original channel, selected native lifetime and call/privacy/lock/owner epochs
are rechecked, including immediately before returning presentation. Incoming
trace/provider fields never select a session. Source changes return stale/
unavailable, not a retargeted event; clock rollback holds until the durable UTC
high watermark is reached. UTC deadlines do not depend on local DST.

Only the already-open native **Sessions** work surface observes and displays
these events during its existing passive refresh. It never opens/activates a
window, steals focus, replaces or answers a question, changes voice targeting,
resumes/dispatches work, consumes grants or extends meaningful activity.
There are at most eight visible delivery/status rows with explicit omissions.
New eligible notices are considered separately from suppressed status rows,
so old high-priority receipts do not starve another category.
Fixed fatigue budgets are Work 3, Failure 2, Attention 2 and Maintenance 1 per
UTC hour, with a one-minute per-category spacing. Presented, dismissed,
deferred, expired and category-limited rows are truthful **status**, not new
notifications. Ordinary VoiceOnly output alone never requests speech; the separate
[run-consented completion operation](#run-consented-conversation-completion-speech) and [new notification consent](#new-ai-notification-speech) govern distinct disclosures.

First visual delivery calculates spacing and hourly budget rollover using fresh
UTC under the authoritative source lease, not the time before waiting for it.
Presented receipts and fatigue charges share that delivery timestamp. A clock
behind the confirmed watermark at lease acquisition returns ClockRollback with
no rows, receipt write or fatigue charge; recovery never replays a prior delivery.

Native review/dismiss/defer and [exact original typed/current-name activated
commands](../docs/commands-records-and-devices.md#trusted-local-events) share this broker. They
require a host-held exact event ID/revision and fresh admission. Review/status
is passive metadata, not question review or maintenance navigation. Dismiss
rejects that exact event revision. Defer is fifteen minutes capped at the
original source expiry, never a work or approval deadline extension. Cached
maintenance's existing Check/Open/release-specific snooze remain separate.
Reserved event commands preserve any pending foreground question/approval.

Exact actions recheck UTC against the original expiry and durable high watermark
after awaited source validation, under the source lease. Dismiss/Defer use that
fresh action time, not the time before waiting. Expiry or rollback cannot
acknowledge a current notice or commit suppression; time revocation during
the suppression audit/write boundary holds the broker unconfirmed rather than
claiming success or rollback. Recovery requires fresh selected-work observation;
it never renews the source deadline or replays a prior presentation.

Schema-1 `local-events.json` and `local-events-unconfirmed.txt` use
`IApplicationDataPaths` and the shared atomic preference store. At most 64
content-free suppression receipts and four fatigue budgets fit the complete
64-KiB bound; no source content or effect payload is persisted. Expired receipts
retain revision watermarks until their session is retired; capacity exhaustion
holds the broker without evicting suppression or disabling independent work
inspection. Requested/terminal trusted audit, exact readback and marker
confirmation precede delivery. Lost receipts, corrupt/obsolete formats,
unconfirmed storage and future clock state fail closed; no rollback, default
or automatic repair is claimed. The bounded commit marker remains `0` after
confirmation and becomes `1` before a write; a missing member of this persisted
pair is unknown, not a fresh-run default. Once the saved state is read back and its success
audited, the marker is confirmed even if a lock, shutdown or admission change
follows; that change stops only the follow-on delivery (2026-12-03). Retention serializes broker-before-authority
lock order and removes owned receipts before deletion; logical disposition
also retires its presentation. Global fatigue budgets remain independent.

Restart loads suppression only, never current events. Fresh authority is
required; presented/dismissed/expired effects are not replayed. An unexpired
explicit deferral may become eligible only after a new admitted native
observation, under the same original expiry and category limits.
There is no ambient observer, wake/listening change, unsolicited inference,
network check/consent, browser/download/install or automatic execution route.
Broader multi-session proactive conversation, detector-driven speech,
configurable reminders, broader quieting and installed accessibility/release
acceptance remain gated. All R02 experiment evidence is retained unchanged.

## Actual conversation task notices

The bounded selected-session broker also admits audited **current-run conversation**
terminal outcomes and exact pending ordinary conversation clarifications. A separate
content-free reader projection preserves the existing execution `CurrentSource`
contract: terminal observations never become continuation authority. Successful
durable terminals are Completed; unavailable/denied terminals are Failed notices;
uncertain/cancelled dispatched outcomes remain Unknown, never inferred success.
Model/user text, omitted records and unadmitted submissions cannot create an event.

Conversation task notices expire thirty minutes after the original submission;
clarifications keep their original earlier expiry. Host-control/privacy/protected-call
epoch changes retire prior sources, without call-end replay or activity renewal.
Existing fatigue, quiet, exact source revalidation, suppression, retirement and
deferral bounds apply unchanged. Existing source enum values and stored receipts
remain compatible. Observation, Review, Dismiss and Defer add no ambient observation,
question answering, approval, dispatch, focus/selection change or implicit speech consent. See the
[conversation notice guide](../docs/conversation-notices.md) for exact native inspection.

After reviewing one exact ordinary conversation question notice, the deliberate native
**Answer exact question** gesture activates only its existing canonical presenter.
The host revalidates the held event revision, question/session/generation, audited source,
original expiry, current run, original input and native lifetime before focus.
Current-source validation uses the shared clarification policy and exact schema
comparison, preserving original choice identities and optional/multiple-selection
bounds without changing provider-gated form admission.
It does not create a question, restore a closed presenter or start listening
([native owner](../src/Kora/QuestionWindowController.Conversation.cs),
[durable validation](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.QuestionFocus.cs)).

Answer/Cancel remains in the existing Questions service; only its actual canonical accepted
answer can continue the original task. Independent source/egress approvals remain independent.
Busy editor/dictation/decision precedence and stale/withdrawn-source refusal are preserved;
the waiting conversation does not block bounded work/notice refresh
([complete-flow regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NoticeResponse.cs)).

### Explicit terminal-result reading

The approved readable-conversation-results outcome includes a deliberate **Read exact result** gesture on one selected current terminal notice in the already-open Sessions window. The host resolves its canonical task/request to the exact retained ASSISTANT record, rather than treating notice metadata as a body or execution authority ([resolver](../src/Kora.Application/Hosting/SessionWorkspaceService.ConversationNoticeResult.cs)).

The existing integrated Details reader shows the complete bounded immutable answer with Historical provenance; **Back to notice** returns to the exact existing origin. Missing answers are explicitly Unavailable, with ordinary typed HOST/history inspection as recovery. Done sources remain excluded by current notice policy; ordinary history remains passive ([native owner](../src/Kora/ConversationNotices/SessionsViewModel.ConversationNotices.cs), [origin return](../src/Kora/SessionInteractionView.axaml.cs)).

The retained reader confirms successful native publication, not just source resolution or rendering. Unavailable controls/capacity and failed show/activation propagate through the originating operation's logged failure path and retire unconfirmed private state; they cannot produce a completed read receipt ([publication owner](../src/Kora/DetailWindowController.cs)).

Fresh receipt/source/private/control/channel/expiry validation surrounds every body resolution and native disclosure. No cached-body recovery, latest-task substitution, model/provider operation, source capture, copy/export, question/approval change, execution continuation, listening, activity renewal or retention write is added. Reading a terminal result does not acknowledge review of a pending question. Existing fatigue, bounds and retirement remain authoritative ([broker](../src/Kora.Application/Interaction/LocalEventBroker.cs), [behavioral regressions](../tests/Kora.Windows.IntegrationTests/ConversationNoticeTests.ExactResult.cs)).

## Run-consented conversation completion speech

The approved outcome is one content-free success statement during an explicitly active voice conversation, without changing its target, opening capture or answering a prompt ([delivery policy](#delivery-policy)). This is host-owned because only the host can join durable task authority, native consent, source revalidation and the exclusive speech lifecycle.

Under **Spoken notices...**, **Speak when work finishes until exit** permits only content-free completion and [catch-up](#catch-up-without-replay) speech. **Stop spoken notices** turns off both choices. VoiceOnly, model text, listening consent and saved preferences never confer this consent. Enabling excludes earlier completions; neither choice persists across runs.

Exact [typed and activated voice choices](../src/Kora.Application/ViewModels/MainViewModel.NoticeVoiceCommands.cs) review the selected session and effect before separate same-channel confirmation. Forbidden readback or protected calls refuse. They cannot opt into reading notification content.

Eligibility projects the existing successful explicit native Enable listening operation for this run, not startup or unlock-restored readiness. A foreground active conversation must match the consented session/generation. If only restored readiness exists, explicitly disable then enable listening before reviewing the separate notice choice; unavailable voice/runtime remains honestly unavailable ([host projection](../src/Kora.Application/ViewModels/MainViewModel.CompletionNotices.cs)).

Only a first visual delivery of `ConversationTask/Completed` from `AuthorityLocalEventSource` is considered. Its existing durable Presented receipt and Work fatigue charge remain visual truth; no speech delivery is inferred from enqueue. All observed success IDs are burned for speech during this run, including Off, unavailable, deferred or overlapping observations. Capacity holds closed; there is no speech backlog or additional fatigue budget ([operation owner](../src/Kora.Application/Interaction/ConversationCompletionVoiceNotices.cs)).

The completion statement is always **Your conversation task is complete.** It includes no private content. The host rechecks the source, session, task, generation, revisions, expiry and private presentation under broker-before-source locks after the output queue and before synthesis ([start admission](../src/Kora.Application/Interaction/LocalEventBroker.CompletionSpeech.cs)).

Protected Active/Suspected/Unknown call state always suppresses this routine path, even if ordinary requested speech settings permit speech. A pending or confirmed [exact requested call-speech exception](Call_Aware_Speech.md) is never used or consumed by a completion notice. Call revision changes remove the run choice, including calls between passive observations. Quiet revokes queued/active output before its commit wait. Input, prompt, source, selection, privacy, ownership and endpoint drift suppress without replay ([host fences](../src/Kora.Application/ViewModels/MainViewModel.CompletionNotices.cs)).

Requested/terminal configuration and execution audits carry only host correlation and fixed identifiers. Completed speech requires the owned platform task to join and report no active output; cancellation alone is not physical-stop evidence. Unconfirmed release remains unavailable. Disposal/private shutdown joins the exact operation ([terminal owner](../src/Kora.Application/Interaction/ConversationCompletionVoiceNotices.cs), [serialized output](../src/Kora.Windows/Audio/WindowsTextToSpeechService.cs)).

This adds no scheduler, detector enablement, microphone acquisition, foreground switch, automatic question/listening or protected-call one-shot token. Deterministic regressions do not qualify live providers, devices, acoustics or an enabled production profile ([I/E/Q policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

### New AI notification speech

Only the separate [native choice](../src/Kora/SessionsViewModel.CompletionNotices.cs) **Speak completions and new AI notifications until exit** permits private notification text. Warn that others may hear it. Keep the consented conversation active, private and in front. Require a key or pointer press there less than 30 seconds before the notice and recheck freshness at delivery.

Only a [newly committed notice](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Attention.cs) from that conversation or a scheduled session after opt-in is eligible. Revalidate its exact live source, generation, content and disposition before playback. A scheduled reminder neither changes the foreground target nor grants access to other conversations' replies.

Speak the complete `AI notification: ` prefix and message only if together they fit both speech limits. Apply the same call, quiet, privacy and output gates as completion speech. [Suppression or interruption](../src/Kora.Application/Interaction/ConversationCompletionVoiceNotices.cs) never queues a replay. Neither speaking nor withholding the message changes its review state.

## Scheduled proactive speech quiet hours

One device-local Off-or-weekly schedule gates otherwise-consented completion, catch-up and new AI notification speech. The host owns explicit zone interpretation, reviewed persistence and final output admission; no model timer, skill scheduler or external presence service is involved ([configuration owner](../src/Kora.Application/Configuration/QuietHoursConfigurationService.cs)).

Native Settings and exact typed/current-name activated-voice requests share get, set, reset, review and separate same-channel confirmation. Days, start, end and installed zone are shown before confirmation. Reviews bind original host/session/control, call policy, assistant name, consent and native visibility where applicable; stale or expired reviews cannot commit ([interaction](../src/Kora.Application/ViewModels/MainViewModel.QuietHours.cs), [operation tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.QuietHours.cs)).

One exact successful retained model answer may also supply an inert `settings.speech-audio.quiet-hours.quiet-hours` Set or Reset suggestion. Its closed typed value is the existing schedule domain, never arbitrary preference text or model authority. The native Sessions/compact review revalidates the exact answer/session, reads actual saved/effective intent through the same configuration service, shows the full old/new/default schedule and explicit zone, and requires independent current native confirmation within 60 seconds. Reset restores unsaved Off. Changed source, host/privacy/call/control or native lifetime retires the review across awaits; uncertain persistence/audit/readback is not success. No timezone inference, listening/consent change, ordinary-answer suppression or automatic output is admitted ([review owner](../src/Kora.Application/Configuration/QuietHoursSuggestionReview.cs), [user steps](../docs/setting-proposals.md), [native/store regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.QuietHoursSuggestions.cs)).

UTC from the injected clock is converted into the selected zone at every actual synthesis and playback boundary. Intervals include start and exclude end; overnight intervals belong to their starting day. Repeated local DST hours remain quiet inside the interval and skipped times create no deferred speech. Clock rollback holds speech until the observed high watermark is reached ([domain](../src/Kora.Core/Configuration/QuietHoursSchedule.cs), [platform admission](../src/Kora.Windows/Audio/WindowsTextToSpeechService.cs)).

Scheduled quieting preserves visual Presented/fatigue truth and burns observed completion IDs before delivery admission. Schedule/control changes invalidate queued output; an already-started output retains its owner until the physical task joins. Leaving quiet, resetting Off or a late callback cannot replay a consumed source ([completion owner](../src/Kora.Application/Interaction/ConversationCompletionVoiceNotices.cs), [boundary regressions](../tests/Kora.Application.UnitTests/Interaction/ConversationCompletionVoiceNoticesTests.cs)).

Schema-1 `notices-quiet-hours.txt` and an independent unconfirmed-write marker use the shared atomic preference store. Missing intent means Off; malformed data, unknown zones and uncertain writes mean unavailable, not Off. Exact readback and authoritative requested/terminal audit/control receipts precede publication; unsuccessful writes cannot advertise effective success ([preference owner](../src/Kora.Application/Configuration/LocalQuietHoursPreferences.cs), [failure regressions](../tests/Kora.Application.UnitTests/Configuration/QuietHoursConfigurationServiceTests.cs)).

This never toggles run-only routine quiet, suppresses ordinary requested answers, hides questions/approvals, enables proactive consent/listening, relaxes calls/privacy, fetches data or schedules work. Existing speech qualification remains authoritative; deterministic tests are implementation evidence, not provider/hardware enablement ([user operation](../docs/conversation-notices.md#scheduled-proactive-speech-quiet-hours)).

## Native content-free loaded-event filters

Normal Sessions event browsing retains category and reason choices only ([native event presentation](../src/Kora/SessionsViewModel.Events.cs)). Technical identity, profile, generation/revision, lifetime and correlation query widgets are removed.

The internal broker's typed query/state contracts, source admission, finite pages, suppression and no-replay boundaries remain. Filtering an observed notice does not answer its question, change queue eligibility, dispatch work, grant consent or renew a deadline. Diagnostic Evidence retains its separate technical inspection role.

Failure, cancellation or stale completion of an exact native notice action withdraws
its loaded snapshot as well as selection and notice detail. Recovery requires a fresh
selected-work observation and a new explicit selection; it does not replay delivery,
answer a question or change suppression, history, audit or work authority.

## Delivered run-only routine notice quiet mode - 2026-10-10

In an already-open **Sessions** selected work surface, **Quiet routine notices for this run**, **Turn routine quiet off**, and **Reset routine quiet to Off** control one combined Work/Maintenance choice. Default is Off on every process start; On lasts until explicitly cleared/reset or Kora restarts. No quiet preference, timer, scheduling, network check or consent is saved.

The serialized broker suppresses first routine deliveries **before** presentation and fatigue accounting, and hides routine notice rows while On. Failures and Attention retain their original budgets and admission.
Authoritative work/queue/status, history/citations, errors, mandatory security output, questions/approvals and private recovery remain independently reachable. Quiet never interrupts or relabels a pending question; synthesis remains NotRequested even under VoiceOnly.

Mutation requires exact live original LocalUi or ActivatedVoice request/session, current selected surface lifetime, unchanged private host/call/control/retirement epochs and quiet choice revision. The native wrapper still rejects voice relabelling; the explicit voice route preserves ActivatedVoice and typed VoiceCommand audit after complete effect/session readback and separate current confirmation. HostSystem and model/ambient callbacks cannot invoke either route ([quiet admission](../src/Kora.Application/Interaction/LocalEventBroker.Quiet.cs), [selected target](../src/Kora/ConversationNotices/SessionsViewModel.ConversationNotices.cs)).
The real window's visibility generation is bound before admission; a hidden, not-yet-open or closed Sessions surface cannot mutate. Hide/reopen cannot revive a prior callback.
Requested/terminal typed configuration audit and content-free generated diagnostics retain actual host correlation; failure/cancellation holds notice admission with explicit recovery, not a success-shaped default or silent rollback.

Quiet suppression retains exact source/generation/revision/expiry and advances existing eligible/deferred receipt revisions. `RoutineSuppressed` is not Presented and consumes no category budget.
Clear also observes and burns current muted sources under the same owning-source/cache locks; it permits only future new admitted notices, never a deferred backlog or network rerun. Already-presented/dismissed receipts retain their truthful dispositions.
After clear, old muted sources may appear only as explicitly labelled `RoutineSuppressedNoReplay` passive status; expiry still wins.

The existing two suppression files, 64-receipt/64-KiB bounds, UTC watermark, four fixed fatigue budgets and retirement rules are unchanged. Canonical schema 1 is read without rewriting; explicit suppression writes known schema 2, adding only the validated routine-only disposition.
Schema 1 cannot contain that disposition; unknown versions and invalid/nonroutine suppression fail closed. The run-only flag/revision is never serialized. Restart resets only the choice, not no-replay history or budgets.

Snapshots carry quiet and control generations; old render callbacks cannot publish a pre-quiet routine result after mutation, private closure/reopening or disposal.
An admitted quiet request revokes in-flight observations and exact actions before waiting for the broker/source lease, preventing late routine presentation or fatigue consumption by those callbacks.
Status separately counts all omitted rows, routine rows hidden by quiet and current sources suppressed without presentation. Other sessions are not ambiently observed; this remains the bounded already-open native surface, not a reminder scheduler.

This visual quiet mode does not authorize [new AI notification speech](#new-ai-notification-speech). The independent [scheduled speech-only quiet-hours operation](#scheduled-proactive-speech-quiet-hours) does not change this mode. Broad model quiet settings and installed accessibility/full R18/RC acceptance remain unavailable.
Existing exact event commands remain unchanged for Failure/Attention; exact routine defer cannot revive a quiet-suppressed source. All R02 runtime/native/containment/speech/evidence procedures remain unique historical evidence and are retained, not rerun or promoted by deterministic quiet tests.

## Session-owned attention

For ordinary and [scheduled sessions](Decision_Register.md#scheduled-sessions-and-missed-replies---2026-12-27), separate task outcome, presentation and explicit review. The **Sessions** icon signals outstanding sessions; the list identifies each session and reason. Build this view from session-owned items, not a separate inbox, transcript copy or replay queue.

### Tell or ask

- `notify_user` requests a nonblocking notice in the calling session. Report whether it was recorded, not whether anyone heard it. Do not open capture, wait for an answer or speak the same notification again as the final answer.
- [`ask_user`](../src/Kora.Core/Dependencies/ModelToolProtocol.Questions.cs) requests input and waits for an actual answer. Only the exact still-valid question can continue its task. Expiry, cancellation or loss of authority must not manufacture a reply or recreate a retired wait. An answer is not action approval.

Kora controls visual and voice presentation, not the prompt. Respect [focus and question ownership](UI_Workspace_And_Windows.md#selection-voice-focus-notifications-and-concurrency). On lock, stop speech and capture and withhold lock-screen notifications; windows and their content stay as they were. On desktop-owner or other privacy loss, also hide private content. Record interrupted playback separately from task cancellation.

### Catch up without replay

Distinguish live decisions, scheduled results and outstanding notices from ordinary replies whose delivery was suppressed, interrupted or uncertain. A successfully played reply can still be **unreviewed**; do not label it missed just because nobody marked it reviewed. Being unlocked, opening a conversation and finishing playback prove neither presence nor receipt.

On the next private interaction, highlight new outstanding items once without taking focus. Unlock alone never triggers speech. Where [proactive delivery](#delivery-policy) is separately enabled and safe, offer one short host-composed summary, not a sequence of messages. For none stay silent; for one say "You have a reminder"; for many say "You have twelve notifications. Two need an answer."

On request, [resolve the relevant session](Interaction_And_Sessions.md#transient-management-interactions) and revalidate the exact item before reading it. Observe [speech limits and full visual recovery](Information_Display.md#detail-routing-and-offer-interaction). Do not shorten mandatory readbacks or replay private content after a call, unlock or output failure.

Use [explicit review](Interaction_And_Sessions.md#explicit-retained-answer-review-acknowledgement) for answers, dismiss or snooze a notice, and answer a question separately. Snoozing changes presentation only. Silence never escalates, reruns work, extends retention or implies approval. Disposition of the source removes its attention; stale links cannot restore deleted content.

## Product Behaviour

Kora can start a conversation without a preceding user utterance.
Voice interaction is bidirectional, not solely request/response.

Examples:

- "A new Kora release is available. Would you like to review its canonical release page?"
- "The explanation is ready. Would you like the short summary?"
- "I need you to choose an environment before I can continue."
- "The next request is blocked because its prerequisite failed."

Proactive speech is a suggestion or report, not permission to perform the proposed action.
It does not authorise background collection, new model calls, tools, or application maintenance.

## Host-Owned Interaction Broker

The broker accepts typed events from authorised components, such as a verified update checker or the current task ledger.
Each event has an ID, originating session/task where applicable, source, deduplication key, creation/expiry time, relevance, sensitivity, and permitted response actions.
Events derived from task content retain the task's provenance and restrictions.
Untrusted tool output cannot manufacture a trusted maintenance prompt or bypass an approval.

Kora renders a short grounded statement and, when needed, opens a prompt bound to that event.
A model may phrase eligible task content only under normal egress rules; it cannot invent system events, release availability, or approval destinations.
Update suggestions use host-verified release metadata and need no model.

## Delivery Policy

- Explain and obtain consent for proactive speech during setup, with mute, quiet hours, and visual-only preferences.
- Speak only while the session is unlocked, speech is permitted, and the user has explicitly enabled the voice interaction session.
- Apply [Call-Aware Speech](Call_Aware_Speech.md): the default suppresses proactive and requested speech during calls or Unknown enabled-detector state; configurable changes use the shared registry, but while protected voice-originated voice/in-call changes are rejected and require new UI initiation.
- Never speak over user capture or another spoken prompt.
- Routine suggestions wait for a conversational gap; ongoing task execution alone need not prevent a status/clarification message.
- Update suggestions wait until the user is not capturing/responding and do not displace an action approval.
- Coalesce duplicate events and avoid repeated reminders; an ignored routine suggestion does not repeat in the same voice session.
- "Not now" defers a suggestion, "don't remind me about this version" suppresses that release, and quiet mode keeps eligible notifications visual.
- Expired or invalid events are removed, not spoken later as though still current.
- Suppressed events remain eligible for visual presentation; do not replay a speech backlog when a call ends.
- Lock/disconnect stops speech and suppresses sensitive presentation; unlock does not silently enable listening or proactive speech.

Initial suggested reminder deferral is 24 hours, configurable.
Do not wake/activate the microphone to deliver a notification or force the user out of mute.
Local-only mode can deliver local task events; remote update checks require an explicitly permitted maintenance network operation.

## Reply Routing

Only one spoken foreground prompt is eligible for a response.
Several sessions can have explicitly addressed native question/approval cards; background events do not change session selection or that voice target.
The user responds with "Kora, ..." or optional push-to-talk; unsolicited speech does not leave command transcription continuously open.
Bind a reply to the exact current prompt ID, action, and expiry.
Ambiguous "yes" or a reply after another prompt took focus requires clarification, not inferred approval.
Wake detection is not authentication, and playback cannot approve its own prompt.

Management acknowledgements and task approvals use distinct scopes.
Unsigned-phase update interaction is notify-only and creates no maintenance approval.
Interrupting a prompt preserves truthful task state and follows existing prompt withdrawal/re-presentation rules.

## Update Example

1. The configured release checker discovers an eligible release from the canonical repository whose identity and digest match protected maintenance configuration, and emits a host event.
2. Kora says which version is available, that it is unsigned, and that replacement is manual.
3. "Kora, not now" defers; "Kora, show that release" opens an exact canonical release-page proposal.
4. Native browser navigation may open that page after normal URL review; it is not download, staging, execution, or installation approval.
5. Changed release identity/origin invalidates the proposal and requires a fresh request.

No release is downloaded, staged, executed, or installed by Kora during the unsigned phase.
The model and skill runtimes never receive an installer tool or authority to select executable payloads.
See [Distribution and Updates](Distribution_And_Updates.md) for the maintenance boundary.
