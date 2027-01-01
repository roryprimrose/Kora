# Human Interaction and Persistent Sessions

Status: durable conversation/question/session authority, exact work/lifecycle
controls, memory-only per-session composers and bounded admitted answering are
implemented. Reviewed relatedness and context workflows remain subject to
runtime qualification; general effects and consequential concurrent workers
remain gated. The fixed local-version queue is internal compatibility
infrastructure, not a public scheduling product. See the
[current inventory](Implementation_Roadmap.md#current-delivery).

Related: [Architecture](Architecture.md), [Work Management](Work_Management.md), [Information Display](Information_Display.md), [Security](Security_Data_Flows.md), [User Configuration](User_Configuration.md), [Acceptance Criteria](Acceptance_Criteria.md).

This is the canonical interaction/session contract. It replaces the former single-conversation, single-executor, memory-only-history direction.
Windows login sessions, voice capture generations, provider/SDK conversations, and Kora work sessions are different identities; none substitutes for another.

## Native retry from the active conversation

For the latest eligible failed native prompt, **Retry** is the deliberate
send gesture. It starts one new tool-free attempt without a second confirmation,
using the [original choice](Model_Providers_Memory_And_Knowledge.md#retry-the-latest-failed-prompt-with-the-same-model)
and active prefix. It can release only that failure's own idle automatic hold.
A manual pause, waiting work, unconfirmed send, missing settlement or later
message/command cannot be cleared by this gesture. No legacy failed prompt
without its original binding offers a current-model Retry instead.

For other eligible prompts, **Retry** reviews a history replacement.
Edit uses a separate volatile input; **Review changes** prepares the same
native review as Retry with the exact edited text. Changing it retires that
review. Commands use the normal composer, not this model-message route.
The review shows the exact outgoing prompt, current model/settings, included/omitted/ineligible
history counts and the old answer and later messages leaving the active chat.
**Cancel** changes nothing. **Retry message** or **Send edited message**
consumes that review once, preserving independent
unsent text and obtaining fresh normal session, privacy, provider and permission
admission.

An accepted attempt has a new request/task/turn and audited backward-only lineage.
The accepted path remains current even if the answer fails. A preflight refusal
does not change it. An unconfirmed send requires inspection, not automatic replay.
One bounded path fold supplies the native timeline and subsequent local/hosted
model context. The model receives eligible history before the chosen prompt,
never later messages as earlier context. All physical messages, original outcomes
and audit remain privately inspectable. Retrying does not restore files, time or
external effects, replay tool calls, answer old questions or renew old grants.
Running/pending/question work is not hidden or implicitly stopped.

Later request-only model reviews still use their exact reviewed model and options
with the active history. Their tool-free boundary stays unchanged, and the next
ordinary request returns to the chat's current model choice; retry does not turn a
one-request choice into a saved override.

### Retry a timed-out message ahead of waiting messages

A settled native timeout (`TimedOut`/`DeadlineExceeded`, complete
`NoConsequentialDispatch` settlement, no edit) whose own completion paused the
current lane may use the same reviewed current-model **Retry**, never one-click
same-model retry. A held message that expires without being sent before that
timeout, while the earlier message is still running, does not remove the offer.
This applies only when every earlier pause in that lane came from such expiries,
however many. Any other pause, such as cancelling a waiting message, removes the
offer: the ordinary reviewed Retry refuses while those later messages remain, and
the held messages wait for Resume after a problem.
The store must support queue-preserving retry. The review
freezes the lane admission, revision and exact ordered held entries. The later
active path must be exactly those still-waiting entries in lane order, plus any
exact never-dispatched `Denied`/`ContextExpired` rows. No Kora entry may follow
the source. Started, completed, cancelled or Unknown later rows, a manual hold,
a pending clear, any lane change before acceptance, or a restart (the lane marker
is in memory only) fails closed with no send. Unknown or unconfirmed sends are
never offered this route or described as not received.

On acceptance the store retires only the source. The retry is physically
appended and dispatches with fresh per-send checks and source-prefix history
while the lane stays paused. Waiting entries keep their original deadlines and
prepared context, so they never include the later retry. Nothing automatic
resumes them; only explicit **Resume after a problem** does. Expired rows stay in
the active chat as expired and are never sent or resumed. A duplicate retention
readback is unconfirmed and never sends twice. If the retry itself times out, its
marker is cleared. Review then refuses it and points to **Resume after a problem**
until the held messages finish, when the ordinary reviewed retry applies.
Storage ranks the retry at the original timeout for unseen output, so a resumed
lower-sequence answer that completes later becomes the newest unseen answer.
Display still follows the [live-tail rule](UI_Workspace_And_Windows.md): that
answer sits above the retry, so it is recorded as shown only while it is in view
at the tail. A retry answer taller than the viewport can keep the title bold
until a newer answer is shown.

### Ordinary on-device conversation continuity

Ordinary explicit on-device Sends also use this exact active history path before
any retry exists. Changing the session's model preserves the same conversation
and unsent composer text and starts no inference. Only a later explicit Send
assembles eligible earlier USER/ASSISTANT text for the then-selected model.
The host selects recent whole messages in chronological order within the shared
complete-input/evidence bounds; it never includes inactive retry descendants,
another session, partial assistant output, memory, attachments or old tool grants.

The existing local source/revision, private-access, cancellation, provider and
instruction-scope checks remain authoritative through dispatch. Counts of
included, size-omitted and unavailable history are volatile preparation metadata,
not stored source authority. The native completion notice stays visible when
context was left out and points to **Review earlier messages for a follow-up**
for explicit selection. It does not claim that a failed attempt sent context.
Explicit fresh requests, separately reviewed retries, dedicated AI-service/
maintenance commands and unsupported history producers retain their existing
contracts. This is bounded implementation, not provider/model qualification.

History preparation does not replace the ordinary request contract. Its current
request keeps the ordinary answer, separately governed setting/memory/history
proposal and advertised-resource policies. Genuine current local tool results
remain eligible for the existing retained-observation route; earlier text never
replays a tool or supplies a new observation. An original tool-free queued prompt
keeps its current-user text classification and expiry review without classifying
the accompanying history as bare input. Active reviewed instructions still
require tool-free execution; the presence of historical evidence alone does not
mean an instruction is active.

The consolidated store adds bounded retry-link and complete-attempt settlement
tables after schema 24. The existing **100 total physical messages** includes
inactive attempts; no pruning or capacity increase is introduced. Retention and
disposition inventory the auxiliary rows. Explicit session management and a
distinct new native prompt have [separate eligibility checks](Security_Data_Flows.md#native-history-retry-boundaries)
for an unconfirmed reply. Neither changes original Unknown task/audit bytes,
automatic retention or the standalone legacy task guard.

Only the actual owner may issue complete-I/O proof after provider termination,
accepted callback drain and physical tool-binding closure. Read-only validation
leases remain live through the final source, grant, account and session checks,
then dispose after terminal retention; they cannot admit another tool call.
A logical timeout, task status,
global idle observation or old log is not this proof. Retry-root consequential
invocations require a fresh exact review, independently revalidated against
authoritative root lineage at consumption/dispatch. Ordinary later Sends do not
inherit that restriction merely because the session has retry history.

A running stop-and-delete review anticipates only its original request's
authenticated terminal settlement, bound to the exact execution, run, generation
and terminal revision. A settlement already present at review stays byte-bound;
unrelated or changed rows still invalidate the inventory.

Legacy recovery is deliberately limited: the existing exact bare-text
**NeverDispatched** expiry proof can support a new native attempt. An old
persisted dispatched timeout has no retrospectively recoverable complete-I/O
proof. It remains explicitly unavailable, with its original Details/Audit
inspection; inspecting it does not promise to unlock retry. Missing owning
external-effect receipts are not replaced by model success, script exit or a
worker acknowledgement.

## New automatic chat titles

New automatic chats commit fixed default metadata and `session.title.placeholder`
with their authority in one transaction. Only that authenticated current metadata
binding can become `session.title.provisional`, using the first valid sent prompt's
first line, then `session.title.generated`, using optional metadata from the same
already-admitted ordinary answer. All pre-change sessions, including unnamed
records, and every explicit manual name remain protected. Names are labels, not
authority; a same-text manual rename also ends automatic naming.

Built-in commands obtain interim names after their replies are retained, without
changing revision-bearing command reviews or calling a model. Refused unsent
input and drafts do not name a chat. Generated proposals are private answer
metadata, never separate prompts or history rows. Missing or rejected proposals
keep the genuine answer and interim title. No browse, model-ready notification,
cache tick or title-only request starts inference.

The [conversation owner](../src/Kora.Application/Hosting/SessionConversationService.SessionTitles.cs)
joins idle name commits and fences dispatch, lifecycle, stop/delete, privacy and
exact source revisions. Final names never mutate a running or queued turn's
target. Installed instructions can rebind only across a verified automatic label
transition with their original bytes, enable epoch and admission unchanged;
manual changes and revocation retain ordinary retirement semantics. Metadata
bookkeeping does not renew meaningful session activity.

The answer is retained and published before optional promotion waits for its own
submission's acceptance-admission release. A synchronously completing provider
cannot block that release by waiting for its own title. Later user work keeps
priority: if it owns admission first, the nonblocking name guard keeps the
retained candidate without renaming its target. Caller retirement and shutdown
join the optional worker without starting another model request.

##  Session model usage

The [separately reviewed exact metadata answer](../docs/model-session-discovery.md#review-one-content-free-session-metadata-answer)
uses the original caller's admitted local conversation. Both primary and management
surfaces and exact original typed/current-name activated input share the same
one-use frozen disclosure review. The host admits the local caller before any
cross-session observation or presentation; refusal/staleness completes that
same caller request without provider execution. Passive subject lookup and
bounded work observation never navigate, renew activity, read bodies/history or
change retention. Earliest expiry refers only to observed pending questions;
omissions prohibit a global-earliest or complete-inventory claim. Unknown work
remains unavailable. Source/privacy retirement and cancellation retain physical
ownership through the canonical submission join. This is separate from minimal
session-list consent, generic MCP and hosted disclosure; no provider is enabled.

The [session metrics operation](../docs/commands.md#inspect-session-model-metrics) supports inspectable session conversations with a native panel and equivalent typed/activated-voice queries. The [host ledger](../src/Kora.Application/Dependencies/SessionModelMetricsLedger.cs) groups reported consumption by provider and exact selected model, adds session token totals, and keeps each model's latest request context separate. It records no conversation content and confers no execution authority.

The [scoped read-only tool](../src/Kora.Tools/Sessions/SessionMetricsGet.cs) makes the same observations available to independently qualified model questions without permitting model-selected cross-session access. Content-free usage records survive restart with the session and follow its retention/deletion. Reports may be partial; context occupancy is not cumulative usage, capacity is not inferred from byte budgets, and cost remains explicitly unreported ([contract](../src/Kora.Core/Dependencies/SessionModelMetrics.cs)). Existing session inspection, hosted egress approval, privacy and runtime qualification boundaries remain unchanged ([reader](../src/Kora.Application/Hosting/SessionConversationService.Metrics.cs)).

The [usage storage migration](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ModelUsage.cs) advances schema 15 to 16 after the existing schema 14-to-15 audit-retention migration. It preserves audit anchors, history and retention deadlines without fabricating historical consumption.

## Provisional local answer interaction

Use ordinary **Submit** with Settings set to **Local only** and all effective conversation tools disabled for bounded incremental text in the originating conversation; the separate **Answer locally (no tools)** button is removed. Provisional text is labelled, volatile and not spoken automatically; **Stop this answer** in the primary pane and the existing exact-task cancellation controls in Sessions/compact retire it independently of the composer ([display contract](Information_Display.md#bounded-provisional-local-answers)).

Only validated completed answers are retained as ASSISTANT; failure/privacy/source/view closure clears or invalidates provisional presentation without manufacturing success ([native behavior tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Streaming.cs)).

Ordinary tool-capable Send, clarification and hosted requests retain their existing buffered contracts. Local qualification, session instructions, privacy, current-source generation, input/output budgets, original USER and trusted terminal audit rules remain authoritative; this is no runtime auto-enablement or hosted streaming change ([submission owner](../src/Kora.Application/Hosting/SessionConversationService.SessionInstructions.cs), [host selection](../src/Kora.Application/Dependencies/ModelTurnHost.Questions.cs), [retention regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Streaming.cs)).

When Settings route the single **Submit** to Copilot, its tool-free answer uses the same provisional lifecycle. Settings-routed Claude answers remain buffered; the implemented native Claude stream runtime needs exact-profile stream evidence and is not selected by the single Submit in this increment ([decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27), [operation](../docs/claude-requests.md#native-text-streaming-runtime)).

## Retained-answer context handoff inspection

The explicit native **Context submitted for this answer** operation inspects one exact successful retained ASSISTANT answer. It records reviewed LocalOnly, tool-free history, Session memory, Device-profile memory and the exact mixed history/instruction/Session-memory consumer. Legacy and unsupported consumers remain unknown/not recorded
([record](../src/Kora.Core/Conversation/SubmittedAnswerContext.cs)).

The host freezes typed, content-free lineage at the canonical adapter handoff and binds it to the original request/task/session/generation/turn/profile in the genuine terminal transaction. The ordered collection and complete message/page/envelope retain existing bounds; overflow is rejection, not partial successful provenance. No source body, value, excerpt, private label/path, credential or transport token is newly retained ([capture](../src/Kora.Application/Dependencies/ModelTurnHost.Questions.cs), [commit](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationExecution.cs)).

The shared history builder preserves ordered lineage, including ASSISTANT-only replies. Mixed version 4 requires all ordered history, one owned instruction and every selected Session memory. Lineage stays off the model wire; incomplete collections cannot become partial successful metadata ([capture regressions](../tests/Kora.Core.UnitTests/Conversation/SubmittedMixedContextTests.cs)).

Only the authoritative instruction broker issues the instruction evidence's opaque original snapshot reference and revision/digest; no label, path, body or prompt content is copied. This is historical provenance, not a resolvable read/use token or renewed authority
([issuer](../src/Kora.Application/Hosting/ScopedInstructionUseBroker.cs), [contract](../src/Kora.Core/Conversation/SubmittedInstructionSource.cs)).

Instruction current availability is always explicitly **Unknown**. Inspection performs no instruction file, catalogue or body read and does not infer retention from matching digests. Complete original capture does not assert complete current-source verification. History and memory availability remain metadata-only
([availability](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.AnswerContext.cs)).

The 94,208-byte storage limit (session store version 23; 32,768 bytes before it, widened so an answer can use the largest reply size) applies to the complete serialized UTF-8 conversation cell, including submitted metadata and JSON framing, not merely the canonical input envelope. A prospective successful cell one byte larger cannot retain a partial answer or provenance ([decision](Decision_Register.md#kora-script-host---2026-12-04), [domain boundary tests](../tests/Kora.Core.UnitTests/Conversation/SubmittedAnswerContextTests.cs), [host boundary tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.SubmittedContextBoundaries.cs), [transaction boundary tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteConversationTests.AnswerContext.cs)).

This evidence establishes bytes handed to the admitted local adapter, not physical transmission, provider processing/use/reasoning, or that all reviewed inputs were sent. Source-row availability is a separate metadata-only observation, never fresh body admission. The inspector neither opens a source nor reconstructs it from model prose, audit, digest or a newer revision; missing/changed/unknown references remain unavailable ([inspection](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs), [projection](../src/Kora.Core/Conversation/AnswerContextInspection.cs)).

Availability changes in either direction between the application's observations deny publication. Native Details also revalidates the exact recorded-context snapshot before showing it and during later inspection; changed availability or origin retires it rather than substituting an assistant body or renewing private/session admission ([application races](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.SubmittedContextBoundaries.cs), [native publication and retirement races](../tests/Kora.Windows.IntegrationTests/DetailWindowControllerTests.AnswerContext.cs)).

Existing native Details source/private/current-target fences, return-to-message navigation and no-copy policy apply. Metadata belongs only to its answer cell and follows answer/session deletion and inspection retirement; memory and definition lifetimes remain independent. Inspection never renews activity or source authority
([native regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SubmittedContext.cs)).

Metadata-only inspection also excludes the separately retained ASSISTANT body from shared native chrome, including unknown/not-recorded answers. Ordinary original-message Details retains its separate answer display; inspecting metadata does not substitute that body for unavailable provenance ([presentation boundary](../src/Kora.Application/Presentation/DetailViewerState.cs), [native chrome](../src/Kora/DetailContentView.axaml.cs)).

Shared Details marks retained sources as historical, not current execution authority. Context inspection remains metadata-only with **Back to conversation** targeting its exact answer; the separate terminal-notice result reader shows that notice's exact retained answer and uses **Back to notice**. Neither route substitutes the other source or renews its private-reader lifetime ([source separation regressions](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.ConversationDetails.cs), [notice-result contract](Proactive_Interaction.md#explicit-terminal-result-reading)).

## Cross-conversation content search and exact match navigation

The [native content search owner](../src/Kora/SessionsViewModel.ContentSearch.cs)
completes as-typed query -> matching accessible retained sessions -> deliberate
selection -> ordinary conversation for a title-only match or exact occurrence
count and previous/next matched-field scroll/focus for a content match.
This supports the approved independent-conversation/readable-result
outcomes; storage permission, source validation and native presentation belong to
the host, not a model, tool or semantic-search extension.

Typing coalesces for 150 ms, then scans every retained metadata continuation
across Active and Done sessions, regardless of the previous lifecycle filter.
One field searches saved session titles, retained USER messages, ASSISTANT answer bodies, and Kora command
text/reply titles/reply bodies. The [live matcher](../src/Kora.Core/Conversation/SessionContentSearch.cs)
keeps the shared query bounds but finds the complete literal anywhere, including
inside words, using NFC and invariant case. Spaces and punctuation are literal.
Candidate reads and nonoverlapping highlights use the same matcher and original
UTF-16 offsets. Addressed conversation commands and activity search remain lexical.
Each session appears once, even if title and content both match. Titles are not
message occurrences. Unsent composer text, permission decisions, audit, diagnostics
and session IDs are not search fields. No eight-read, 25-match or current-list-page limit can
truncate the filtered set or selected session's occurrence count.

Only one physical content reader runs at a time. An edited query cancels the
old epoch and joins its read before the latest coalesced query can use that reader.
Global state retains metadata and minimal source locators; complete original
occurrences belong only to the explicitly selected session. This is a bounded
observation of separately validated sources, not an atomic global snapshot or
a duplicate global content index.

Selection composes exact-session lexical continuations, retained detail or
command revalidation and passive session navigation. Continuations retain source
generation, sequence ceiling and head revision internally. Names remain labels;
copied/equal rows are not native selections. Each occurrence rechecks its source
without substituting a newer record. Leading and command-only entries have
their own anchors. The located field displays complete inert original text,
including assistant source whose ordinary Markdown presentation transforms it.
Highlight and focus target that original span, not transformed display offsets;
viewport restoration cannot snap it to the latest message. A located search
page is not the live tail and cannot clear an unseen answer indicator.

Typing, cancelling and clearing never select, create, resume or switch a session.
Emptying the field, **Clear search**, Escape or collapsing search restores the previous filter without automatic chat selection.
Deliberate selection preserves each session's unsent composer. Existing message
actions retain their original permissions; filtering or selecting never sends
text, activates voice/model activity or approves a pending request.

Queries/results are volatile. Explicit clear/edit/close/privacy/source retirement
fences late reads; bounds, empty-page continuation and unavailable states are
truthful; read errors clear results with an explicit unavailable explanation,
never a successful empty corpus. No new schema, model/provider/network action,
clipboard authority, retention renewal or history write is introduced. Search
is volatile private presentation state, not a new retention domain or authority
to transmit retained text. See the [user operation](../docs/sessions-window.md#find-content-across-conversations)
and [native/storage regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ContentSearch.cs).

## Conversation Input Realignment

### Stop all submitted work while staying open

The exact original-user `stop all work` action and explicit **All Work > Stop all
work…** control use the same host operation, not a loop over per-session Cancel.
The host reviews every accepted original across sessions independently of the
overview's loaded page, filters and selection. Its reference-owned reversible
barrier fences admission, dispatch and Resume while the review is current.
Preparing/in-admission/completing producers that cannot be represented make the
review unavailable; omissions never prove an empty set.

A separate `stop-all-work` question binds this operation, exact set, original
channel, private/control/source authority and expiry. It cannot authorize Exit or
Restart. Cancel, closing the review or stale authority releases only that attempt,
with no stop. After acceptance, pending originals are withdrawn, running originals
cancelled and already-cancelling work physically joined. Already admitted finite
compatibility reads finish and join; their pending successors retire.

The typed result retains exact original stop acceptance, physical joins and
terminal states plus compatibility terminal facts. Partial audit/storage/source/
release failures remain **PartialUnconfirmed**, never rollback or all-cancelled.
Captured accepted work is awaited even when another participant fails. No stopped
original replays and existing per-session holds still require fresh Resume.
Kora remains open; composers, editors, history, grants and future submissions are
not discarded, deleted or globally paused. A model suggestion is denied even
with a generic reusable grant. Missing native binding is explicitly unavailable.

### Reviewed voluntary application Exit and Restart

Deliberate native, typed and permitted activated-voice application Exit/Restart
protect unsent conversation buffers and definition-editor changes independently
of already submitted work. Empty foreground input is not evidence that other
conversations have finished.

The [host lifecycle owner](../src/Kora.Application/Hosting/ApplicationLifecycle/SessionConversationService.ApplicationLifecycle.cs)
holds a reversible, attempt-owned dispatch barrier and snapshots accepted originals
across every session, including pending continuations and explicit MCP execution.
The [native operation](../src/Kora/ApplicationLifecycle/ApplicationLifecycleController.cs)
shows the affected work and separately asks Confirm/Cancel through the existing
private question owner. Model action approval, opening Exit or discarding unsent
text never supplies submitted-work cancellation authority. Confirmation retains
the original channel; stale source, work revision, generation or private ownership
requires a fresh deliberate operation.

Cancel releases only that attempt's barrier without stopping work. After current
confirmation and editor approval, trusted work-control audits precede exact pending
withdrawal/running cancellation. Every accepted provider/native resource is
physically joined before the existing desktop Close or application-process restart.
Already dispatched finite compatibility reads finish under their existing rules;
reviewed pending compatibility reads are cancelled, not restored as a product.
Failed audit, terminal readback or uncertain resource release blocks clean success
with a visible recovery message. Stopped requests are never retried or resurrected;
retained history and grants are not deleted.

After both work owners have confirmed physical joins, their single-use receipts
remain current across the host's own input-admission closure. They still require
the original source, unchanged private control revision, live deadline and
uncancelled attempt; releasing a review retires its receipt. Before and during
stopping, live workspace control remains mandatory. Closing input neither admits
new work nor authorizes another stop from an already consumed receipt.

The [desktop lifetime owner](../src/Kora/DesktopLifetimeController.cs), bound by
desktop composition, consumes the admitted Close independently of the replaceable
presence window. If animation replacement retires the old window and the new
renderer fails, native tray Exit still reaches the same desktop Shutdown after
the existing reviews and physical joins; no fallback renderer or forced exit is
created. [Deterministic regressions](../tests/Kora.Windows.IntegrationTests/ApplicationLifecycle/DesktopLifetimeControllerTests.cs)
cover that recovery route and blocked or unfinished shutdown preparation.

When failed audio cleanup keeps private presentation quarantined, an original
native Exit can use a separate, attempt-owned empty-state check under current
unlocked-session and instance ownership. Native controllers must prove input
is already empty or retired, and both work owners must return empty submitted
work receipts. No private review window opens, no input is discarded and no work
is cancelled by this path. Its purpose-only access does not enable ordinary
inspection/control, Restart, handoff, speech or microphone recovery. New input,
changed ownership/revisions or any required review blocks Exit and leaves a
generic status in the tray. Audio quarantine is not cleared; audio/service
cleanup failures retain their existing unconfirmed/unclean shutdown reporting.

Mandatory lock/privacy/ownership retirement and OS-required shutdown remain
prompt-free. This does not add computer power actions, input autosave or provider
qualification. [Host regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ApplicationLifecycle.cs)
and [native regressions](../tests/Kora.Windows.IntegrationTests/ApplicationLifecycle/SessionsConversationTests.ApplicationLifecycle.cs)
use deterministic provider/process seams, not installed-provider or OS power trials.

Ordinary Send and the exact typed/activated-voice request-confirm route share
the [submitted-turn queue](Work_Management.md#ordinary-submitted-conversation-turns).
A busy existing Active conversation can accept an immutable pending request
without waiting for its previous provider turn. Sessions/compact show the
actual submitted request and position and let the user cancel exactly that
pending request. Only confirmed success and physical resource closure permit
automatic next dispatch; held work needs deliberate resume and unchanged
original authority. Questions, approvals, specialized source workflows and
unqualified providers retain their existing unavailable/review fences.
Acceptance is not execution success, action approval, renewed source consent or
foreground voice targeting. Unsent input remains memory-only and separate.

The distinct [ordinary pending-only clear](Work_Management.md#clear-ordinary-pending-work-only) reviews the complete current set in one explicit Active conversation and separately confirms cancellation through the same workers and canonical ledger. It preserves running work and other conversations; source/lane changes require fresh review and partial/unconfirmed receipts remain explicit. It does not expose the retired public diagnostic queue commands.

Explicit Claude streaming remains outside the ordinary submitted-turn queue:
neither route replaces an active turn owned by the other. Refusal retains no
new input and does not change pending order or renew provider/egress authority.
Streaming cancellation still joins the physical worker before terminal
retention, and provisional or late cancelled text is never an ASSISTANT answer
([combined regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ClaudeStreaming.cs),
[ordinary FIFO regression](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Pending.cs)).

Each queued execution confirms its original terminal readback before publishing
terminal state and releasing its physical-completion lease. Returning the
confirmed receipt does not reread that source after release, preserving the
reviewed stop-and-delete boundary without changing FIFO or original authority
([combined FIFO/readback regression](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Pending.cs),
[tool-join/deletion regression](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.StopAndDelete.cs)).

Native Stop-and-delete confirmation keeps its original selected-conversation and
private-control presentation lifetime while joining owned work. Switching away
and back or retiring private control cannot reattach its delayed outcome or
failure to the new presentation. Actual confirmed deletion still retires only
the deleted conversation's unsent input; suppressing stale presentation neither
abandons the physical join nor changes the durable outcome. Fresh inspection is
required after retirement
([native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.StopAndDeletePresentation.cs)).

The [approved product decision](MVP_Scope.md#approved-retirement-and-simplification) replaces first-class saved-conversation-draft management with unsent composer text. A session is an ongoing conversation/work stream, not a draft document; Active/Done lifecycle is independent of whether text is waiting in its input box.

Keep unsent input per exact conversation in memory across view/session switching, share it consistently between Workbench and Chat window, and never submit or merge it implicitly. Closing the last conversation view or exiting Kora saves each conversation's unsent text to that session's private store without asking, and opening the conversation in a later run restores it ([decision](Decision_Register.md#unsent-text-survives-closing-kora---2026-12-03)). Exit is never held for text that was saved; Kora asks to discard only text it couldn't save, such as credential-like text. Do not add per-keystroke autosave or draft management. Apply privacy/ownership retirement without cross-session leakage.

Confirmed discard also retires that input's captured native Review gestures and
request review. Restoring or retyping identical text into the empty composer cannot
renew them: a fresh Review and separate confirmation are required. Declining
discard preserves the input and current review. Exact-session discard leaves other
conversations' unsent input intact; voluntary all-input discard retains its existing
explicit scope ([discard/recovery regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.UnsentDiscard.cs)).

The explicit native **Review unsent message once** action freezes the complete current composer input and exact Active conversation for a separate one-use Confirm or Cancel through the [existing request service](../src/Kora.Application/Hosting/SessionRequestCommandService.cs).
It is offered as an entry in compact Chat only; the expanded conversation's **More session actions** menu no longer lists it, and the same review remains the route for request-only model choices and permitted voice reviews. Direct Send is unchanged. Review alone retains nothing, and Cancel keeps the unsent input.
Confirm clears only the unchanged original buffer after a real submission receipt and presents the original retained answer or truthful HOST failure.

Input edits, selection changes, private/control retirement and replacement reviews cannot retarget or renew a captured decision. Cancellation during awaited review preparation fences late results without claiming a submission or resource cancellation.
Existing typed and permitted voice request reviews keep their own original channel and exact-session approval path; the composer action does not consume their command text or review ([native behavioral regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ComposerRequest.cs)).

An explicit [Done or Restore](Decision_Register.md#keep-unsent-text-through-done-and-restore---2026-12-27) carries ordinary unsent text only to the exact committed successor generation. Retire the old controls and approvals, not that text. Done hides the text and disables editing; Restore returns it to the original conversation, never to a fallback selection. Typed and activated commands retain their own review and admission rules. Deletion, retention retirement, privacy or ownership loss and mandatory shutdown retain their existing retirement boundaries.

Deferred submitted-work acceptance and terminal notifications retain the private
control revision, exact selected source and selection epoch observed before native
dispatch. Switching away and returning, arriving from another selection or
observing a new generation does not reattach an old callback. Read the exact
conversation or refresh submitted work explicitly to recover its retained result
or current pending controls; neither operation transfers or submits unsent input.

### Deliberate exact retained-answer replies

The native [Reply interaction](../docs/reviewed-context.md#reply-deliberately-to-one-exact-assistant-answer) completes one follow-up in the same exact Active conversation: choose a displayed retained ASSISTANT answer, write unchanged new input in its memory-only composer, inspect the complete bounded answer as separate inert LocalOnly evidence, separately confirm once, and retain a genuine admitted answer or truthful HOST failure. The original USER is not implicitly included; this is the exact-answer subset of the existing [mixed-context workflow](../src/Kora.Application/Hosting/ReviewedContext/MixedContextWorkflow.cs), not automatic recall or another context engine.

The [native owner](../src/Kora/ReviewedContext/SessionsViewModel.AssistantReply.cs) binds the source to the exact presented row/page, selection, private control revision, new input and existing retained-source revalidation. Source/page/selection/lifecycle changes retire review and block plain-body fallback until explicit Cancel or a fresh exact Reply selection. Per-session unsent text preserves that refusal across switching; privacy clearing and STOP/resource joins remain authoritative. There is no new voice/typed ordinal route, provider enablement, hosted egress, permission, memory promotion or disk draft storage ([behavioral evidence](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AssistantReply.cs)).

Saved-draft catalogue, ordinary Save/Reload/Clear, comparison and rebase management are removed.
Preserve only necessary read-only recovery of already saved text, historical audit/schema compatibility and existing retention/deletion handling. Question-answer drafts and skill/instruction/prompt editing buffers are separate concepts and remain supported.

## Exact current-host pending-question focus - 2026-10-21

`open pending question <session-id> <task-id>` is typed/current-name-activated
navigation only. Both canonical nonempty lowercase D IDs must match the existing
host-owned current native controller and admitted original wait. The binding is
captured before either UI queue or generic feedback; IDs and selected-session/
All work metadata never confer question authority. `pending question help` is
constant and reads no question.

The delivered production host has only one current local-version wait. Navigation
does not add a question catalogue, rebind a session, reopen a closed presenter,
restore history, refresh a question, or read persisted question bodies. A
metadata-only exact wait/run/task/session and trusted-question-digest check
validates the original record without replacing it. Original input, private/
ownership/call/name/control/voice admission and native lifetime remain checked
through both queues, activation and native acknowledgement. Unbound, changed,
expired, terminal or uncertain sources fail closed, never focus another target.

The same window, question, generation/revision, local answer and original expiry
remain unchanged. Focus activation skips the ordinary source-refresh path only
for this bounded request; existing keyboard/accessibility and explicit answer
admission remain unchanged. No question creation, answer, approval, dispatch,
replay, selection, source renewal, speech, clipboard, activity renewal or deadline
extension is implied. Navigation has its own content-free status, not the
question/security/response/transcript/speech surfaces.

This consumes the existing original wait and presenter contracts only. No
provider, hardware, installed-native, retired experiment or broader E/Q evidence
is an implementation prerequisite. Deterministic parser/application/headless
native and durable metadata tests own this boundary.

## Bounded admitted local answer execution - 2026-10-20

Explicit Sessions, shared compact and expanded-prompt
submissions now consume the same [conversation execution workflow](../src/Kora.Application/Hosting/SessionConversationService.Execution.cs).
The original USER body/task/request is committed first. Exactly one configured
`IModelTurnAdmission.AdmitAsync` may issue a turn. Only the same
[ModelTurnHost execution port](../src/Kora.Application/Dependencies/IModelTurnExecution.cs)
calls its existing single-use `RunAsync`; no legacy reasoner, model-supplied
delegate, bootstrap action, provider switch, retry or installation is used.
Existing production registrations remain unqualified: their actual
UnregisteredModel/QualificationPending/unavailable reason is retained without
an assistant answer. This implementation does not qualify any runtime.

The [canonical original-user submit](../src/Kora.Application/Hosting/SessionConversationService.cs)
preserves either LocalUi or ActivatedVoice origin through the original message,
model provenance, separate assistant response and typed audit. The existing
[source-bound review/confirmation workflow](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)
remains authoritative; voice gains no native saved-draft writer authority and
cannot be relabelled as LocalUi. Deterministic
[host execution tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ConversationExecution.cs)
and [private completion/restart tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteConversationTests.Execution.cs)
cover both original channels.

For an admitted qualified local turn, one audited private transaction records
DispatchRecorded on the **original** task and binds the original message to
the host-issued turn/provenance and exact session metadata revision. The host
keeps its owner/issuer/single-use/policy/provider/qualification/context/deadline,
session/task/generation, registry and resource-quiescence checks. Consumer
private/source callbacks and exact metadata are revalidated before/after model
and tool continuations. Expanded-source asynchronous validation is also retained
around the host callback. Only the host's existing read-only registry is callable;
this creates no grant, approval, question or arbitrary-effect authority.

Only a genuine successful **answer-only** host result can become
[ConversationResponse](../src/Kora.Core/Conversation/ConversationResponse.cs).
Exact request/session/task/turn/provider provenance, strict Unicode and complete
serialized `LocalModelResponse` <=4096 UTF-8 bytes are validated, using shared
ConversationText bounds and credential rejection without normalization,
truncation or repair. Action/grant/question/malformed/oversized output cannot
be silently retained as successful prose. A rejected answer is Unknown /
InvalidProviderResponse, not an answer or successful task.

Assistant data is a distinct nullable field of its original message, never USER
text or HOST status. The [private completion transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationExecution.cs)
commits the complete response, terminal task and required content-free typed
requested/terminal audit together. Strict exact-message and exact-task readback
precedes publication. The host itself does not append a second task terminal.
Cancellation/timeout after possible dispatch maps conservatively to an Unknown
task rather than claiming physical cancellation; caller cancellation, source
loss or uncertain commit/readback may leave DispatchRecorded held for inspection.
Restart recovers that dispatched task as Unknown with no answer/replay. Intent-only
legacy recovery remains Interrupted. Late output cannot append an answer or release
an unquiesced provider slot prematurely.

An adapter-reported timeout or exception closes that turn's tool ingress and
signals its child work before recording usage. It does not cancel the caller,
terminal storage, another request or a later queued message. Clarification uses
both the turn and question cancellation tokens for validation and presentation.
Stream disposal joins the producer even if a cancellation callback throws;
failed cleanup is not proof of settlement.

In full and compact Chat, including retained history, the ordinary timeout
message is **The request timed out.** Stale waiting/running progress is not a
live status. Separate approval, uncertain-effect and unconfirmed-commit warnings
remain authoritative; a timeout alone neither proves rollback nor invites retry.

### Running-turn check-ins - 2026-11-28

Ordinary conversation turns, local or hosted, have no whole-turn time limit
([decision](Decision_Register.md#turn-lifetime-check-ins---2026-11-28)). After
each check-in interval of active time (`settings.sessions.execution.active-deadline-minutes`, default
five minutes) the running-turn status in that session shows one check-in card:
**Keep going for another interval**, **Keep going for these minutes** (1-60),
**Keep running until done** or **Stop this turn**. The turn keeps running and
publishing provisional output while the card is open; nothing waits for it.
Typed or activated-voice replies `keep going`, `keep going for 10 minutes`,
`keep going until done` and `stop this turn` answer the single current
check-in after an exact readback, under the protected-call spoken-approval
policy ([voice route](../src/Kora.Application/ViewModels/MainViewModel.TurnCheckIns.cs)).
Several pending check-ins or a withdrawn target refuse the reply.

The card is a volatile host-owned observation on
[ConversationExecutionStatus](../src/Kora.Core/Conversation/ConversationExecutionStatus.cs),
not a persisted question, approval or grant. It never occupies the single modal
native question slot, so in-turn permission cards remain available. Each answer
names the exact running turn and check-in; stale or repeated answers refuse.
Stop uses the ordinary audited running-conversation cancellation, joins owned
resources and retains a truthful terminal outcome. An unanswered check-in
closes when the turn ends. Issuance and answers use trusted typed audit; without
it the turn stops instead of running without a check-in
([owner](../src/Kora.Application/Hosting/OrdinaryTurnCheckIns.cs),
[regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.CheckIns.cs)).
A request or routing review window bounds confirmation only until the exact work
is accepted or dispatched; the accepted turn then runs on its own clock, and its
reviewed one-task output stays current with that clock. Session, control,
source and cancellation checks still apply throughout.

Schema 12 [migrates the message revision constraint](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationExecution.cs)
transactionally from schema 11 to admit terminal revision 3; exact legacy schema,
integrity and authority are validated before replacement. It retains every
original payload, sequence, task and audit byte and the private-copy lifecycle. Legacy
message format 1 canonical bytes/digests are unchanged (new null fields are
omitted). Format 2 is admitted only for a bound execution: revision 2 is
dispatched and revision 3 terminal, with independently versioned response
format 1. Unknown/corrupt/noncanonical formats fail closed. Execution and
terminal revisions invalidate existing conversation snapshot cursors. The
100-message allowance and chronological sequence count original USER submissions,
not assistant bodies. Complete 50-record/64-KiB pages include the response once;
no separate body cache/table/index or unowned copy is added. Existing disposition,
retention, private/tombstone and journal/free-page cleanup remove the entire cell,
including assistant output, while preserving independent audit/grants.

Sessions/compact rows, immediate submit outcomes and retained
Details show complete inert **ASSISTANT** text separately from original
**USER** and typed **HOST**. Details exact-source/digest and original-text
reuse remain USER-only; assistant output acquires no clipboard, export,
rich-link or reuse authority. Existing USER/HOST lexical filters still search
only original USER and typed HOST fields, not generated prose or full session.
All private/source/lifecycle/selection/close fences clear assistant projections.
Saved-draft recovery, Compare, dirty-buffer decisions and immutable submission
origins stay unchanged. No history/recall/egress assembly or automatic session Done
is added.

Deterministic [Core response tests](../tests/Kora.Core.UnitTests/Conversation/ConversationResponseTests.cs),
[integrated retained loop tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.IntegratedExecution.cs),
[private SQLite tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteConversationTests.Execution.cs)
and [native tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Execution.cs)
cover this path, not installed/model/provider/hardware E/Q qualification.
Follow [maintained development checks](../CONTRIBUTING.md#development-checks)
for affected changes; unrelated qualification is not an implementation prerequisite.

## Delivered passive exact-conversation lexical search — 2026-10-13

The [conversation search workflow](../src/Kora.Application/Hosting/SessionWorkspaceService.ConversationSearch.cs) reads only the addressed retained session under current private/source admission. USER text, separately typed HOST terminal metadata and retained ASSISTANT output remain distinct; search never promotes source words to host authority.

Sessions/compact retain lexical queries, observed task-state and inclusive submitted-date choices through [#428](https://github.com/roryprimrose/Kora/pull/428). Engineering ID/sequence/count/generation/revision query widgets are retired; internal domain validation and source-bound cursors remain.

Every consumed page/record is validated before exclusion or byte/result limits. The existing 100-message bound, complete 64 KiB page budget, explicit chronological ceiling/head revision and authenticated query-bound continuation remain. Invalid input is explicit, never truncation, normalization repair or a successful empty read.

Query/filter edits, cancellation, source/private/session changes and closure retire results, navigation and late callbacks without reading or changing any conversation's unsent input. Passive Done reads neither Resume nor renew activity. Submitted-date/state predicates are metadata constraints, not intent, approval, source consent, model context or execution permission.

### Exact-address original-user conversation search commands - 2026-10-20

The [reserved command family](../src/Kora.Core/Commands/SessionCommand.ConversationSearch.cs) and [host service](../src/Kora.Application/Hosting/ConversationSearchCommandService.cs) retain their exact addressed-source contract. An explicit search is not a global conversation read, draft search, implicit submission or replay. Unknown/stale targets do not select a newer or similarly named session.

The [user guide](../docs/commands-window-tasks.md#search-one-explicitly-addressed-retained-conversation) owns the current syntax and unavailable boundaries; no additional preparation-only command is approved by the existence of this implementation.

### Explicit retained ASSISTANT search

The existing [role policy](../src/Kora.Core/Conversation/ConversationSearch.cs) admits **ASSISTANT** only when explicitly selected, matching `AssistantResponse.Body` and no USER, HOST, provider or provenance fields. **All** remains USER/HOST-only for compatibility. Absent answers do not fall back; complete record/provenance validation precedes all exclusion. Lexical grammar and retained bytes remain unchanged.

The [exact command service](../src/Kora.Application/Hosting/ConversationSearchCommandService.cs) binds original role/query/channel and source to its original nonrenewing 60-second continuation. Native [Search/Next and detail retirement](../src/Kora/SessionsViewModel.ConversationSearch.cs) uses the same canonical search. [Complete page validation](../src/Kora.Application/Hosting/SessionWorkspaceService.ConversationSearch.cs) admits terminal assistant revision 3 while preserving bounded head revisions, full serialized byte budgets and exact cursor/digest/source fences.

The [complete interaction](../docs/sessions-window.md#search-retained-assistant-answers) is explicit role/query, Search/Next, inspect complete inert answer, Cancel/Clear. This grants no new context/reuse/export, retention renewal, index, persistence, model/provider invocation or profile enablement. Deterministic [portable tests](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.AssistantSearch.cs) and [private SQLite/native tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AssistantSearch.cs) cover the bounded implementation, not installed hardware/provider qualification.

### Explicit retained-answer review acknowledgement

The approved independent-conversation/readable-result usability operation is exact conversation -> **Read answers not marked reviewed** -> select one metadata row -> fresh canonical ASSISTANT Details -> deliberate **Mark this answer reviewed**. **Read all answer review flags (including undo)** supports the same exact Details -> **Unmark this answer reviewed** operation ([native owner](../src/Kora/SessionsViewModel.AnswerReviews.cs)).

D9 adds exact original typed/current-name activated **mark answer reviewed** / **unmark answer reviewed** for that single selected retained answer with its current canonical Details already open in private Sessions. Voice reads the conversation name and answer sequence through speech/privacy policy before the existing authoritative mutation; forbidden playback, protected calls and changed source/selection/presentation refuse. The request and committed audit preserve ActivatedVoice rather than relabelling it LocalUi. Native behavior is unchanged; after voice mutation the metadata page is retired and requires an explicit fresh read, never a successful zero count.

Opening, rendering, selecting, paging and polling are not evidence of human reading or understanding and never write acknowledgement. Counts mean **not marked reviewed**, not unread. Pages report observed counts, omitted matching rows and explicit Next; fresh reads include background answers. Query continuations bind the exact target, filter, message head and acknowledgement head ([contract](../src/Kora.Core/Conversation/ConversationAnswerReviewPage.cs)).

Schema 14 adds a metadata-only acknowledgement projection under the existing private authoritative SQLite store and typed audit. It binds the immutable original request, answer turn, message revision and source generation. Confirmed legacy absence means not marked; missing audited rows, malformed/unknown data and uncertain readback mean Unavailable, never a successful zero count ([storage](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.AnswerReviews.cs)).

All required canonical messages and acknowledgement records validate before exclusion or page limits. The existing closed 100-message conversation and 64 KiB complete page limits remain. Private/control/original native input, session generation/metadata, source head/revision and presenter lifetime fence reads, writes and late publication; there is no batch-through-sequence action ([host boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.AnswerReviews.cs)).

Acknowledgement neither changes retained bodies nor renews meaningful activity, deadlines, grants, source/model consent, dispatch or Resume. Done inspection remains passive. Source disposition/retention removes owned acknowledgement rows with the existing copy-cleanup policy; independent audit/grants keep their own policy. No favourites, bookmark catalogue, attention analytics, inferred reading, model source consumer or new body retention is added ([deletion owner](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Conversation.cs)).

Changing the selected conversation, private revocation or closure retires both its answer-review selection/presenter and any unconfirmed [new-task output review](User_Configuration.md#delivered-one-task-response-output). Neither transfers to another conversation or changes retained flags. Native Mark/Unmark captures the exact page, row and opened presentation at pointer press or Space/Enter; an old activation cannot change a newly opened replacement, including a reopened presentation of the same answer. Refusal preserves an otherwise-current replacement for a new deliberate activation. Delayed activations after private revocation or closure neither mutate retained flags nor publish source feedback. Native regressions hold default activation only after production tunnel capture, exercise a fresh deliberate gesture separately, and join the owned operation before fixture storage deletion even on assertion failure. Acknowledgement does not answer or finalize a pending question or establish current-question authority ([native choice and combined lifecycle regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AnswerReviews.cs)).

This is an explicit private metadata operation using the existing native-only canonical Details admission. The separate exact mark/unmark command above shares the same mutation and does not open Details, select another answer or grant model authority. Existing conversation controls/routes are unchanged. [SQLite regressions](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteAnswerReviewTests.cs) and [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AnswerReviews.cs) prove implementation, not provider/hardware/installed accessibility qualification.

## Delivered exact-session conversation/composer foundation — 2026-10-12

### Session-local unsent input and legacy compatibility - 2026-10-21

Sessions and compact share independent input for each exact session. Switching topics preserves it. Closing the last view and voluntary shutdown save it to the session's private store and ask to discard only text that couldn't be saved; reading the conversation in a later run restores it once, after which the text in memory is authoritative ([input owner](../src/Kora/SessionsViewModel.Unsent.cs), [save boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs)). Privacy/ownership retirement releases volatile state. There is no ordinary conversation Save/Reload/Clear, saved-draft catalogue, comparison, rebase or per-keystroke autosave.

Passive work refresh publishes changed lifecycle/generation to every native
composer and submission control while retaining exact session-local unsent text.
An observed Active generation does not renew the old composer source: explicitly
read that exact conversation before continuing. Switching topics preserves the
hold and leaves other conversations independent ([native regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Unsent.cs)).

Saved unsent text uses the existing audited draft table, schema and retention. Restoring copies it only into EMPTY input of the exact Active session and neither submits nor renews activity; a restore failure leaves history readable and the saved text in place ([read boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs), [tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Unsent.cs)).

Closing while Done can save only the input carried from the immediate Active predecessor, including a clear of previously saved text. The [close snapshot](../src/Kora.Core/Conversation/ConversationDraftSnapshot.cs) binds the exact Done session, prior saved revision and body being written. A passive Done read does not authorize editing or replacement. Reopening Done after restart leaves the composer empty until Restore ([restart regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Shutdown.cs)).

The [conversation service](../src/Kora.Application/Hosting/SessionConversationService.cs) retains exact original submitted USER content and its original host-issued request/task under private ownership, source, generation/revision and audit checks. Credential-like structural screening rejects before body writes; malformed/oversized content never becomes truncated or repaired success.

Original task/message/audit admission and final provider-neutral outcomes remain atomic and truthfully unavailable when runtime qualification is missing. The [admitted answer path](#bounded-admitted-local-answer-execution---2026-10-20) is separate from retaining original input. A model result never becomes USER or typed HOST authority, and uncertainty never authorizes duplicate Submit or replay.

The 100-message per-session bound is not an aggregate session/storage quota. Complete chronological pages retain the 50-record/64 KiB limit, explicit original generation/sequence ceiling/head revision and source-bound continuation. Later append cannot expand the ceiling; changed original terminal observation requires a fresh read ([page policy](../src/Kora.Core/Conversation/ConversationText.cs)).

Passive history/Details do not Resume, renew activity, run cleanup, submit or grant export/model authority. Private/source/session loss fences retire display and late callbacks. Audit stays content-minimized, separate from bodies ([retention boundary](Security_Data_Flows.md#exact-session-conversation-retention-boundary)).

Disposition and retention inventory actual conversation and legacy saved-text cells, owned journal/free pages and known copies. Unknown/live work and uninventoried copies hold completion; unrelated sessions, independent Perpetual grants and required audit remain ([SQLite authority tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteConversationTests.cs)).

## Delivered explicit expanded-prompt submission — 2026-10-13
The native owned-v2 prompt form can independently review an exact existing Active target and explicitly retain its current expanded USER text through the same `SessionConversationService`, screening, atomic message/task/audit and provider-neutral admission. Preview and old Use remain nonpersisting. No new schema, separate form-value storage, source-authority inheritance or draft import is introduced.
The final confirmation names immutable target identity/revisions and displays the entire body, with private readable SQLite/retention and unavailable-generation disclosure. Source provenance is volatile only. Cancel writes no message; stale target/source/private admission refuses, and uncertain COMMIT requires exact receipt inspection without replay. See [prompt controls](../docs/instruction-editor.md#submit-an-expanded-request-to-one-exact-session).

## Exact-session provider policy

The [durable provider choice](Model_Providers_Memory_And_Knowledge.md#session-overrides-and-effective-resolution) belongs to one exact session. A chat captures confirmed defaults at creation; schema 26 also captures the pre-change defaults for retained legacy chats without rewriting their existing policy or audit bytes. Defaults and overrides carry no execution authority and are deleted with the session.

Native selected-session and exact typed/current-name activated review/confirmation share original-user/private admission, generation/policy/app/catalogue/account fences. Session retention/disposition inventory and remove the policy; passive status does not renew activity or create dispatch authority. Provider-neutral turn admission captures immutable resolution and policy revision; later policy edits never mutate an admitted turn. Generic routing, one-turn directives, authentication/providers and buffered-bootstrap rerouting remain unavailable.

## Durable Single-File Session Attachment

The [bounded R26.1e attachment](File_And_Folder_Ingestion.md#delivered-durable-single-file-session-attachment---2026-10-10) belongs to one exact host-owned session, not the picker request's random session, a selected display name, provider conversation or model context. Native metadata review and separate durable-copy confirmation admit only one immutable UTF-8 text/Markdown file, up to 256 KiB original bytes, within the sixteen-retained-file private-profile bound; no eviction or silent replacement.

Interaction schema 8 preserves existing memory/grant, queue/admitted-deadline, history/retention rows and old audit hashes. Source format 1 stores exact original bytes and validated historical source/revision/item/digest, profile/session/generation and capture provenance. Neither the retained descriptor nor its old path can authorize dispatch, fresh filesystem reads or egress.

Native full-source inspection and the same lexical-lines citations remain available after restart and for retained Done sessions, without resuming them. Browsing does not renew meaningful activity or invoke cleanup. Existing passive-inspection/source-copy/retention fences, original/current privacy/control generations and actual quiescence remain mandatory.

If native inspection invalidation notification fails during attachment-owner shutdown, disposal still clears pending capture review, joins retained reads and controls, and disposes the shared capture action before propagating that failure ([owner](../src/Kora.Application/Hosting/SessionFileAttachmentService.cs)).
Late reads remain cancelled, fresh reads are rejected, and retained storage is unchanged ([regression](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.Attachments.cs)).

Exact reviewed attachment removal revokes native view/search before atomic body/path-metadata removal and owned-journal verification. Session disposition and ordinary deletion inventory the same copies; live/Unknown work and uninventoried copies hold completion. Content-free provenance remains, original user files and unrelated/kept sessions/Perpetual grants do not change. No body is added to history, memory, preferences, models, logs or audit text.

The separate [retained metadata catalogue](File_And_Folder_Ingestion.md#delivered-retained-attachment-metadata-catalogue---2026-10-11) retains Browse/ExactId, lifecycle, media type, copy status, byte bounds, ordering and Find within selected displayed metadata. Technical correlation/generation/digest query widgets are removed.

Displayed provenance and complete-source/cursor validation remain internal requirements. Catalogue metadata never proves body availability, current source integrity, session authority, consent or activity. Inspect separately revalidates the exact retained copy; no original-path read or automatic refresh is implied.

## Current Implementation and Design Gap

Public diagnostic scheduling/preparation/settings are retired. Inspection, reviewed cancellation/removal/clear and internal scheduler/store/configuration/audit invariants remain. Passive refresh never replays old work ([compatibility contract](Work_Management.md#delivered-deterministic-local-version-queue)).

Current-run pending-question recovery uses only the host's original live wait/key/revision/expiry. It restores committed QUESTION drafts, not conversation input, and creates no task/question/grant/dispatch. Restart has no live registration ([question recovery](Interaction_Fallback.md#current-run-dismissal-recovery---2026-10-11)).

Normal loaded-event browsing retains category/reason only. It clears stale selection/review on edits, source/private retirement and refresh; internal source/correlation/profile validation remains. Event text cannot retarget questions, authorize work or establish a global all-clear ([local event contract](Proactive_Interaction.md#native-content-free-loaded-event-filters)).

Selected-work refresh binds its original native notice-surface lifetime before reading or publishing work. Hiding/reopening cannot lend a retired refresh a new lifetime or consume an undisplayed completion; fresh observation remains separate ([publication owner](../src/Kora/SessionsViewModel.Work.cs), [native regression](../tests/Kora.Windows.IntegrationTests/ConversationNoticeTests.NativePublication.cs)).

The remaining sections distinguish implemented session metadata/history/retention and original-task controls from proposed general execution. Neither retained diagnostics infrastructure nor deterministic test evidence qualifies production providers, arbitrary workers, effects or model routing.

### R12 Bounded Session Retention Delivered - 2026-10-09

Schema v6 preserves v5 queue authority and adds one durable per-session meaningful-activity timestamp. Default
archive is 24 hours and deletion 30 days from that same timestamp, not from
creation/archive. Create/resume, admitted substantive original-user work,
accepted final answers/cancellation and real dispatch/terminal progress refresh
it monotonically. Drafts, passive browse, rename and control/configuration
bookkeeping do not. Unknown historical activity gets a conservative migration
baseline; no chronology is fabricated. Native future-only
[configuration](User_Configuration.md#r12-bounded-session-retention-delivered---2026-10-09)
does not alter existing due dates without subsequent meaningful activity.

Startup checks and an owned one-minute host-only maintenance timer
process at most 32 candidates, never execute or schedule work. Intent-recorded,
dispatched, Unknown work, unresolved questions and current-run control
authorities hold rather than being abandoned; held controls cannot starve due
idle sessions. Exact-generation audited Perpetual session marking
holds the whole session, independently of Perpetual permission grants. There
was no marking UI in this original slice; the native increment below supplies it. Archive revokes source/generation/scoped authority but
preserves content and does not reset the activity clock.

Each maintenance batch uses one UTC cutoff for candidate selection and its
archive/delete effects. UTC moving behind that cutoff during source retirement
or before the lifecycle COMMIT holds uncommitted changes explicitly; it does
not renew recorded deadlines. Forward movement cannot promote a selected
archive into deletion in that batch. A fresh maintenance observation can find
later-due work. Once deletion revocation commits, clock correction does not
interrupt the existing finite owned-copy cleanup and acceptance.

Native SQLite failures cross the Windows retention boundary as explicit storage
failures, not native exceptions that permanently fault the maintenance timer.
The failed attempt reports held cleanup without a successful batch receipt;
a later timer tick repeats existing ownership/privacy/policy admission before
retrying. Transaction failure before commit preserves durable state, while
post-revocation incomplete acceptance retains its separate recovery semantics.
No retry executes retained work, renews activity or changes independent retention
domains. Deterministic [storage failure](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteSessionRetentionTests.cs)
and [owned timer](../tests/Kora.Application.UnitTests/Hosting/SessionRetentionServiceTests.cs)
regressions cover recovery and clean shutdown without false success.

Deletion awaits source/presentation revocation, removes owned history,
question/draft/answer, task/event/wait/run, terminal queue, observation, scoped-grant and metadata
content, legacy task copies and authenticated owned artifacts/staging, and
clears SQLite row/index/free-page and committed rollback-journal copies.
Unrelated sessions, independent artifact deletion owners and independently
Perpetual grants survive. Only exact-ID content-free authority tombstones,
redacted history gaps and content-minimised independent required audit remain;
late append/publication is denied. Removing authority alone is not acceptance:
a separate final inventory receipt is required and interrupted acceptance
retries storage cleanup without execution.

Inactivity deletion uses the same in-memory SQLite rebuild as explicit
disposition, including space freed by earlier revisions or schemas, before
committing final `Purged` acceptance. Copy inventory is rechecked at that
commit fence. A rebuild, inventory or final acceptance failure after revocation
is explicitly incomplete, not rollback or a successful deletion count;
maintenance can retry storage cleanup without executing retained work.
Post-revocation caller cancellation does not interrupt this finite acceptance.
Unrelated live content and the independent audit chain are preserved.

Unrecognised ownership, malformed envelopes, uncertain key publication,
uninventoried storage/backup entries or hot/nonempty journals fail closed.
No managed-backup publisher/ownership format is delivered; arbitrary copies
are held, not guessed or claimed erased. No provider/user-export, forensic or
media-erasure acceptance is claimed. This entry supersedes older statements
below that retention/timers were absent from their historical bounded slices.
Full R12 remains partial; blocked R11 is required only for the remaining
general execution/queue integration, not the delivered fixed local-version queue
or this non-executing maintenance increment.

Validation after rebase onto `5755aa7d` (#118): Release 0 warnings/errors using
existing locked dependency assets; no restore/feed change needed.
Core 1,028, Application 2,860, Tools 69, Definitions 6, Windows 1,215 passed,
zero failures/skips;
portable coverage 100% lines/branches. Tests check actual plaintext absence
from database/journal, owned file removal, preservation, holds, cancellation,
invalid persistence/migration, interrupted acceptance, bounded fairness,
queue holds/inventoried deletion, restart no-replay and retained-source
invalidation of #118's selected-session work surface without losing unrelated
work or its passive-refresh/question coexistence contracts.
See the [dated roadmap receipt](Archive/Implementation_Roadmap_2026-10-11.md#r12-bounded-session-retention-delivered---2026-10-09);
installed/native/RC and full R12/A3 qualification remain open.

### R12 Native Exact-Session Retention Controls - 2026-10-10

The native Sessions panel passively reads the selected immutable ID's actual UTC meaningful-activity, archive due and delete due dates, generation, exemption audit revision and kept/purged state.
It reports only observed work/control holds; copy inventory and broader maintenance availability are explicitly unobserved, never inferred eligible. Names, traces, history, grants and old previews supply no authority.

**Keep this session** and **Use ordinary retention** each stage a native review, followed by a separate exact confirmation. Ordinary review displays the unchanged recorded dates, labels already-due observations and warns that background archive/delete may follow soon or already be due.
This is a SESSION retention hold, not a Perpetual OPERATION grant, consent, durable memory, cross-session recall or execution.

Fresh original native input, existing `SessionWorkspaceService` committed control intent, current ownership/privacy/call/input lifetime and exact nonremoved session admit the setting.
The private SQLite transaction compares generation, all displayed recorded state and the last exemption's committed audit sequence, including hold-change/restore ABA. Clock/activity, policy or another hold mutation conflicts rather than silently changing reviewed consequences. Done sessions use supported metadata-control authority without resume.

Required typed audit and hold update share one commit; terminal bookkeeping is non-substantive, followed by exact readback. Commit/receipt/readback uncertainty is not rollback or success: refresh durable state and review again, never automatically replay.
Selection changes, closure, privacy loss, purged/removed/unknown or corrupt state refuse and clear previews. Independent grants, memory bodies, source/copy inventory, unrelated sessions and the private timer are unchanged.

Inspection no longer runs maintenance. The replacement passive pre/post admission preserves confirmed retention-policy, ownership/privacy/call and verified copy-inventory checks.
Due ordinary candidates without existing live/Unknown/question/control holds deny content inspection pending authoritative background maintenance; source authority revision changes suppress late results. Exact retention-status readback is non-content observation, not a cleanup bypass.
This hold/status increment adds no apply-now, archive/delete, global default, direct typed/voice hold mutation or model descriptor. The later [single-conversation apply-now](User_Configuration.md#explicit-single-conversation-apply-now) is a distinct original-native operation.
The session search field no longer accepts IDs for retention. Selected-session retention and the separate exact-address retention commands remain independent of search; removed/purged status remains nonmutable.

Maintained [actual SQLite controls](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteSessionRetentionControlTests.cs), [portable admission](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.Retention.cs) and [headless native review](../tests/Kora.Windows.IntegrationTests/SessionsRetentionViewModelTests.cs) cover this subset.
This does not qualify installed native/accessibility, forensic/full-copy deletion, general execution or full R12/RC acceptance.

### Exact Typed And Activated-Voice Retention Review - 2026-10-20

The strict reserved grammar accepts only canonical nonempty immutable session GUIDs, never names or current selection.
Activated voice requires the current assistant-name prefix; invalid reserved input is not a question answer or model request ([parser](../src/Kora.Core/Commands/SessionCommand.Retention.cs), [input routing](../src/Kora.Application/ViewModels/MainViewModel.Sessions.cs)).

```text
session retention status <session-id>
session retention review <session-id> keep
session retention review <session-id> ordinary
session retention confirm <session-id> <review-id>
session retention cancel <session-id> <review-id>
```

Status is a passive exact metadata observation, not maintenance or cleanup eligibility.
Review discloses the original recorded UTC dates, generation, committed exemption audit revision, channel and 60-second expiry; ordinary retention may already be due. Confirmation or cancellation consumes the memory-only review once.
A changed source, privacy/call/input revision, expiry, generation, date or hold-change/restore ABA refuses the handoff ([command workflow](../src/Kora.Application/Hosting/SessionRetentionCommandService.cs)).

**Route limit:** command confirmation opens the same exact native review; it does **not** change the hold.
The original command channel remains attached to the review and linked presentation activity. A genuine **new native decision** is required because both owning application and SQLite write contracts require fresh native input.
No voice input is relabelled LocalUi, and no requested/terminal hold audit is manufactured for opening a panel ([native handoff](../src/Kora/SessionsViewModel.Retention.cs), [owning action](../src/Kora.Application/Hosting/SessionWorkspaceService.Retention.cs), [private transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.RetentionControl.cs)).

The subsequent native decision uses the unchanged committed control intent, atomic audit/hold transaction, physical COMMIT admission and terminal/readback path. The shared recorded-state comparison includes the exemption audit sequence.
Done sessions remain Done without resume; opening/status never reads content, renews activity or runs maintenance.
Unknown/unconfirmed opening or commit outcomes are not success or rollback and are never automatically retried ([recorded-state rule](../src/Kora.Core/Storage/SessionRetentionObservation.cs), [deterministic native/private SQLite tests](../tests/Kora.Windows.IntegrationTests/SessionsRetentionCommandTests.cs)).

This is one SESSION hold, not a grant, consent, memory, provider permission, cleanup action or global retention setting. Model retention control remains unavailable; the six read-only descriptor families are unchanged.
Implementation consumes only the existing native retention seam with deterministic fakes/private SQLite tests; installed-native, acoustic, provider, hardware and RC qualification are not claimed ([bounded command tests](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.RetentionCommands.cs)).

### Delivered Bounded Ordered Interaction History - 2026-10-09

The authoritative `SessionHistoryEvent` projection records only actually
host-committed question snapshots/final answers, decision metadata and task-state
receipts. It is **not a full conversation store**: bootstrap user/model messages,
response bodies and general conversation composition were never durably admitted
and are unavailable, not fabricated from diagnostics. A successful task receipt
does not prove an external effect. Draft transitions have decision metadata, not
final-answer text; migrated current records are explicitly `Baseline` snapshots.

Schema v4 adds per-session history heads and immutable event/source projections
under the existing authority lease and transaction. Store transitions, not a
model, name, diagnostic mirror or arbitrary append API, author the events.
Stable event GUIDs, session-local monotonic sequences, source IDs/revisions,
session generations and SHA-256 provenance survive restart. Required typed
audit/task provenance is checked; audit is not mined to synthesize turns.
Validated v1/v2/v3 migrations preserve original authority/audit/task bytes.
The v3-to-v4 transaction adds an explicit gap followed by labelled current
snapshots; GUID sorting is not presented as pre-migration chronological order.
Unknown schemas, inconsistent projections/heads and failed migrations are
unavailable; a rollback/retry performs storage maintenance, never execution.

`session history <exact-id>` and `session get <exact-id> <event-id>` share
`SessionWorkspaceService` with the native Sessions viewer. Typed and currently
configured-name activated command prefixes select only the grammar; names never
resolve sessions. These routes write no control intent, terminal receipt, audit,
meaningful-activity timestamp or lifecycle state. Private ownership/inspection
and originating channel/revision are rechecked before presentation.
Native history uses an explicit exact-ID field, bounded inert text, keyboard
buttons and accessible names; it changes no question, approval, focus or voice
target and provides no reply/playback controls.

Pages default to 25, at most 50 records/64 KiB complete output. Continuations
bind the exact session, authorization generation, original sequence ceiling and
last returned sequence; later appends cannot expand a snapshot. Lifecycle
changes invalidate continuations. Oversized individual content is explicitly
`Unavailable` with stable metadata/citation retained, never silently truncated.
Exact event lookup cannot cross sessions. Gaps, metadata-only, unavailable and
redacted records are distinct. Passive reads do not resume a Done session.

Logical disposition retains readable exact history citations but atomically
redacts history source/content alongside the existing removal of live question/
answer/name/observation/scoped-grant rows. Event ID, sequence, source revision
and provenance digest remain stable; the Removed identity remains excluded from
the live workspace and cannot resume or gain meaningful appends. Its known ID
can inspect only redacted history. The preview digest includes history, excluding
only the confirmation's own fresh control receipt; concurrent addressed work
invalidates the preview. Cancellation/audit/admission failures roll back together.
No history timer, automatic purge, apply-now or physical-copy erasure is added.

Shared-profile skill inspection, immutable local file previews and clipboard
inspection remain volatile/read-only control content, not conversation turns,
attachments or model input. Their paths/text/provenance are never imported.
History never reconstructs captions or authorizes replay: only fresh separately
admitted actual playback can create a caption. History content never enters logs,
activity tags/baggage or model context, and retrieval has no network/model
dependency. Full composer, model history reasoning, Ask Evidence, broad
export, queues and scheduler remain unavailable. Unique storage/interruption/
capacity/copy evidence in the storage experiment is retained, not deleted or
claimed replaced by this increment.

### Delivered Passive Session-List Name and Exact-ID Search - 2026-10-10

The [metadata service](../src/Kora.Application/Hosting/SessionWorkspaceService.ListSearch.cs) supports bounded Browse, literal name substring, whole exact name and immutable exact session ID for internal callers. These are not modes of the [live search field](#cross-conversation-content-search-and-exact-match-navigation). Duplicate names do not confer identity or choose action/voice authority.

Original metadata/name validation, full-row validation, optimistic source identity and private host admission remain authoritative. Metadata-only voice actions require their original focused target and cannot act on a live title/content query.

Pages are bounded mutable keysets, not a historical or exhaustive inventory. Zero matches may have Next; omissions and changed/unavailable sources stay truthful. Names cannot retarget a session action or infer permission, and switching topics retains independent unsent input ([presentation](../src/Kora/SessionsViewModel.ListSearch.cs)).

### Delivered Passive Exact-Session Lexical History Search - 2026-10-09

The [receipt search presenter](../src/Kora/SessionsViewModel.Search.cs) reads supported retained interaction receipts for the exact session, separately from ordinary conversation-body search. Meaningful receipt kind, task state, decision, question state and answer-channel choices retain explicit Any through the [ordinary-search correction](https://github.com/roryprimrose/Kora/pull/428).

Raw task/request/question/source IDs, revision/generation and technical range query widgets are removed. Internal typed metadata, provenance and complete-source validation remain unchanged. Source/private/selection changes, invalid input and cancellation retire pages and late callbacks; reading never answers/replays work, resumes a session or renews activity.

Result Details use their original immutable cited source and independent disclosure checks. Finite pages with Next and unavailable/omitted data are explicit, not a global or exhaustive history claim ([guide](../docs/windows-and-tray.md#bounded-passive-interaction-history)).

### Delivered Minimal Sessions Workspace - 2026-10-07

The bounded deterministic command extension now shares this workspace's host
service and guarded transactions: typed and activated voice expose
`session help/list/status/inspect/create/rename/done/resume`. The single
[typed grammar](../src/Kora.Core/Commands/SessionCommand.cs) owns quoting and
input/page/result limits; [user syntax and recovery](../docs/commands-window-tasks.md#bounded-exact-id-session-commands)
describe actual availability. Exact immutable IDs and explicit generations/
metadata revisions are required; names remain labels only. No implicit
selected-window, title or approval target exists. Pending bootstrap questions
and approvals block these commands without cancellation or retargeting.
Every accepted command owns fresh deliberate lineage and a durable control
intent; observational reads never change authority. Voice enablement/consent,
origin, private presentation and call/recovery revisions remain checked.
Protected-call voice mutations are explicitly unavailable, not deferred.
Full session routing, transcript persistence, scheduler, general effect cancellation, recoverable-copy deletion,
retention and model-facing session tools remain unimplemented.

### Delivered Bounded Exact-ID Logical Disposition - 2026-10-08

**Preview-launch consumer - 2026-10-20; D9 confirmation extension:** original typed/current-name activated voice accepts `review session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` and the separate `confirm session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>`. The reserved grammar rejects malformed, oversized, control-bearing and quoted/name/selected inputs before question/model fallback ([parser](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs)).

Application admission delegates to a narrow private-native presenter; desktop opens the existing authoritative preview action for the supplied revisions, without following a newer generation or metadata revision. The native surface shows the complete inventory and existing scope/exclusions; preview opening returns none to speech, model context or automatic clipboard ([Application seam](../src/Kora.Application/Hosting/ISessionDispositionReviewPresenter.cs), [shared action](../src/Kora/SessionsViewModel.cs)).

Review cannot remove data. Confirmation requires separate deliberate original input and a single matching current host-held preview. For activated voice, the conversation name, every inventory count and logical scope/exclusions are read through speech/privacy policy before the same commit; forbidden/incomplete playback refuses. Protected calls refuse command confirmation. Source, selection, preview, original channel, name, consent and private/native ownership are revalidated after readback and across commit. Replaced/late previews cannot revive. Typed/native confirmation uses the existing displayed review; voice stays ActivatedVoice through typed audit with no session content ([host gate](../src/Kora.Application/Hosting/SessionWorkspaceService.Disposition.cs), [native owner](../src/Kora/SessionsWindowController.cs)).

Review navigation preserves session-local unsent input without a Save decision. Confirmed disposition retires affected volatile text; stale store/control/session/copy/resource/private admission retains refusal and recovery, never retry or synthetic consent ([native tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.DispositionReview.cs), [store tests](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteSessionDispositionTests.cs)).

This consumes the delivered preview and exact disposition-confirmation Implementation subset only. It adds no cleanup, forensic-erasure, provider, physical/audio or installed-native qualification claim; unrelated Enablement and RC qualification remain outside this bounded command ([scope](../src/Kora.Core/Storage/SessionDispositionPreview.cs)).

New original input retires an in-flight launch without overwriting the newer response. Preview has its own exact-session request with original origin and a causal ActivityLink; a later native confirmation gets only its ordinary fresh native authority ([routing](../src/Kora.Application/ViewModels/MainViewModel.SessionDispositionReview.cs), [desktop action](../src/Kora/SessionsViewModel.cs)).

An existing private draft-recovery review blocks command launch rather than being stolen; passive refresh pauses during that review, while explicit source/lifecycle controls retain their existing revocation behavior ([presentation gate](../src/Kora/SessionsViewModel.Work.cs), [regression tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.DispositionReview.cs)).

The native Sessions workspace has separate **Preview logical disposition** and
**Confirm logical disposition** actions. This is explicitly not full R12
deletion. Preview resolves the exact existing ID, displayed authorization
generation and metadata revision under private admission, enumerates live rows
and discloses retained data. It records no control intent and changes nothing.
The Application host holds the single-use preview; confirmation must be fresh
LocalUi input with the same proposal and unchanged control revision. Voice,
typed `session delete`, models, title matching and implicit selection are not
admitted deletion routes in this increment.

The Windows writer revalidates authoritative task/question state and a framed
digest of all addressed live authority records and task revisions, not a
bounded UI page. Unknown IDs, stale generations/metadata, any intervening
addressed work (even if completed), questions owned by live tasks,
nonterminal or unresolved Unknown work, lost ownership/privacy/call admission, missing or
corrupt storage fail closed. Reviewed deletion of Active and Done sessions accepts
the [same historical attempts](Security_Data_Flows.md#native-history-retry-boundaries)
as explicit Done. It never cancels, reconciles or abandons work to
make disposition eligible. Resolve supported pre-dispatch waits explicitly;
general uncertain-effect disposition is unavailable.
The desktop control gate consumes the existing `IsProtected` call policy,
including uncertain manual-call evidence even when automatic state reads
Clear/Unavailable; independent passive inspection does not become mutation
authority.

Under the shared authority lease and one transaction, disposition advances
generation, writes a non-reusable Removed tombstone, removes only that session's
live metadata/name, host observations, questions/drafts/answers, admitted wait
bindings and scoped grants, and commits both fresh control terminal success
and required typed audit. Independent Perpetual records, unrelated sessions,
task/event provenance and audit chain remain unchanged. Removed sessions are
not live-workspace browsable or resumable; the later bounded history increment
permits exact-ID inspection of redacted citations only. The task writer rejects new intents and late
outcomes; interaction/snapshot/lifecycle paths cannot append to or recreate a
Removed identity. A competing append wins before disposition and blocks or
invalidates it, or loses after the committed tombstone.

**Retained/unavailable:** opaque tombstone and task/event IDs/states/revisions,
content-minimising authority audit/digests, independent evidence/diagnostics,
Perpetual provenance, inert legacy migration storage, SQLite journals/free pages
and any copied database remain. General conversations/history, managed session
artifacts/snapshots/indexes/caches and inventoried managed-backup deletion are
not implemented. User exports/provider copies are outside local deletion.
No forensic, cryptographic-erasure or full R12/A3 deletion acceptance is claimed.
No retention setting, inactivity timer, automatic purge or apply-now behavior
is added. See [the user workflow](../docs/windows-and-tray.md#logical-session-disposition).

Precommit audit/gate/cancellation failures roll back the tombstone, live rows
and terminal success together; an incomplete control intent is recoverable
without execution. After COMMIT, terminal success is already durable, so
restart never appends a recovery receipt into a Removed session. Receipt or
commit uncertainty remains an explicit error, not rollback or automatic retry.
Owned-process interruption, actual production SQLite, native-state and portable
host tests maintain these boundaries; installed/live visual/accessibility and
physical power-loss acceptance remain open.

### Bounded Authoritative Task Observation and Pre-dispatch Cancellation

The independent native evidence inspector's opt-in **AuthorityAudit** source
reads this same committed schema-v3 interaction authority, not a diagnostic
copy. Task/question/grant changes are shown as their committed typed revision/
digest references and recorded outcomes; no historical payload or effect is
fabricated. It never records control intent, answers questions, retargets
approvals, refreshes meaningful activity or queries the frozen legacy ledger.
See [bounded source and cursor semantics](Information_Display.md#delivered-bounded-native-evidence-inspection).

#### Original control admission is typed state, not audit history

Local-context and bundled fixed-action dispatches from original typed or
activated-voice input are admitted through one typed `task_original_control`
row per task. The row is written by compare-and-set in the same transaction as
the task's revision-2 `DispatchRecorded` write and the mandatory audit
append. It records the admitted session generation, the source (local context
or bundled fixed action), the host run and a digest of those values with the
exact dispatched task. It is accepted only while the task is still the
revision-1 intent in the active exact generation and current run, with no
version wait, conversation message or queue entry. One row means one source:
a second source, a replay, a changed generation or a terminal task is
refused.

Task observation reads only that row and recomputes its digest. The source is
current only when the stored generation and run both match the live session
and host run; after restart or a new generation it is shown as a prior
admission and never readmitted. The audit record is history only. Its action
names and payloads never choose a source, grant admission or revive a task.
Validation checks retained audit commits above the retention anchor still
contain the exact typed change as an integrity check. Lawfully pruned commits
leave the row verifiable by its own digest. A missing, duplicated,
tampered or rolled-back row fails closed. Removing a chat removes its rows.
Earlier stores gain no rows from audit history; their original control tasks
stay unclassified and non-current, and ordinary conversation tasks keep their
own route.

Exact typed and activated voice `task status <session-id> <task-id>` and
`task inspect <session-id> <task-id>` expose only the addressed existing
durable task, session generation, admitted source/current-run distinction
and complete bounded question record when present. Unknown/foreign IDs do
not resolve by title, window, model output or trace. States are receipts,
not inferred progress, planned steps, ETAs or physical effect cessation.
The single session-command grammar owns the 1,024-byte input and 64 KiB
complete-output bounds; inspection does not extend meaningful activity.

`task cancel <session-id> <task-id> <task-revision> <generation>
<question-id> <question-revision>` and the native workspace's **Inspect exact
selected task** / separate **Cancel inspected pre-dispatch wait** share one
host service. Fresh deliberate original-user control intent, current
ownership/privacy/channel/call-revision admission and all exact conflict
tokens are required. Safe cancellation introduces no effect and does not
promote unknown user IDs into a fabricated host session: the actual existing
session is resolved under private admission before recording fresh control
intent. Admission is checked again after resolution and at COMMIT. It does not
require the lifecycle mutation's unprotected-call permission; voice still
requires admitted activation. Legacy bootstrap questions/approvals keep their
existing targets and blockers. Always-available stop/recovery is unchanged.

Only an already admitted current-run native local-version wait is cancellable.
Its question precedes dispatch. A separate host-owned run/wait record, not
question purpose/source text, proves the admitted source. The answered exact
key alone reaches the pre-dispatch gateway. Task terminal cancellation,
question revision/status, target observation revocation and required trusted
typed audit share one transactional store and COMMIT. No grant is created or
consumed; unrelated work/sessions and independent Perpetual grants survive.
Answer/cancel/dispatch/revision/expiry races have one truthful winner; stale,
foreign, expired or previous-run targets refuse. Late/disposed input cannot
resume or dispatch. A possible committed outcome followed by receipt failure
requires inspection, never a rollback claim or automatic retry.

The [native presenter](Interaction_Fallback.md#synchronized-native-terminal-publication---2026-10-12) now publishes terminal state and completion together. The original and external cancellation channels retain the same committed receipt without overriding an earlier denial/failure. Private clearing remains mandatory after completion; session/task/question/revision/generation admission and the durable atomic cancellation/audit contract remain unchanged.

Schema v3 consolidates the existing ordered task ledger into the private
interaction partition, preserving identities/events, session generations,
metadata, questions/grants and exact audit bytes. The fully validated legacy
task ledger is frozen before a complete destination schema transaction and
retained inert. Interrupted migration can revalidate/retry storage maintenance
only; lost/corrupt authority is not reconstructed as empty state. Evidence
projections/retention remain independent. Previously dispatched/Unknown work
stays uncertain/quarantined and is never relabelled Cancelled. This bounded
slice closes no full R12/R13/A acceptance, scheduling, queues, workers, content
retention/deletion, runtime/model-management execution or model task tools.

**Sessions** in the tray, exact **open sessions** (configured-name prefix
supported), and **Ctrl+Shift+S** in the compact response open a native
workspace over the existing production authority partition. Refresh and
keyset Next expose Active/Done IDs and authorization generations, not
invented titles or general conversations. The selected passive detail reads
actual typed questions/options/drafts/answers, request/task IDs, revisions,
channels, generations and current durable task records. Separate selected-ID
Evidence uses the existing bounded diagnostic/audit/span/link reader; missing
session/conversation evidence remains explicitly unavailable. Pages default
to 25 records and the store accepts at most 50. They are observations across
separate bounded reads and independent evidence projection, not an atomic runtime ledger; refresh for concurrent
changes. Passive pages require existing private partitions and never create a
replacement when storage is missing. Removed authority tombstones are not
offered as browsable sessions.

Reading, selecting and keyboard navigation never admit a reply, select an
approval target, update activity, resume, or restore model/provider context.
The original minimal slice had no composer, rename/create metadata, scheduling, archive timer, full deletion,
retention, export or model lane is added. Full R12 conversation/work/queue/
retention/delete and full coordinated R14/native acceptance remain open.

**Mark selected ID Done** and **Explicitly resume selected ID** are distinct
trusted local-user initiations. The host creates a fresh exact subject-bound
control intent and activity; the expected generation from the displayed
observation is only an optimistic conflict token. Control intent requires an
existing private task ledger, and lifecycle requires existing session authority;
neither recreates missing storage and guesses that forgotten work is idle.
Current private desktop
ownership, unlocked privacy admission and unprotected known call policy,
including its revision, must still hold at the authoritative commit.
The consolidated authority lease/connection stays held through the single
COMMIT; no second nested interaction lease is acquired. Apart from the fresh
revision-1 control intent and the host's own pending Details offer, nonterminal tasks and unresolved Unknowns block.
The existing verified retry-cut rule still applies. Explicit Done and Restore
also accept [verified historical attempts](Security_Data_Flows.md#native-history-retry-boundaries)
without a retry. The [store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationRetry.cs)
checks the original settlement and active history independently of the
current lifecycle generation. A recovered dispatch with no complete settlement
remains blocked. This changes neither pending admission, automatic
retention nor reviewed apply-now. Explicit Done withdraws the host's Details
prompt and cancels remaining questions of finished work in the same audited
transaction. A question still waiting on a live task blocks even after expiry.
No answer, approval or task success is inferred. Unsupported work state or
corrupt/overflowed authority is refusal, not an empty idle result.

The existing lifecycle transaction commits generation advancement, scoped
grant invalidation, fresh-observation removal and required typed authoritative
audit together. Each Done/resume advances generation. Independent Perpetual
records and typed history are preserved. Resume never replays tasks, revives
old questions/approvals or transmits old context. Commit/audit/receipt failure
is visible; cancellation is not a claimed rollback after a possible commit.
Restart reads durable state and performs existing no-replay recovery, not
automatic lifecycle completion. Privacy closure cancels and clears the
workspace, without revealing old content on unlock.

#### Bounded validation and experiment disposition

On the original isolated `281393c` baseline, root Release/analyzers completed with zero
warnings/errors. Maintained suites passed: Core 411, Application 1,322 and
Windows 728, with fresh-only portable **100% line and branch coverage**.
Actual private production SQLite tests cover bounded pages, typed history,
cross-session isolation, Pending/live/Unknown blockers, stale generations,
call/ownership revision changes at commit, required audit failure, concurrent
lifecycle/intent leases and before/after-COMMIT owned-process kill/reopen for
Done/resume. Fake native state covers close/privacy and cancellation-ignoring
late reads. No live app, user-data, microphone, clipboard or OS-session trial
was run; native visual/screen-reader/DPI acceptance remains open.

After rebasing onto peer-merged `1506b7e`, the combined maintained suites passed
Core 450, Application 1,327 and Windows 731, again with fresh-only portable
100% line/branch coverage. Missing-ledger lifecycle admission is now tested:
control cannot initialize a replacement task ledger and infer forgotten work
is idle, or recreate missing session authority.

R02's generic atomicity and intent/no-receipt expectations are maintained
against production semantics, rather than treated as production admission.
No executable proof file is removed: its intertwined SQLCipher/envelope,
WAL engine comparison, crypto/artifact/keyed-backup/rekey/leakage/native-provider
cases remain unique. See the
[equivalence assessment](../experiments/r02-storage-proof/README.md#maintained-minimal-sessions-equivalence-assessment---2026-10-07).

### Delivered Bounded Session Metadata and Explicit Creation - 2026-10-07

On dispatch baseline `d0a8e82` (#68), the native **Sessions** surface adds a
name draft, **Create empty Active session**, and **Rename selected ID** over
the shared [workspace service](../src/Kora.Application/Hosting/SessionWorkspaceService.cs).
Create deliberately allocates a new immutable ID, Active generation 1 and
metadata revision 1. It creates no executor, execution task/context, model
conversation, question, approval or permission. The fresh administrative
control intent/terminal receipt is retained by the existing task ledger for
audit and no-replay recovery; it is not dispatched work.

Names are intentional private user content, persisted only in the interaction
partition, never diagnostic messages, activity names/tags or raw audit
envelopes. The authoritative [domain rule](../src/Kora.Core/Hosting/SessionName.cs)
requires nonblank NFC Unicode, no surrounding whitespace, valid UTF-16,
at most **120 Unicode scalars / 480 UTF-8 bytes**, and no control, format,
line-separator or paragraph-separator characters. Invalid input is rejected,
not truncated, trimmed or normalized silently. Duplicate names are allowed:
neither a title nor the selected window resolves authority. Bounded keyset
pages expose name, metadata revision, exact ID, generation and lifecycle;
selection remains passive and retains the existing separately paged typed
question/task detail. No transcript, summary or arbitrary history schema is added.

Rename requires the exact subject ID, expected authorization generation and
expected metadata revision (0 only for explicitly unnamed legacy records).
Its atomic transaction changes only metadata/revision and the required
content-minimizing typed audit commitment. It does not resume Done sessions,
alter generation/grants, revive questions, dispatch work or extend a meaningful
activity clock. Rename can label a session with Pending/Unknown work without
resolving it; the independent lifecycle guards still apply. No inactivity clock or
automatic retention behavior is delivered by this slice.

Create and rename require fresh original LocalUi/ActivatedVoice lineage,
existing private task/interaction stores, current ownership/privacy and known
unprotected call policy/revision, rechecked immediately before COMMIT. Native
controls use the same host service; only **open sessions** is currently admitted
as a typed/voice session command. Name-based targeting, spoken Create/Rename,
model routing and a session composer remain unadmitted. Selection never
retargets global input or approval. Privacy closure clears the draft and all
late content. Failure/cancellation is visible; a possible committed outcome
is inspected before retry, not replayed or claimed rolled back.

The private interaction application ID and partition remain unchanged.
Schema **v1 -> v2** validates exact legacy schema, integrity and all existing
authority/audit records before transactionally adding the bounded metadata
table and version. Legacy IDs remain explicitly unnamed, not fabricated
titles. The migration preserves generations, questions, observations, scoped
and independent Perpetual grants, task records and audit bytes. Unknown/old
unsupported versions, malformed schema/content, downgraded metadata commits,
missing committed metadata, stale row/audit commitments and missing files
refuse without initializing replacement authority. Schema maintenance is
not session admission or meaningful activity.

Maintained tests cover actual owned SQLite durable reopen/migration,
preservation, stale/competing revisions, duplicate-name exact-ID isolation,
privacy/call revision races, cancellation and required audit failure; native
VM/static composition covers explicit controls, passive selection and content
clearing. Owned-process kills before/after Create, Rename and migration COMMIT
verify atomic reopen and no automatic replay. Release/analyzers and portable
**100% line/branch** coverage pass. Native visual/screen-reader/DPI and installed
privacy trials remain open. This is not full R12, R14 or A3 acceptance.

No storage experiment executable is removed: production metadata/migration
and kill/reopen checks supersede only the matching generic expectations,
not unique SQLCipher/envelope, WAL comparison, artifact/backup/rekey/leakage,
DPAPI or native-provider evidence. Historical receipts remain unchanged.

### Bounded R05 Foundation Boundary

The [native exact-grant management subset](User_Configuration.md#delivered-native-exact-operation-grants--2026-10-10) now adds bounded passive inventory/current inspection and explicit one-ID/revision revocation. Reads create no task intent or meaningful-activity extension. Revocation uses a fresh [original-user control admission](../src/Kora.Application/Interaction/ExactGrantControlAdmission.cs), never the stored proposal/request/trace or a retired origin session as authority.

The [narrow store seam](../src/Kora.Core/Storage/IExactGrantStore.cs) uses the shared initialized private store/read lease. The [SQLite implementation](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ExactGrants.cs) updates only the exact unchanged active record under the same committed-intent lease and transaction used by consume/lifecycle. It increments revision, retains safe revoked provenance and preserves unrelated records and all independent Perpetual records.

One atomic authority envelope retains the correlated typed **RequestedAudit** and terminal **Audit**, with the same host request/task/session, approval and W3C lineage. This optional content-free pair is omitted for historical envelopes, preserving their exact bytes/digests; tables/schema and legacy preferences are unchanged. Committed-authority inspection carries the pair in typed provenance; diagnostic sinks are not fallback authority. Cancellation before commit rolls back both state/audit, while uncertain commit/readback is explicit recovery.

The native presenter invalidates immutable preview/confirmation on selection, refresh, close, privacy or control-generation changes and rejects late output. Current applicability/work status is unknown without evidence. This management path neither dispatches nor physically cancels/rolls back effects; general approval creation, source/resource review, generic voice targeting and immediate pre-effect dispatch qualification remain gated.

Questions, answers and drafts use existing host session/request/task/question
IDs and a positive revision. Every accepted draft edit advances that revision;
submission of an earlier draft conflicts instead of overwriting newer input.
The service accepts explicitly addressed UI or activated-voice replies against
the same key. It does not implement generic spoken-reply focus or a speech/UI
parser or generic voice focus. Trusted local native input and exact-record
review are composed for the bounded version query; general channel acquisition,
voice targeting and native/speech acceptance remain integration gates.

Clarification submission never creates a grant, including when text, purpose,
source labels or option labels claim approval. Only the authorization service
can bind a question to the transaction's current host operation and accept the
exact scope decision. Nothing calls an action handler or dispatches an effect.
Expired/closed questions and changed question/proposal/session generations
reject late replies; explicit cancellation never approves anything.

The [atomic seam](../src/Kora.Core/Storage/IHostInteractionStore.cs) requires
committed matching intent, Active durable work-session identity, live host
activity, authoritative current policy/operation snapshots, and atomic typed
audit plus question/grant commits. A nonterminal task's root intent may omit
invocation ID; exact proposals/questions carry their own host invocation while
preserving root request/session/task/origin. A supplied intent invocation must
match, and terminal/cancelled task records cannot admit new decisions.
Portable tests retain the serialized adapter; Windows tests additionally
exercise the existing services with actual private SQLite transactions,
reopen, owned-child interruption and races. Done/authority removal/resume
must advance the session authorization generation; restart of an Active
persisted session preserves it. Pending questions and Once/Session grants
cannot regain eligibility after resume. Perpetual records are independent
and have no expiry/retention/eviction field.

The [durable slice handoff](Archive/Implementation_Roadmap_2026-10-11.md#r04r05-durable-interaction-and-minimal-session-authority---2026-10-06)
defines schema/lease/audit ownership. The native presenter adds trusted
local-UI review/input over those services without schema or recovery changes.
Immediate pre-effect dispatch revalidation, complete source/resource review
and general authority composition are still required. This slice does not
alter ordinary bootstrap dispatch, microphone capture, direct lock, power
operations or execution.

### Durable Authority and Typed Presenter Handoff

`InteractionStorageV1/interaction.db` is a separate private, standard-SQLite
authority partition. Its single transaction commits changed questions/grants,
session generation or host observations and typed, hash-sequenced audit plus
the audit head. Audit payloads contain host/W3C identities, intent/session
revisions, decision references and state digests, not question/answer content.
The task partition lease is held while committed matching nonterminal intent
is read and until the interaction COMMIT completes. Cancellation/terminal
task writes use that same lease. There is no cross-database write or diagnostic
sink success fallback. The independent evidence/file sinks are not a source
of grant authority.

The host explicitly creates the durable session, then publishes a fresh
trusted policy/exact-operation snapshot with an optimistic observation revision.
Content observations revoke affected grants and close affected pending
approvals in that same commit, before the changed snapshot is exposed.
Snapshots from a previous adapter lifetime are not eligible until freshly
host-resolved and re-admitted. Active session generation survives restart;
Done/resume each advance it and never revive old scoped authority. Authority
removal advances generation and leaves a non-reusable session tombstone.
Active perpetual records have no session foreign key, expiry or retention/eviction;
their approved-proposal deadline is provenance, not a grant lifetime.
Removing an exact permission revokes it immediately. Its revoked record can remain after conversation deletion.
Only [bounded audit maintenance](Architecture.md#bounded-authoritative-audit-prefix-retention) may remove that record
after all related sessions are fully purged and the complete linked audit evidence can expire together.
The order of deletion and revocation never bypasses a surviving session, redacted history link or audit hold.

Native observations are independently keyed by original request and exact invocation; the root question has no invocation.
Each key retains its own optimistic revision, complete host identity and live-policy baseline. A later effect cannot replace root-question authority or another invocation's admission
([storage](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.cs#L1106), [mixed-operation regressions](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteHostInteractionStoreTests.cs#L17)).

The atomic schema 19-to-20 migration preserves original observation payload and audit bytes while deriving the invocation key.
It fully validates authority before and after transformation; COMMIT invalidates the in-memory watermark, and interruption rolls back the schema and rows
([migration](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Observations.cs#L7), [validation](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.AuthorityWatermark.cs#L19), [regressions](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteHostInteractionStoreTests.cs#L109)).

This storage foundation does not add tools to Submit, enable a provider or broaden permissions. Fresh native policy, exact operation grants and original request/session/task/channel checks remain mandatory; clarification answers confer no effect authority
([admission](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.cs#L342), [transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.cs#L401)).

The separate version-2 metadata input descriptor accepts `{}` for the current conversation, or exactly one canonical `id` or complete NFC `name`.
Selectors are lower-trust proposals, not source permission or cross-session authority. The legacy version-1 descriptor remains ID-only; ordinary Submit captures the new descriptor only when its native permission presenter is composed
([selector](../src/Kora.Core/Tools/SessionMetadataSubject.cs), [descriptors](../src/Kora.Core/Tools/SessionMetadataTool.cs)).

The complete selector budget includes 120 supplementary scalars encoded as JSON surrogate escapes plus object framing.
Oversized, mixed, duplicated or malformed selectors are denied rather than substituted with the current conversation
([input policy](../src/Kora.Core/Tools/CapabilityInputPolicy.cs), [boundary tests](../tests/Kora.Core.UnitTests/Tools/SessionMetadataTests.cs#L154)).

Version-3 conversation constraints can freeze an ordered finite subset of the existing conversation tools, the page descriptor, the separate metadata descriptor and the finite `mcp.use` facade.
They require compact context version 3 and its complete descriptor digest; substituting version 2, a legacy full-descriptor envelope, another mode or a different subset is rejected.
The metadata increment initially added only metadata; the complete page and MCP routes below extend that same captured catalogue without enabling a provider
([constraints](../src/Kora.Core/Dependencies/ModelTurnConstraints.cs), [context validation](../src/Kora.Core/Dependencies/ModelToolProtocol.Context.cs), [regressions](../tests/Kora.Core.UnitTests/Dependencies/ModelToolProtocolTests.CapabilitySelection.cs)).

When supplied a captured version-3 context, assistant parsing uses that context's metadata descriptor; an omitted metadata tool cannot acquire selectors through the legacy catalogue.
Ollama raw/SDK projections, Claude SDK projection and shared callback revalidation carry the captured context. Parsing without it preserves the legacy ID-only descriptor
([parser](../src/Kora.Core/Dependencies/ModelToolProtocol.Messages.cs#L9), [protocol regressions](../tests/Kora.Core.UnitTests/Dependencies/ModelToolProtocolTests.ResourceContext.cs), [native Ollama regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/WindowsOllamaToolTransportTests.Resources.cs), [native Claude regressions](../tests/Kora.Windows.IntegrationTests/Dependencies/ClaudeMessagesRuntimeTests.Resources.cs)).
This parsing support does not resolve a subject, grant permission or admit a fresh result; a host callback denial ends the turn without an answer or another provider exchange
([callback regression](../tests/Kora.Application.UnitTests/Dependencies/AgentFrameworkExecutionTests.cs#L97)).

An exact successful answer may retain bounded, content-free page/metadata/MCP derivation references, independently of the older local submitted-context contract.
Such an ASSISTANT answer is excluded from later automatic hosted history; its original USER text remains eligible under the unchanged history rules. Null lineage preserves legacy conversation JSON
([lineage](../src/Kora.Core/Conversation/ConversationResourceLineage.cs), [history selection](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs#L59), [regressions](../tests/Kora.Core.UnitTests/Conversation/ConversationResourceLineageTests.cs)).

Lineage binds the owning execution and commits atomically with its answer, with exact completion readback. It carries no raw resource body and confers no permission, fresh read or reusable source authority.
Lineage alone does not grant resource permission
([completion](../src/Kora.Application/Hosting/SessionConversationService.Execution.cs#L156), [storage](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationExecution.cs#L56), [storage regressions](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteConversationTests.Execution.cs#L23)).

### Governed metadata through ordinary Submit

The Settings-selected admitted Ollama or Claude turn may propose one `sessions.get`. The current conversation is the default; another canonical identifier or complete NFC name must occur in the unchanged original USER input. Host metadata-only resolution must find one exact subject before permission; history, clarification and model text cannot provide source authority
([operation owner](../src/Kora.Application/Tools/ConversationMetadataTool.cs), [routing](../src/Kora.Application/Hosting/SessionConversationService.Resources.cs)).

The immutable permission card binds that subject, selected provider/profile and fresh-result-use scope before observing or freezing any work. Review all and Model review reuse shared grant/reviewer rules; Approve all remains audited and grant-free. The independently keyed invocation commits one dispatch and revalidates permission, exact subject and frozen source through continuation and final completion
([review](../src/Kora.Application/Tools/ConversationMetadataReview.cs), [authorization](../src/Kora.Application/Interaction/SessionPermission/HostAuthorizationService.SessionPermission.cs), [native composition](../src/Kora/NativeQuestionHost.Conversation.cs)).

Audited permission checks may advance the global authority ledger without changing this subject's observed work. Only this fresh route supplies independent live authority validation around snapshot comparison; all metadata, work records/revisions, availability and omissions remain exact. Legacy dedicated reviews retain their previous ledger-head comparison
([snapshot owner](../src/Kora.Application/Tools/SessionMetadataInvocation.cs), [authority and mutation regressions](../tests/Kora.Application.UnitTests/Tools/ModelTurnHostTests.ConversationMetadata.cs)).

In that legacy comparison the head is a drift counter, not an authority record. Only the caller's own next dispatch or terminal transition may advance it, and audit is never read for that decision: audit stays a historical record. The store hands back a typed commit for the exact receipt object it returned, only after that transaction commits and only once; copied, reconstructed, replayed or restart-lost receipts have none. The commit must name the caller request, generation and transition, take the next sequence, change only that message and task (plus its own attempt settlement at a settled terminal) and still be the current head. The frozen source is then revalidated; any mismatch, intervening change, privacy or access change or unknown result refuses disclosure. A voice reply-delivery record after the admitted terminal may advance the head once, only by the same store's post-commit proof for the exact terminal message object it wrote, naming that request's first presentation state and nothing else. A failed write consumes any proof without advancing, and the final strict readback still follows every write
([commit contract](../src/Kora.Core/Conversation/ConversationAuthorityCommit.cs), [issuer](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationExecution.cs), [regressions](../tests/Kora.Application.UnitTests/Tools/ModelTurnHostTests.SessionMetadata.cs)).

Fresh results carry host-only execution/invocation/result-byte binding, not reusable permission or provider-visible authority fields. Raw metadata is not retained as a legacy LocalOnly observation; the retained derived answer carries lineage and is omitted from later automatic hosted ASSISTANT history
([binding](../src/Kora.Core/Tools/ConversationResourceResultUse.cs), [host callback](../src/Kora.Application/Dependencies/ModelTurnHost.cs), [history](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs)).

The separate metadata-submit controls are removed from management and interaction views. Typed and ActivatedVoice ordinary submissions share the native permission route; the explicit legacy metadata command remains local-only. Copilot metadata tools are [admitted by D10](Decision_Register.md#governed-copilot-conversation-tools---2026-12-03-d10), but not yet available: native transport is not implemented and E evidence remains required. Missing metadata presentation omits the new tool. Existing context/physical-send bounds and provider qualification remain unchanged
([native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SessionMetadata.cs), [selected-provider regressions](../tests/Kora.Application.UnitTests/Tools/ModelTurnHostTests.ConversationMetadata.cs), [hosted routing](../src/Kora.Application/Hosting/SessionConversationService.HostedHistory.cs)).

### Governed web pages through ordinary Submit

Ordinary Settings-selected Ollama/Claude Submit may propose one exact public HTTP(S) page through the captured version-3 catalogue. Its independent invocation reuses the existing page permission and retrieval owners, binding the address plus selected provider/profile and current-turn fresh-result use before DNS. Missing presentation omits the capability. Copilot page tools are [admitted by D10](Decision_Register.md#governed-copilot-conversation-tools---2026-12-03-d10), but remain unavailable pending native transport implementation and E evidence
([routing](../src/Kora.Application/Hosting/SessionConversationService.Resources.cs), [operation](../src/Kora.Application/Network/ConversationWebPageTool.cs), [immutable review](../src/Kora.Application/Network/ConversationWebPageReview.cs)).

Review all and Model review preserve exact-page grant/approval rules; Approve all remains automatic, audited and grant-free. Permission, original turn/provider authority and exact destination are revalidated across network work and result disclosure. Other-address redirects, private/mixed DNS, stale authority and repeated invocation refuse; permission waits pause existing clocks without increasing complete input/output budgets
([permission](../src/Kora.Application/Interaction/HostAuthorizationService.cs), [retrieval](../src/Kora.Application/Network/LocalWebPageInvocation.cs), [source validation](../src/Kora.Application/Dependencies/ModelTurnHost.WebPage.cs)).

Fresh results are execution/invocation/complete-byte bound and may enter only the original selected-provider turn. Old LocalOnly results remain ineligible. Page and metadata permissions remain independently keyed; retained derived answers accumulate resource lineage, not raw reusable observations, and are omitted from later automatic hosted ASSISTANT history. Separate page-submit controls are removed from management/compact surfaces while explicit legacy APIs/commands keep their original local-only behavior
([result binding](../src/Kora.Core/Tools/ConversationResourceResultUse.cs), [host](../src/Kora.Application/Dependencies/ModelTurnHost.cs), [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.WebPage.cs)).

### Governed MCP through ordinary Submit

Ordinary Settings-selected admitted Ollama/Claude Submit may propose one `mcp.use` operation with exact kind, identity and JSON-object arguments. The four kinds are tool, resource, template and prompt; the facade is not an unrestricted server catalogue. The native source owner reuses a current explicit server/account selection or requires an original-user chooser before any server call. Missing native presenters omit the facade. Copilot MCP tools are [admitted by D10](Decision_Register.md#governed-copilot-conversation-tools---2026-12-03-d10), but remain unavailable pending native transport implementation and E evidence
([operation](../src/Kora.Application/Mcp/ConversationMcpTool.cs), [source chooser](../src/Kora/ConversationMcpPresenter.cs), [captured schema and policy](../src/Kora.Core/Mcp/ConversationMcpTool.cs)).

The existing MCP invocation owner retains trust, exact source/account/schema, capability selection, connection, process, grant, cancellation and revalidation checks. Exact selected-provider reviews bind independent invocations under the original intent. Review all and Model review retain their rules; Approve all uses typed automatic audit. Reusable grants bind the exact provider/profile/operation, not a volatile execution identifier; fresh result use remains independently execution-bound
([invocation](../src/Kora.Application/Mcp/McpInvocation.cs), [review binding](../src/Kora.Application/Mcp/McpReview.cs), [permission regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.ConversationMcp.cs)).

Fresh complete bounded text and optional inert structured tool content may enter only the original admitted provider turn after result-use consent. Prompt roles never become conversation roles; compatible guidance remains untrusted data for the unchanged task. The host-only sidecar binds the exact operation, execution, invocation and complete result bytes, including history replay. The existing two-source lineage limit and all physical budgets remain unchanged; oversized or unsupported complete results fail closed
([closed result validation](../src/Kora.Core/Mcp/ConversationMcpTool.cs), [sidecar](../src/Kora.Core/Tools/ConversationResourceResultUse.cs), [protocol regressions](../tests/Kora.Core.UnitTests/Dependencies/ModelToolProtocolTests.ConversationMcp.cs)).

Only the original request and genuine answer or truthful terminal are retained; derived answers carry lineage and are excluded from later automatic hosted ASSISTANT history. Raw results remain volatile. The four MCP-only submit controls are removed; direct Invoke/Read/Preview and explicit legacy local-only commands remain. This is implementation, not qualification of a missing account, read-only mapping, process or model
([history](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs), [native feature regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ConversationMcp.cs), [legacy owner](../src/Kora.Application/Hosting/SessionConversationService.Mcp.cs)).

`ReadQuestionsAsync(sessionId)` returns passive `HostQuestionRecord` history:
immutable host key/revision, typed spec/options, bounded draft/answer, channel,
generation, status and optional exact proposal. It neither refreshes activity
nor authorizes a reply. A future presenter must pass the returned exact key
to the existing services under a live matching host request, reacquire trusted
input and handle Conflict/Expired/Denied. Rendered labels, detail artifacts,
viewer navigation, provider IDs and trace headers cannot create authority.
No R14 chrome changes or generic foreground voice parser are required by
this handoff. Native immutable review/readback remains a later R05 gate.

The removal operation here removes authority rows, not every recoverable
content copy; PERSIST journals/free pages and future backups still require
the full R12 inventory/deletion contract. No inactivity clock, history/search
UI, queue scheduler, automatic purge, arbitrary dispatcher or legacy-grant
migration is delivered. Audit due dates are recorded, but pruning/anchors
and protection against coherent whole-store replacement remain D-008/R04
work; a local hash chain is not same-user/admin tamper prevention.

## Interaction Principle

### Local read-only conversational clarification - 2026-10-26

The approved outcome is governed model/tool conversation with equivalent native and admitted activated-voice replies, not a new diagnostic utility.
An ambiguous observation request now uses ordinary Settings-routed **Submit** on every conversation surface.
The model may observe, ask one bounded question, consume the exact accepted answer, observe again and retain its genuine ASSISTANT answer
([ordinary binding](../src/Kora.Application/Hosting/SessionConversationService.cs),
[native regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.IndependentQuestions.cs)).
The two dedicated clarification buttons and their handlers are removed; real legacy API consumers remain
([legacy owner](../src/Kora/SessionsViewModel.QuestionContinuation.cs)).

The host owns original request/origin, unique task/session/generation, question identity/revision, exact schema and selection bounds, input channels, expiry and live source/privacy/permission checks. Existing native Submit/draft/cancel and exact activated-voice/readback controls remain authoritative; selecting another conversation cannot retarget this wait. No automatic microphone opening or relaxation of OS/provider authentication is added ([question continuation](../src/Kora.Application/Hosting/ConversationQuestionContinuation.cs), [native owner](../src/Kora/NativeQuestionHost.Conversation.cs)).

Once that original task requests its question, Sessions and compact release their
submission-only UI hold. The original request's unchanged input clears only after
the canonical task has been retained and dispatched. Switching conversations and
editing independent unsent input do not withdraw or retarget that live question.
Review, Save draft, Submit and Cancel remain on the same native question and
original task; only a genuine admitted completion is retained in its conversation.
Late completion never clears another or newer composer. Returning and explicitly
reading the original conversation reveals its retained ASSISTANT or truthful HOST
outcome ([native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.IndependentQuestions.cs)).
The same presentation lifetime applies to explicit Claude clarification; each
physical-send consent remains separate. Private/control/source loss, cancellation,
expiry and actual resource joins remain authoritative. No question is reopened,
recreated or admitted after a terminal task.

The original delivery was restricted to local Ollama and the original six read-only capabilities; its legacy operations retain that scope.
Current ordinary Ollama/Claude admission uses the shared enabled-tool catalogue and one isolated `ask_user`; ordinary Copilot remains tool-free
([protocol](../src/Kora.Core/Dependencies/ModelToolProtocol.Questions.cs), [routing](../src/Kora.Application/Hosting/SessionConversationService.cs)).
Single-question inputs use `prompt`, `options`, `minimum` and `maximum`: zero options with bounds 1..1 requests bounded text;
two-to-four labels with bounds 1..1 requests radio buttons; other valid bounds request checkboxes. Text remains bounded to 500 characters.
The same native/voice validation applies; replies are correlated lower-trust tool results, never fresh instructions.
Repeated or mixed clarification calls remain refused ([native admission](../src/Kora.Windows/Dependencies/OllamaToolWire.cs)).

The accepted reply stays typed lower-trust user data. It is not approval, grant, source/context permission, final hosted-send consent or tool-input authority. Existing question/decision retention and content-free audit remain separate from USER, HOST and final ASSISTANT retention; no conversation schema or profile format changes. Unqualified/default profiles remain unavailable ([answer message](../src/Kora.Core/Dependencies/ModelQuestionAnswerMessage.cs), [canonical retained execution](../src/Kora.Application/Hosting/SessionConversationService.Execution.cs)).

### Explicit hosted conversational clarification - 2026-10-29

The [approved bounded Claude-only operation](Decision_Register.md#bounded-explicit-claude-clarification---2026-10-29) is separate from the local paths above. Its session button was removed by the [single-Submit decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27); the service operation remains for folding clarification into that Submit as a tool.
The host captures `HostedClarification`, an empty observation catalogue and no source evidence, not an ordinary tool-free request ([submission](../src/Kora.Application/Hosting/SessionConversationService.Claude.cs)).

Only that explicit Claude mode may advertise `ask_user`. The model can return a final answer immediately or ask one isolated bounded text, single-choice or multiple-choice question ([provider guard](../src/Kora.Core/Dependencies/ModelToolProtocol.Questions.cs)).
The existing session-owned question window and eligible exact activated-voice reply share canonical schema/draft/submit/cancel validation. The [existing continuation owner](../src/Kora.Application/Hosting/ConversationQuestionContinuation.cs) rechecks original task/session/generation, question/revision/spec, channel, canonical stored answer, expiry and live authority.

Answering does not transmit or approve anything. The unchanged original request, exact question and canonical answer enter a new Count Tokens body and then Messages body ([native transport](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Tools.cs)).
**Each** physical POST is admitted automatically against current exact authority and audited; there is no byte-review window ([admission owner](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs)).

The original USER and genuine final ASSISTANT answer retain the existing lineage; question/answer retention and content-free audit stay separate ([host regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.HostedClarification.cs)).
Reviews, reply and transport share the existing two-minute hosted deadline and cumulative 32768-byte input/4096-byte output bounds ([bounded loop](../src/Kora.Application/Dependencies/BoundedModelTurnAdapter.cs)).
Repeated/mixed questions, arbitrary tools, source access, cross-session replies, stale/canceled/expired answers and revoked authority fail closed; actual resources remain owned until joined ([physical regressions](../tests/Kora.Windows.IntegrationTests/HostedClaudeSessionRequestTests.Questions.cs)).

This does not change ordinary local/hosted text, observations or streaming. Copilot/Codex questions remain unsupported ([provider guard](../src/Kora.Core/Dependencies/ModelToolProtocol.Questions.cs)).
No provider/account approval, profile activation, automatic microphone opening, retry or production enablement is introduced; Claude still requires its own native sign-in ([availability](Runtime_Provider_Feasibility.md#native-claude-messages-profile---2026-10-24)).

### Deliberate conversation-notice question response

In already-open Sessions, select and Review an admitted current-run ordinary conversation
QUESTION notice, inspect its exact session/task/question and expiry, then choose
**Answer exact question**. This focuses only the original still-present canonical question.
Bounded text, single-choice and multiple-choice clarifications keep their original
host-owned schema and selection bounds; notice metadata neither reconstructs nor changes them.
Native or eligible question-voice Submit and Cancel retain their existing purpose and
validation; opening neither answers nor grants approval, listening or egress
([response owner](../src/Kora/ConversationNotices/SessionsViewModel.ConversationNotices.cs)).

The original wait and resource join remain owned by the existing conversation presenter;
only the actual stored canonical answer can resume the same original task. Changed,
expired, closed, foreign, retired, Done or revoked sources and intervening notice-ledger
changes refuse without choosing another target. Other question/editor/dictation/decision
owners retain precedence. No notice can migrate an approval, skill input or source-consent
purpose into ordinary clarification; Claude's per-POST reviews above remain mandatory
([exact binding](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.QuestionFocus.cs),
[end-to-end evidence](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NoticeResponse.cs)).

Every supported Kora workflow has equivalent verbal and mouse/keyboard-accessible operations.
Users can interact entirely by voice, entirely through UI, or change channels at any step without restarting the workflow.
Voice-first means convenient hands-free operation, not reduced UI capability or compulsory speech.
Input and output choices are independent: typing does not require speech output; visual-only output does not mute input.

Questions, answers, summaries, detail navigation, approvals, session management, and settings all use the same host services and validation.
No UI action requires a spoken acknowledgment, and no ordinary Kora approval requires a click merely because it is high risk.
The physical limits of a closed/unavailable microphone and mandatory OS/provider authentication, credential entry, and secure-desktop prompts remain explicit exceptions.
The [in-call settings origin gate](Call_Aware_Speech.md#in-call-settings-origin-gate) is also explicit: during protected calls, voice-initiated voice-setting and in-call-option changes are rejected and require a new UI request; operation approvals, read-only inspection, and deterministic safety controls follow their independent policy.
Bounded manual call controls now enforce that original origin and observed call
revision immediately before mutation, together with live desktop ownership/
privacy. A later local confirmation cannot relabel voice lineage, and denied or
stale changes are not queued for clearance. Legacy action-name grants are ignored
during protected calls without acquiring R05 exact authority; pending approvals
and undispatched reuse are invalidated on call revision changes. New protection
downgrades remain unavailable until the shared complete exact-review path can
support them safely.
Kora neither bypasses these requirements nor dictates credentials into a model.

## Conversational Voice Turns

### Explicit original request to the foreground conversation

The approved voice/UI-equivalent conversation operation accepts `ask this conversation <original body>` with the current assistant-name activation for voice. The native [presentation owner](../src/Kora/SessionsPresentationOwner.Foreground.cs) publishes one irreversible snapshot of its unique visible, foreground, eligible Active presenter. Selection alone, names, input/model IDs and cached targets cannot provide that snapshot.

The [host input route](../src/Kora.Application/ViewModels/MainViewModel.cs) captures that snapshot before queued voice dispatch. The [request service](../src/Kora.Application/Hosting/SessionRequestCommandService.cs) freezes the complete body and target for a 60-second one-use review and revalidates original input, exact session/generation/metadata and private control at confirmation and canonical submission fences.

Native **Confirm original request once** and separate `session request confirm` consume the same review without cleansing voice origin ([native decision binding](../src/Kora.Application/ViewModels/MainViewModel.ForegroundRequests.cs)).

This route requests only a local original answer through [SessionConversationService](../src/Kora.Application/Hosting/SessionConversationService.cs), not ordinary scoped-instruction preparation or relatedness routing. It authorizes no prior history, memory or instruction sources. It preserves per-session unsent input, existing unsolicited/new-request behavior and mandatory authentication/hosted physical-send exceptions. Missing local readiness remains a truthful HOST outcome without hosted fallback.

The [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ForegroundRequests.cs) traverse parsing, foreground binding, accessible exact preview, separate confirmation, actual deterministic ModelTurnHost execution and private SQLite answer retention. [Portable regressions](../tests/Kora.Application.UnitTests/Hosting/NewRequestComposerTests.ForegroundRequests.cs) cover missing/stale snapshots, expiry, cancellation and replay denial. These are implementation evidence, not production model, microphone or installed-native qualification.

### Delivered explicit exact-session request commands

Typed input and current-name activated voice can deliberately address one exact Active session using the [strict reserved request grammar](../src/Kora.Core/Commands/SessionCommand.Request.cs). This does not add selected-window, session-title, relatedness, pending-question or approval routing.

```text
session request review <session-id> <generation> <metadata-revision> -- <original body>
session request review <session-id> <generation> <metadata-revision> copilot -- <original body>
session request confirm <session-id> <review-id>
session request cancel <session-id> <review-id>
```

For voice, prefix each command with the current assistant name, for example `Kora, session request review ...`. The body starts immediately after the single separator space in ` -- `; every subsequent character, including case, leading/trailing spaces, tabs and line endings, is original content. [ConversationText](../src/Kora.Core/Conversation/ConversationText.cs) supplies the existing independent bounds and reject-only credential rules.

The [application command workflow](../src/Kora.Application/Hosting/SessionRequestCommandService.cs) returns the exact frozen body, target, provider (`Default` or `Copilot`), original channel, host-issued review ID and 60-second expiry for explicit review. Confirmation consumes that review before asynchronous work. It revalidates original source admission, private ownership/control revision, exact session/generation/metadata and expiry before retention, at its commit fence and before model admission.

A local confirmation of an ActivatedVoice review still submits ActivatedVoice; confirmation cannot cleanse origin or reopen stale admission. Call/privacy/voice recovery, name changes and host closure retire pending review authority through the [host entry points](../src/Kora.Application/ViewModels/MainViewModel.Sessions.cs). Invalid reserved commands are rejected before the question/model fallback; current questions and approvals remain separate decisions.

Ordinary command confirmation and native Sessions/compact Submit call [SessionConversationService.SubmitAsync](../src/Kora.Application/Hosting/SessionConversationService.cs), not parallel adapters. That Submit uses the Settings-selected provider and its bounded conversation context ([route](../src/Kora.Application/Hosting/SessionConversationService.SessionInstructions.cs)).
Explicit `copilot` confirmation uses the [reviewed Copilot entry](../src/Kora.Application/Hosting/SessionConversationService.CopilotRequests.cs) into that same private submission/execution core, preserving original channel and causal links. Neither a local failure nor body text can select hosted execution.

The complete original-body envelope is bounded before retention. Copilot requires current exact session provider-profile/account authorization and the existing host admission. Each physical send is admitted automatically against that current authority and audited, without a byte-review window ([admission owner](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs)). Missing, changed, expired or cancelled authorization cannot produce a send, invented answer, fallback or automatic retry. A genuine bounded answer is retained on the original USER request; denial/unavailability retains a truthful HOST/task outcome without an assistant answer. Exact running cancellation retains ownership through the existing resource join.

The [portable Copilot tool bridge](../src/Kora.Application/Dependencies/CopilotModelTurnAdapter.cs) consumes only exact versioned hosted-history conversation contexts through [ICopilotToolTurnRuntime](../src/Kora.Core/Dependencies/ICopilotToolTurnRuntime.cs).
It reuses the bounded host loop, exact clarification answer, per-send admission and joined disposal; absent native support is unavailable without legacy fallback. The [provisional Copilot cumulative budget](../src/Kora.Core/Dependencies/ModelToolProtocol.InputBudget.cs) does not enable that transport.

Settings-routed Copilot and exact-provider retry routing implement [D10 phases one and two](Decision_Register.md#governed-copilot-conversation-tools---2026-12-03-d10): read-only observations, native Settings navigation, screen/inventory tools and one `ask_user`, buffered through the [native bridge](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.Tools.cs).
Under [D13](Decision_Register.md#signed-in-copilot-conversation-tool-admission---2026-12-05-d13), the [composed admission source](../src/Kora/ProviderProfileComposition.cs) admits only the exact current signed-in Copilot profile for the Active session in every build.
Its [cached read](../src/Kora.Application/Dependencies/SignedInCopilotConversationToolAdmission.cs) never reads saved credentials, signs in, refreshes, sends provider requests or enables profiles; unsigned, expired, held, foreign and ambiguous profiles are not admitted.
[Routing](../src/Kora.Application/Hosting/SessionConversationService.HostedHistory.cs) revalidates it before sends and final retention; changed authority denies the turn, without tool-free fallback mid-turn.
Retries preserve their original body and omit history. Admitted tool turns are buffered; separate tool-free routes keep streaming.
Behind that same admission, [version-3 resource constraints](../src/Kora.Application/Hosting/SessionConversationService.Resources.cs) add web-page, session-metadata and governed MCP tools only when their existing permission presenters are available.
The [captured policy](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs) matches the advertised resources. [Page](../src/Kora.Application/Dependencies/ModelTurnHost.WebPage.cs), [metadata](../src/Kora.Application/Dependencies/ModelTurnHost.SessionMetadata.cs) and [MCP](../src/Kora.Application/Dependencies/ModelTurnHost.Mcp.cs) bindings reuse their governed permission, grant, audit, revalidation and answer-lineage owners for Copilot.
Each physical model round retains separate [automatic transmission admission](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs) and [cumulative charging](../src/Kora.Core/Dependencies/ModelToolProtocol.InputBudget.cs). MCP retains exact server/account selection, connection and operation approval, and separate selected-provider result-use consent through its [existing review binding](../src/Kora.Application/Mcp/McpReview.cs).
The [tool-turn lease](../src/Kora.Windows/Dependencies/CopilotSdkTurnRuntime.Tools.cs) offers capture only when the resolved model reports compatible vision limits. The host's [vision gate](../src/Kora.Application/Dependencies/ModelTurnHost.cs) refuses non-vision capture before permission, capture or retention; non-image inventory retains its independent permission workflow.
Canonical screenshots return through the [existing final-send image admission](../src/Kora.Windows/Dependencies/CopilotFinalRequestHandler.cs). The [wire projection](../src/Kora.Windows/Dependencies/CopilotToolTransport.cs) requires exact result text and ordered image data URLs; missing, altered or additional images deny the physical send. Only exact base64 payloads are outside the cumulative text budget.
Deterministic [routing regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.CopilotRouting.cs), [resource regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.CopilotResourceTools.cs) and [bridge regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.CopilotTools.cs) do not establish pinned-runtime tool-loop control, denied-tool zero side effects or measured first-round enablement evidence.

The [reviewed exact-session Copilot command](../src/Kora.Application/Hosting/SessionConversationService.CopilotRequests.cs) explicitly constructs `None`, rather than inheriting the local conversation tool catalogue. Its existing confirmation, original channel and automatic audited physical sends remain separate from tool-bridge enablement.

The [SQLite writer](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Conversation.cs) and [audit readback validator](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.cs) preserve ActivatedVoice on request/task/audit records; draft writes remain native-only. Request IDs and deferred activity links carry correlation without body text in logs, tags or baggage. Model/provider submission remains unavailable because the [registered read-only descriptors](../src/Kora.Core/Tools/ReadOnlyCapabilityCatalog.cs) grant no original-user submission authority.

[Grammar cases](../tests/Kora.Core.UnitTests/Commands/SessionRequestCommandTests.cs), [source/one-shot cases](../tests/Kora.Application.UnitTests/Hosting/NewRequestComposerTests.SessionRequests.cs), [host routing cases](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.SessionRequests.cs) and [private-store restart/audit cases](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteConversationTests.VoiceRequests.cs) exercise this bounded I implementation. No runtime/provider/wake/hardware/acoustic/containment or installed-accessibility enablement/qualification is claimed.

The [hosted request regressions](../tests/Kora.Windows.IntegrationTests/HostedSessionRequestTests.cs) compose the session conversation services with a deterministic runtime seam for separate disclosure, original-request answer retention, denial and joined cancellation. See the [embedded hosted request guide](../docs/hosted-requests.md) for the user interaction. Existing [Copilot runtime readiness](Runtime_Provider_Feasibility.md#maintained-copilot-sdk-boundary---2026-10-23) remains independently required; these changes do not enable or qualify a deployment, account or voice recognizer.

### Delivered bounded native-question increment

The current implementation provides **Answer by voice** for the authoritative
host's exact live foreground native question, plus the deliberately selected
**Hear question, then answer by voice** action. The latter opens one reply only
after successful playback of that same question. Existing consent, listening hold,
unlocked interactive Windows session, ownership/private-control revision,
exact device/readiness, local recognizer and call-policy gates remain required;
unknown state denies capture.

For the already-admitted host clarification/local-version and model clarification
questions, playback includes the canonical ordered choice labels and single- or
multiple-selection bounds, not only the prompt. For example, the native
local-version question reads **Option 1: Show local version. Choose one option.**
before opening its reply; saying **Show local version** then completes that
original question. Explicit playback and opt-in conversational playback use the
same reviewed record, never caller-supplied replacement labels. Other question
purposes retain their existing readback; form-field entry and exact approvals
are unchanged. Text questions do not acquire a choice list.
The original native local-version wait accepts its existing native or activated-
voice answer channel through dispatch, without relabelling the original LocalUi
request. Both the continuation and the SQLite transaction revalidate that same
ordinary answer; stale/private/session/source failures still prevent dispatch.
This adds no spoken approval, authentication, consent or protected-call exception.

One application-wide turn binds the original question key/revision,
session/generation and unique visible presenter. Its accessible countdown allows
15 seconds to start speech without extending on silence. The existing local
single-utterance recognizer supplies one-second trailing silence and a 60-second
maximum utterance; no PTT button-release substitute is used. Cancel/timeout leave
the native question answerable. Target/foreground/session/control changes,
question edits/expiry/answer, privacy/ownership/call/device loss, failures and
closure synchronously retire admission and fence delayed callbacks. Capture
returns to closed/ordinary explicit PTT readiness, not Wake Listening.

Choice answers match the existing bare schema first, then may use one optional
validated current configured activation-name prefix, separated by whitespace or
a comma, before that same exact label/number/`option N` answer (for example,
`Nova Yes` or `Nova, option 2` when the configured name is Nova). Bare labels,
including ambiguous labels starting with the name, retain their existing meaning;
free-text answers are never stripped or normalized. The question-specific
admission captures the name, and name changes retire playback/capture/delayed
delivery through the same admission fence without retry or rearm.
There is no command, tool, composer or session-routing fallback; the existing
privacy-reducing Stop-listening route remains before schema parsing, even for
an assistant named Stop or a matching option label. Proposal/approval questions
are refused; approval readback specificity and grants are unchanged.
Host-refused replies show an explicit **Reply was not accepted** recovery status,
not ordinary turn completion; the acceptance callback is reserved for an Answered
receipt and the reply trace ends Failed. Recovery directs the user to review native
question status before retry, without retargeting or automatic replay ([reply delivery](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs),
[native recovery regression](../tests/Kora.Windows.IntegrationTests/NativeQuestionWindowContractTests.Voice.cs)).
No audio or raw-transcript archive, transcript/content logging, model/network
effects, wake integration or during-TTS capture is added. Accepted structured
answers retain the existing question persistence/audit policy. Maintained
deterministic production-path tests validate this implementation independently
of later hardware/acoustic/installed qualification.
Host-resolved traces preserve same-request presentation parentage and link
deferred reply/recovery causes; incoming correlation never selects the question
or session and carries no transcript content.

### Opt-in exact-playback conversational replies

The device-local **Conversational voice replies** preference starts Off ([shared preference](../src/Kora.Application/Configuration/ConversationalReplyConfigurationService.cs)).
Enabling it in **Settings > Speech & audio** permits the first foreground presentation of a new exact host clarification to speak that question and then open the same one-shot reply, without another click or activation name ([native routing](../src/Kora/NativeQuestionViewModel.cs)).

Only canonical host clarification/local-version questions and host-validated model clarifications qualify. Approvals, egress/consent questions and arbitrary source purposes do not. Successful completion of the exact playback is required before capture; a visual-only card never directly starts transcription ([reply admission](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).

The preference revision joins the existing exact question/session/presenter, microphone, ownership, privacy and call fences. Replacement, cancellation, timeout, failure, editing or foreground loss retires that attempt ([portable regressions](../tests/Kora.Application.UnitTests/Interaction/HostQuestionVoiceReplyServiceTests.Conversational.cs)).
Re-activation, preference changes and late callbacks cannot retry or rearm it; native answers and the two explicit voice actions remain available under their existing gates ([native regressions](../tests/Kora.Windows.IntegrationTests/NativeQuestionWindowContractTests.Conversational.cs)).

The existing 15-second start window and 60-second utterance limit, accessible status and **Cancel reply** apply ([voice lifecycle](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).
This saves only an audited On/Off preference, not audio or transcripts; an invalid/unconfirmed preference holds automatic replies unavailable ([preference storage](../src/Kora.Application/Configuration/LocalConversationalReplyPreferences.cs)).
It grants no microphone consent, ambient wake, provider readiness, approval or egress authority. Exact-profile installed/acoustic/hardware enablement and qualification remain separate ([delivery policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

### Broader target behavior

The activation name starts an unsolicited user turn; it is not required for
every statement in an already established exchange. When Kora asks a
host-owned question and that question becomes the unique foreground voice
target, Kora may open one bounded **conversational reply turn**. During that
turn, an answer matching the question schema is accepted without the assistant
name or push-to-talk. For example:

> Kora: "This is a large response. Would you like me to show you the details?"
>
> User: "Yes."

`Yes`, `No`, `Not now`, an option name/number, a bounded field value, or a
permitted custom answer is interpreted only against the exact foreground
question/revision. It is not treated as a new general request. The activation
name remains optional inside the reply turn, so "Kora, yes" also works. Speech
that does not satisfy the question schema cannot silently become a command,
tool request, approval, session switch, or answer to another prompt; Kora
reports the mismatch or asks a new clarification turn.

The default prefix-free speech-start window is 15 seconds after Kora finishes
speaking the question. Show an accessible visible listening state/countdown and
use a short non-speech cue when output policy permits. Once speech begins, use
the normal trailing-silence and maximum-utterance bounds. On accepted answer,
explicit cancel, mute, timeout, target change, lock, call-policy loss, device
loss, or question expiry, close the turn, invalidate its audio/transcript
generation, clear buffered audio, and return to Wake Listening when eligible.
Timeout ends only prefix-free eligibility; the unanswered native question
remains available, and the user can later say "Kora, yes to showing the
details" or answer through UI.

Open a conversational reply turn only when all microphone consent, ownership,
unlocked-session, device, local-recognizer, playback-rejection, privacy, and
call gates pass, conversational replies are enabled, Kora actually presented
the exact question, and no higher-priority voice target exists. A visually
displayed but unspoken background question does not silently open transcription.
An explicit native **Answer by voice** action may present/revalidate that exact
question and then open the same bounded turn. During TTS, accept prefix-free
barge-in only after verified self-playback rejection can distinguish the user;
otherwise begin after playback completes.

Only one conversational reply turn exists application-wide. New foreground
questions, session changes, duplicate card hosts, and delayed callbacks cannot
retarget an open microphone generation. Background questions remain UI
answerable but cannot listen. If two possible targets exist, close prefix-free
capture and require an explicitly addressed activation or UI selection.
Generated prose, HTML, Markdown, tools, and skills cannot open a reply turn;
only the host question service can.

Question policy still controls what words are sufficient. Ordinary yes/no
questions such as opening details accept `Yes` or `No`. A high-risk approval
that requires the action and target to be spoken does not become approvable by
generic `Yes` merely because Kora opened a conversational turn. Prefix-free
speech changes input routing, not authorization, confirmation specificity,
speaker confidence, or grant policy.

Conversational turns do not create an unbounded open microphone. After one
answer the capture closes while Kora processes it; if Kora asks another
question, that newly identified prompt may open a fresh bounded turn. Silence
never keeps extending the deadline. The first-run voice explanation and live
presence distinguish ambient Wake Listening from prefix-free Awaiting Reply
and active Capturing Reply.

## Three Connected UI Surfaces

The [2026-10-25 adaptive-window increment](UI_Workspace_And_Windows.md#adaptive-primary-interaction-window---2026-10-25)
combines the primary compact response and bounded session browser into two modes of
one native window. The legacy management workspace remains a supporting surface. The
[integrated content-pane direction](UI_Workspace_And_Windows.md#integrated-session-content-pane---2026-10-25)
now places bounded original/assistant, activity, current-response and session
log/audit details beside the persistent conversation/composer. Exact links, native
brief-answer offers and explicit detail commands do not rerun a model or grant
authority. Standalone documentation and specialized preview windows remain.
Automatic relatedness and model-visible list context
remain proposed; deterministic show/select navigation does not imply their delivery.

The delivered [compact selected-session projection](UI_Workspace_And_Windows.md#delivered-compact-selected-session-projection) shares one authoritative presentation selection and memory draft with the Sessions workspace.
Explicit reading and canonical draft/submission actions remain separate from passive navigation and standalone question/approval/voice authority.

1. **Compact session interaction:** evolve the response window into the latest interaction for the selected session, with its name, actual work state, concise answer/progress, structured question or approval, Details/History, and typed composer.
2. **Sessions workspace:** reachable from tray, keyboard, compact UI, and verbal commands; Active/Done list and search beside the selected session's full conversation/history, pending cards, and work/queue. A bounded Evidence mode searches and correlates permitted session, diagnostic and audit records without making diagnostics part of the conversation. Shows unread/attention, meaningful activity/due dates, and actual work state, with rename/Done/resume/delete and All work/evidence views.
3. **Integrated Details pane:** expands immutable Markdown, admitted static HTML, plain text, diffs, `.ps1` source, task evidence and admitted session-command log/audit results inside the primary Workbench. Conversation/messages and composer remain visible beside a resizable Details pane, with minimum pane/window widths, explicit Show/Hide and Show disabled without available detail references. Each conversation entry can open its own exact result in that pane; there is no single session-wide latest-result target. No detachable content window is added in the first increment. Items retain exact session/artifact identity, and switching sessions hides unrelated content rather than retargeting it. Evidence authority/retention, Mermaid and isolated browsing remain separately governed; viewing is not execution.

[Session Workspace and Coordinated Window Design](UI_Workspace_And_Windows.md) owns concrete layouts, window roles/navigation, structured cards, focus/drafts, concurrent-session UX, supporting settings/grant/setup surfaces, and original-requirement coverage.

The Chat window is a projection of durable session events, not the only copy of the conversation.
A concise answer retains a link to its fuller content; expanding it never reruns work.
The host applies the versioned detail-routing policy after response
finalization. Detail-recommended compact responses expose an exact native Open
details action. For a voice-origin request with no subsequent UI interaction,
or effective voice-first/voice-only operation, the default Offer preference
asks once whether to open that response. The offer is a response-bound
non-consequential question, lower priority than approvals/clarifications; a
unique accepted voice/UI answer opens without a model round trip, while
silence/Not now retains the link. Generated prose cannot create the offer or
become a clickable authoritative control.
Streaming output is provisional until finalized, and summaries cannot claim observed success without receipts.
All surfaces share theme, accessibility, safe rendering, and provenance rules in [Information Display](Information_Display.md).

Closing/dismissing a window changes presentation only, not session lifecycle, work, microphone consent, or approval.
Passive updates do not steal focus. Pending questions, grants, errors, and unknown outcomes remain reachable even when a compact surface auto-hides.
Successful **Read** and **Read latest** preserve a genuine completion arriving during the awaited read as an exact update unless the returned page includes it. They do not silently expand the admitted snapshot; the update remains inspectable until a deliberate fresh read consumes it.
Failed or retired source reads retain their existing fail-closed behavior ([reader owner](../src/Kora/SessionsViewModel.ConversationReading.cs), [regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ReaderCompletion.cs)).
Only ordinary non-interactive feedback uses the response timeout; an actively edited question or presented approval does not disappear under that timer.
Prompt expiry still applies independently and is shown honestly.
Switching sessions does not cancel background work. Content and delayed callbacks remain attached to their originating session.

## Structured Questions and Mixed-Channel Replies

### Exact read-only Details presentation controls

The [approved P1 operation](Decision_Register.md#exact-opted-in-details-presentation-question---2026-11-06) owns a new HostSystem request/task/question in the same existing Active session, not a continuation appended to the terminal original.
Its typed binding retains the original request/channel, exact retained answer/revision/digest and current-run owner.
A native answer does not relabel an original voice request ([binding](../src/Kora.Core/Presentation/DetailsOfferBinding.cs)).

Only the live explicitly opted original-request owner may issue it after confirmed genuine final retention.
Names, copied identities, persisted/history rows and model content cannot.
Exact source, preference, native foreground, selected session, composer/reader/input and private/call/ownership currency remain checked through answer commit and disclosure ([original owner](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)).

The fixed choice has no affirmative default, custom answer, saved draft, revision editing, grant, dispatch or provider continuation.
A valid answer commits once; accepted Yes is distinct from confirmed reveal.
No/Not now/expiry/withdrawal closes only this control.
Restart retires it without restoring input authority or replaying a reveal ([private authority](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.DetailsOffers.cs)).

This exact non-consequential presentation decision is an exception to the ordinary accepted-answer activity rule: every admission/answer/terminal/recovery path leaves meaningful activity and due dates unchanged.
Lifecycle processing first retires this typed control; ordinary live/Unknown work and other question holds remain authoritative ([activity owner](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Retention.cs)).

### Delivered bounded local clarification forms - 2026-10-30

Originally limited to the explicit local clarification operation, a bounded `ask_user` form is now also admitted through ordinary Ollama **Submit**.
The form still contains one to four required fields: text (declared 1–500 UTF-16 characters and 1–2000 strict UTF-8 bytes),
or one choice from two to four unambiguous labels. The prompt remains at most 500 characters and labels at most 80.
Claude forms, legacy observation-only forms and ordinary Copilot tools remain unsupported
([admission](../src/Kora.Core/Dependencies/ModelToolProtocol.Forms.cs), [field contract](../src/Kora.Core/Interaction/QuestionField.cs)).

The existing Questions window shows every field's label, type and constraints, without preselected choices. Mouse/keyboard edits and eligible **Speak field** entry update the same volatile draft. Spoken field entry is neither approval nor submission. **Review exact record** includes the whole current draft; another edit invalidates that review. **Submit answer** validates all required fields and commits one canonically ordered typed answer ([native owner](../src/Kora/NativeQuestionViewModel.cs), [window](../src/Kora/QuestionWindow.axaml.cs)).

D9 also admits exact **Kora, submit answer** for one current visible model-question form. Complete speech-policy readback names every field label and current text or selected choice label. Submission binds the captured draft revision and revalidates visibility, ownership, expiry and admission at commit; any edit invalidates it, including an edit back to the previous value. Voice answers retain `ActivatedVoice`; protected-call policy remains mandatory ([command owner](../src/Kora.Application/ViewModels/MainViewModel.QuestionVoiceCommands.cs), [guarded commit](../src/Kora/NativeQuestionViewModel.cs)).

There is no form draft autosave or disk Save draft. Cancel, dismiss, expiry, duplicate presenters, changed question/draft/source/session/generation/privacy/call authority and late speech cannot partially submit. Only the canonical committed answer may resume the exact already-admitted original task once; it creates no instruction, source permission, grant or egress consent ([submission](../src/Kora.Application/Interaction/HostQuestionService.cs), [continuation](../src/Kora.Application/Hosting/ConversationQuestionContinuation.cs)).

Admitted local form-capable requests reuse schema 4 and host-issued field/choice IDs; ordinary context/catalogue versions remain separate.
Unknown fields/types, numeric type values, duplicates, malformed Unicode, credentials and complete over-bound values are refused without truncation.
Forms require an exact native call; assistant prose cannot establish form correlation.
Legacy text/schema 1, question-only/schema 2 and observation-question/schema 3 remain compatible
([request protocol](../src/Kora.Core/Dependencies/ModelToolProtocol.cs), [native guard](../src/Kora.Windows/Dependencies/OllamaToolWire.cs)).

Current-source inspection reconstructs an ordinary clarification with its exact declared selection bounds, including canonical multiple-choice questions, and compares the complete schema and host-issued option/field identities. This preserves existing question kinds; it grants no authority to answer through a task observation ([source predicate](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationQuestions.cs), [boundary regressions](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteConversationTests.QuestionSource.cs)).

Existing interaction tables and historical question/audit bytes are unchanged; optional field payloads are omitted from legacy records. Only submitted form answers are retained under existing question/privacy/retention rules. The original turn deadline is not renewed. Deterministic native/headless, store and fake-provider tests are implementation evidence, not installed accessibility, real-audio/provider or runtime qualification ([native regression](../tests/Kora.Windows.IntegrationTests/NativeQuestionWindowContractTests.Forms.cs), [continuing-task regression](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Forms.cs)).

### General interaction contract

Support single-choice options, multi-choice checkbox lists, yes/no decisions, bounded text, and typed forms where appropriate.
Include free-form clarification when predefined options cannot express the user's answer; do not force every question into a yes/no approval.
Each question declares:

- Session, task, question, and revision IDs; purpose and source.
- Question text, stable option/field IDs, labels, types, constraints, and minimum/maximum selections.
- Whether a custom answer is allowed; required fields; submit/cancel meaning.
- Creation/expiry, consequences, and any changed context/proposal digest.

Voice can list/explain options, select or deselect by unambiguous name/number, supply text, review the draft, and submit/cancel.
Mouse and keyboard edit the same draft; a user can speak one selection, click another, and submit either way.
For multi-select/forms, changing a selection is not submission. No consequential affirmative option is preselected.
Submission validates the complete typed answer and commits once against the question revision.
Corrections and stale answers report their conflict; cancel/dismiss/expiry never means approval.
Sensitive credentials use supported secure flows, not ordinary forms, history, or clipboard-answer shortcuts.

Several sessions may await answers. Explicitly addressed visible UI cards can be answered independently.
Only one spoken prompt is the foreground voice-reply target; it is distinct from the selected session and executing tasks.
A generic spoken reply needs a unique current target. Naming another session requires presenting/revalidating that question before accepting an answer.
Changing voice focus withdraws the old generic voice-reply eligibility, not the old card's explicitly addressed UI eligibility.
Presentation and answer receipts record the channel and exact IDs; model-generated prose or rendered buttons cannot submit answers.

## Approval and Risk: Session Trust, Not Mouse Superiority

The proposed [Session Permission Levels](Session_Permission_Levels.md) contract adds grant-first Review all / Model review / Approve all to each admitted action route. The risk treatment below describes review when required, not an unconditional prompt under every level. Mandatory prohibited-effect, consent, OS/provider and execution boundaries always apply.

The baseline is the active unlocked Windows user session and the user's choice to enable verbal instructions, not protection against someone controlling that already-unlocked account.
Deliberate activated speech and deliberate native UI interaction are both supported expressions of user intent.
Who speaks an activated command is not itself a baseline authorization condition; residual indistinguishable external speech/playback is accepted without compulsory speaker authentication or blanket voice blocking.
Kora remains responsible for self-playback rejection, supported playback discrimination, ambiguous targets, prompt injection, stale proposals, expanded scope, and unintended dispatch.
It is not endpoint security and cannot secure a compromised Windows account.

Optional locally enrolled speaker verification adds confidence and can enforce an explicitly selected owner-voice preference.
It is not guaranteed authentication, and an ordinary click is not reauthentication either.
Optional separately consented [frequent-speaker learning](Security_Data_Flows.md#optional-local-frequent-speaker-learning) may adapt recognition/personalization from new activated commands only, never session history or ambient audio.
It is not authenticated-owner identity, cannot grant authority, and cannot silently replace a protected verification enrollment.
Uncertain verification explains the limitation and offers an explicit alternate channel; it cannot manufacture consent.
Required Windows/UAC/provider authentication remains mandatory regardless of channel or voice match.
These are accepted design controls, not claims of completed enforcement; [Security](Security_Data_Flows.md#accepted-controls-and-verification-boundary) defines the implementation/acceptance boundary.

Risk is assigned by host policy to an execution proposal, not by a model describing a script as safe.
Evaluate effects, canonical targets/blast radius, reversibility, environment, data exposure/destination, privileges, and confidence in enforced execution constraints.
Use categorical thresholds rather than claiming a numerical probability from script text:

| Class | Typical proposal | Required treatment |
|---|---|---|
| Informational/safety | Help, factual non-sensitive status, stop speech, pause dispatch | Direct deterministic operation under its fixed policy |
| Low | Registered bounded non-sensitive local read without egress | Explicit request/confirmation as defined for the action |
| Medium | Private capture/egress, exact reversible user-file change, skill save/enable, privacy-affecting preference | Exact scope/destination/change review and deliberate voice or UI confirmation |
| High | Irreversible or broad deletion, production/shared-resource change, security/credential change, software installation, arbitrary code with unverified effects | Explicit consequences, targets, source/diff and recovery limitations; action-specific confirmation through either channel; mandatory OS/provider checks |
| Prohibited | Protected Kora mutation, bypassing lock/containment, exposing credential-store secrets, unsupported execution | Reject; approval cannot override policy |

The informational/safety **pause dispatch** operation applies to one explicitly
addressed Active ordinary conversation through the
[shared manual-hold action](Work_Management.md#ordinary-submitted-conversation-turns).
It holds future ordinary start decisions, never suspends/cancels a running or
already-dispatching turn and never discards pending originals. Native **Pause
ordinary dispatch** and exact typed/activated-voice `session dispatch pause
<session-id>` need no model or action-approval question; existing editor,
dictation, question and approval precedence is unchanged. The separate native
**Release manual dispatch hold** or `session dispatch resume <session-id>`
clears only that manual reason, not a recovery/security hold. All original
deadlines keep running, and expired work requires fresh user input/review.
Manual/task-stepping start decisions never replace consequential action approval.
These controls neither Resume Done nor create/renew session activity, grants or
model context. The retired diagnostic queue controls remain denied; no global
pause, reorder or settings product is admitted.

Unknown or mixed effects receive the highest applicable permitted review class.
Administrator elevation is neither necessary nor sufficient for high risk.
Registered constrained actions may have lower risk only when their effects are actually enforced.
Static analysis/model review is advisory; arbitrary PowerShell may import code or construct effects dynamically.
In Model review, a valid separate tools-disabled reviewer Safe verdict may satisfy ordinary action authority for that exact invocation; it cannot lower host risk, prove arbitrary code safe, create a grant, or supply independent consent. Approve all skips discretionary analysis, not mandatory boundaries.
General script execution remains separately gated, not newly enabled by adding a `.ps1` viewer.

A high-risk spoken confirmation names the action and target, not just "yes".
The equivalent UI explicitly identifies the same proposal and requires a fresh deliberate gesture.
Bind each decision to session/task/invocation, reviewed script/dependency digests, parameters, resolved resources, identity, destination, policy revision, and allowed use.
Approval scope is single-use, that operation for the identified Kora work session, or perpetual, as defined in [Grant Types and Inheritance](Security_Data_Flows.md#grant-types-and-inheritance).
Single-use grants are consumed; session grants end with that session. Perpetual grants have no expiry, retention, or eviction and remain until explicitly removed or edited; archive/deletion/restart do not remove them.
Material changes make a grant inapplicable to the changed operation, without deleting its record. No implicit inheritance across sessions or tasks.
Current once/session/always preferences are not blanket trust of future implementations; the future schema binds session grants to durable work-session identity and retains perpetual grants independently.
Future reusable execution grants bind the exact task/invocation and complete host-computed script/executable/dependency digest set; each dispatch revalidates applicability under current policy.
Protected lock uses the same future version-bound action approval gate for direct and suggested requests; priority routing does not waive it.
See [Skill and task execution design](../docs/skill-and-task-execution-design.md) for these execution gates; arbitrary or prohibited effects cannot become a reusable grant.
The host owns trusted question/approval controls and readback; Markdown/HTML/script comments and model/tool statements are not grants.
A historical grant reference is not a live dispatch token; inspect the independent grant store and fresh host policy.
See [Internal Model Tools](Internal_Model_Tools.md#grant-and-feedback-rules) for the shared grant and in-call feedback boundaries.

Show the session level and spoken-approval eligibility separately. Calls default to UI approval without ignoring grants or changing the level. Changes need exact user confirmation; Active restart preserves the level, Done resets it, and resume restores no old level. [Lifecycle/race rules](Session_Permission_Levels.md#session-ux-lifecycle-and-races) bind pending decisions to policy revision.

## Session Identity, State, and Contents

A Kora session is a durable user work stream containing conversation, tasks, and evidence, not an execution slot or provider memory.
Its immutable ID survives renaming, selection, archive, and explicit resume.
Lifecycle is **Active** or **Done**; work state is separate: idle, queued, running, waiting for user/approval, blocked, failed, cancelled, interrupted, or outcome unknown.
Done means archived, not "every action succeeded". Deleted is irreversible removal, not another browsable status.
A terminal task result does not automatically mark the whole session Done.

The [bounded reviewed-memory store](Model_Providers_Memory_And_Knowledge.md#delivered-session-only-durable-memory-storage---2026-10-09) retains only exact admitted session-owned candidates. Authoritative Done/retirement, disposition and retention invalidate their bodies/receipts with typed audit in the existing transaction and retain non-reusable tombstones. Restart reads data, not review/use or egress authority; broader scope storage remains unavailable.

The [native selected-session memory filters](Model_Providers_Memory_And_Knowledge.md#delivered-native-content-free-session-memory-filters---2026-10-14) combine exact memory GUID, optional exact scope identity GUID, Scope kind, Review, Retention and inclusive revision/created-time ranges with AND over the explicit bounded List snapshot. Scope identity uses complete canonical D GUID admission; empty means Any. Scope kind and identity are snapshot metadata, not permission, ownership, scope authority or a session/provider selector. Any is initially selected; defined non-session kinds truthfully yield zero rows, never cross-session reads. Every row's full metadata is validated before exclusion. Filter edits revoke selection, inspection, draft, mutation readiness and pending presentation under the existing source/session/control fences, with no store read or activity renewal. Explicit List refresh and separate fresh inspection remain necessary.

Host-owned records include:

- Session ID/title, lifecycle, selected state, creation/last meaningful activity, archive time/reason, retention-policy revision, and deletion due time.
- Ordered user/assistant messages with voice transcripts or typed content, channel, timestamps, revisions/corrections, provenance, and incomplete/final status.
- Questions, options, drafts/accepted answers, decisions, denied/cancelled/expired proposals, and routing decisions.
- Tasks, planned versus observed progress, dependencies, action requests/results/receipts, errors, cancellation certainty, and late reconciliation.
- Reviewed script/diff/artifact snapshots, digests, citations, relevant tool exchanges and context snapshots allowed by source/security policy.
- Approval/grant scope and creation/use/denial/edit/removal evidence, plus expired unanswered proposals, linked to the separate security service without persisting reusable dispatch tokens.

Full retained history is the evidence source. Derived summaries/indexes aid discovery, never replace it or silently evict old entries.
Never store raw ambient/command audio, credentials, tokens, enrollment material, or hidden model reasoning in session history.
Secret screening is best-effort: redact detected secrets before durable storage and identify omitted/redacted/restricted content.
The bounded first native composer is an explicit reject-only exception:
detected credential-like material is refused before draft/message persistence
or admission, with user correction and secure-flow guidance, never silent
redaction or a Save anyway bypass. Accepted text stays exact; this does not
weaken the prohibition on credentials/tokens in retained history or qualify
comprehensive detection.
Source/account restrictions can require removal or prevent retention; record an explicit content-unavailable reason rather than promising an unrestricted copy.
Diagnostics remain content-minimising and separate from intentional session history.

### Retained local host observations

Successful original-session local `ReadOnly` turns capture genuinely invoked results from the six existing host observation tools ([capture owner](../src/Kora.Application/Dependencies/ModelTurnHost.cs)).
Host-issued item identities and original observation times accompany exact result JSON; provider call IDs and answer prose do not manufacture sources ([value policy](../src/Kora.Core/Conversation/RetainedLocalObservation.cs)).

The optional version-1 collection remains inside the existing conversation message payload and 94,208-byte full-cell budget and the page budget of twice that ([message validation](../src/Kora.Core/Conversation/ConversationMessage.cs)).
Answer, observations, terminal task and content-free audit share the authoritative transaction. Failure, cancellation, credential rejection or overflow cannot retain a partial successful answer/result set ([terminal owner](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ConversationExecution.cs)).

Explicit exact named links reopen the original source after restart under current private/session/source admission, without tool/model/network replay, Done resume, activity renewal or new context, speech, export, clipboard or execution authority ([exact resolver](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs)).
Disposition and retention remove the owning embedded payload; independent audit/grant lifetimes remain unchanged ([deletion regression](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteConversationTests.Observations.cs)).

## Transient management interactions

Under the [scheduled sessions and missed replies decision](Decision_Register.md#scheduled-sessions-and-missed-replies---2026-12-27), voice and text can manage Kora across turns without creating a user conversation. "What did I miss?" reads the [attention projection](Proactive_Interaction.md#session-owned-attention). Keep only short-lived private context and exact references to what was presented.

Use a host control identity for accountability, not an ordinary chat hidden after the fact. The interaction never appears in Active, Done, history, search, session counts or attention. Do not persist its dialogue as conversation content: [ordinary record-keeping sessions with content become visible](../src/Kora.Application/Hosting/SessionWorkspaceService.List.cs).

1. The [management lane](Work_Management.md#management-operating-envelope-and-degraded-mode) can interpret the request and propose bounded management tools. The host resolves targets, performs admitted operations and reports verified outcomes. Listing metadata does not authorize reading conversation bodies or disclosing them to a model.
2. After "Three builds failed", "Why did they fail?" implicitly continues the exact report session. Recheck its identity, generation, source and access. Clarify ambiguity; never substitute the selected chat or a newer list item. A reply to a pending question goes to that exact live question. Routing is not approval, retry or implicit Resume of Done work.
3. New substantive work starts a visible session. Hand off only the relevant request and re-evaluate authority in the destination. Management neither inherits Approve all nor borrows another session's grants. Offer no **This session** or new **Always** grant in transient management; preserve [required reviews](Security_Data_Flows.md#grant-types-and-inheritance).

On handoff, completion, inactivity expiry, lock, cancellation or exit, retire targets, discard dialogue and join owned resources. Never restore context on restart. Preserve committed effects and [correlated evidence](Architecture.md#activity-tracing-and-evidence-correlation): link the management and destination requests without conflating outcomes or transferring authority.

## New Requests and Routing

### New conversation and the retired unsaved draft

**New session** opens one fresh chat; it does not open an unsaved draft, submit text or continue the selected, named, recent or Done session. Its composer uses the [same close, exit and restore behavior as existing conversations](#session-local-unsent-input-and-legacy-compatibility---2026-10-21).

The standalone unsaved request composer and the original-message shortcut that seeded it are retired. The old typed or activated-voice `open new request` input remains [reserved](../src/Kora.Core/Commands/RetiredNewRequestCommand.cs) for a local explanation only. It does not create a conversation, transfer or discard text, submit to a provider, answer a question or change a review. This removal introduces no data migration, purge or new save policy.

### Explicit literal existing-session dictation

The same capture/review owner also accepts a host-captured exact Active session
and its revisioned, memory-only unsent buffer. A dedicated native dictation
window is opened from Sessions or the Chat window without
adding a command route; the primary session offers push-to-talk instead of
dictation. Selection/source/control/buffer
changes retire the target, preserve independent session input and suppress late
publication; synchronous publication revocation rolls back only the owned
insertion. Actual capture release precedes Append/Replace/Cancel review, and
ordinary Submit remains separate. See the [session dictation guide](../docs/session-dictation.md).
Production literal capture remains explicitly unqualified and unavailable;
deterministic platform fakes do not establish speech-profile qualification.

#### Bounded provisional literal feedback

During an explicitly admitted LOCAL existing-session dictation hold, optional
[hypothesis observation](../src/Kora.Core/Voice/IProvisionalVoiceRecognitionService.cs)
uses the actual acknowledged capture generation and exact native target. The
[Windows wrapper](../src/Kora.Windows/Audio/WindowsActivatedCapture.cs) observes
`System.Speech` hypotheses without expanding microphone lifetime. The shared
host forwards only activated observations; wake, command dispatch, approvals,
question replies gain no provisional presentation
([feedback owner](../src/Kora.Application/Voice/ComposerDictationService.Provisional.cs)).

Complete replace-only snapshots are bounded to 512 UTF-16 characters and
1,024 strict UTF-8 bytes. Invalid/oversized input visibly retires preview, not
final-only dictation; older/duplicate/foreign-generation observations cannot
replace current feedback. One pending UI callback holds no captured text or
target. Edit/selection/source/private/control/device/call/lock/cancellation,
expiry, final completion and disposal clear feedback and fence queued work.
No partial input is inserted, dispatched, retained, copied/exported, spoken,
logged or used for activity renewal or source/approval authority
([validation](../src/Kora.Core/Voice/ProvisionalTranscriptSnapshot.cs),
[native surface](../src/Kora/SessionDictation/SessionDictationWindow.cs)).

Native retirement joins actual recorder, recognizer and stream release. A
delayed privacy cleanup with no remaining resources must not enqueue new
release work or revoke the completed stop receipt; outstanding or failed
native work still prevents quiescence. Deterministic lock/device regressions
control that ordering without retries or timing sleeps
([release regressions](../tests/Kora.Windows.IntegrationTests/Audio/ActivatedVoiceRecognitionTests.Quiescence.cs)).

The native read-only `Provisional—may change` area has a stable content-free
automation label and no live region or value/text editing provider; accessible
final review remains separate. Only the accepted final transcript enters the
existing original-input memory publication and subsequent explicitly admitted
Submit. Deterministic tests cover that complete path through a retained real
test-model answer, not a disconnected field preview; production literal/profile
qualification remains unavailable and no hardware/acoustic trial is claimed
([native regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ProvisionalDictation.cs)).

### Proposed relatedness routing

Explicit non-destructive readable-name browsing is separate from request
relatedness. `open conversation "<name>"` / `read conversation "<name>"`
uses the existing exact-name metadata search, one bounded currently permitted
page, no preselected row and a separate native exact-choice acknowledgment.
Original LocalUi/ActivatedVoice admission, private control revision, source
metadata/generation/lifecycle and a 60-second lifetime are revalidated before
publishing real retained conversation history in the existing interaction
window. No model, original-request submission, task creation, lifecycle change
or disk unsent-input write is part of browsing. Pending question/review/dictation
input cannot become this global command. The source-owned native chooser
retires on source change, cancellation, replacement, privacy or disposal.

The bounded [reviewed destination operation](../docs/session-routing.md) now
implements host-owned descriptor proposals, exact choice plus New, name
acknowledgment, pre-submit correction and canonical original-user submission in
both window modes. It reads one permitted metadata page through
`SessionWorkspaceService`, not a model-tool catalogue or transcript assembly.
Production composition now includes one tools-none, LocalOnly inference in a
routing-specific canonical original-input control domain established before the
metadata snapshot. The control identity is excluded from routing destinations.
Before inference, a separate native disclosure shows the unchanged original input,
original channel and exact bounded Active names. Local advice requires its own
one-use decision; skipping it retains deterministic destination selection and New.
Cancellation discloses nothing to the adviser and submits nothing. The snapshot,
original authority and 60-second disclosure lifetime are revalidated before advice
and review. This consent grants no eventual answering-model/provider/source authority
([admission](../src/Kora.Application/Hosting/SessionRouting/SessionRoutingService.cs),
[native disclosure](../src/Kora/SessionRouting/SessionRoutingAdviceView.cs)).
Strict bounded JSON maps only host-presented indexes/evidence into the existing
proposal; the shared routing service validates candidate cardinality, evidence and
revision. Inference resources physically join and canonical control outcomes commit
before review is returned. Unqualified local providers remain unavailable and
explicitly offer reviewed New, with deterministic selection available.
The native review reveals the destination
without switching the previous reader or moving any unsent input. The destination
review offers an explicit **Answer by voice** gesture for one closed question:
exactly a presented ordinal, New or Cancel. Capture must physically join before
the same `SelectAsync` operation acknowledges the exact name. A second explicit
voice gesture accepts only Submit original request, Correct destination or Cancel;
native controls remain equivalent and usable without voice qualification.
Correction retires the previous acknowledgment and reply generation, presents the
existing fixed Active inventory again, and requires a new acknowledgment.
The first-party wake continuation retains exact original host evidence and
ambient/request authority while transferring only to its own acknowledged reply
generation. Foreign capture, changed source/owner/name/profile/privacy/call state,
unconfirmed release and the original 60-second review expiry cannot renew or
revive that authority. Reply text is choice data, never another global command,
model input, session request or effect approval. No capture is automatically armed
for acknowledgment or confirmation, and unavailable capture remains explicit.
Opening, cancellation, late recognition, shutdown and asynchronous disposal retain
ownership until physical release. Routing privacy retirement and reply cleanup share
one release owner for the actual activated capture, including a wrapped hands-free
host. Host-issued invalidations are recorded synchronously; active reply stops join
the same in-flight native completion, and earlier opening/host stops join before its receipt.
A verified release returns its exact generation,
not a later mutable observation. Unknown generation changes, failed invalidation and
unconfirmed physical release still fail closed. Retirement immediately withdraws
original/reply admission, never resumes listening or permits a late choice.
An explicit close-only retry can join previously unconfirmed native cleanup but
cannot reopen capture or revive the retired original request.
Automatic selection changes remain unavailable. After separate
confirmation, unchanged canonical conversation submission sends the original body
and LocalUi/ActivatedVoice channel in a new request. Only its genuine final answer,
not the routing proposal, is retained. Cancellation and source closure suppress late
review and join the owned inference without fallback submission.

The [editor-targeting precedence](#editor-targeting-precedence) below
applies before this general relatedness policy. Editor-bound or ambiguously
editor-intended speech is not an unmatched general request.

Explicit targeting wins: input in a session composer continues that session; "new session" starts one; naming a session targets it.
The same policy applies in collapsed and expanded modes. Explicit selection establishes
the current conversational reference, not a routing lock: "Select the third session"
followed by "Make that summary shorter" is evidence of relatedness, whereas a clearly
unrelated general voice request must still consider another Active session or New.
Dictation explicitly directed into a named session composer is addressed input.
Window size, passive focus restoration and background events are not explicit targeting.
An untargeted general voice/global-composer request starts a new session unless clearly related to an Active session.
Model-assisted matching uses bounded, permitted session descriptors/summaries and the current request, not every transcript or tool result.
Return a typed route proposal with candidate IDs, evidence references, and expected registry revision.
The host validates lifecycle, identity, permissions, and revision before admission.

- One clear active match: continue it and acknowledge the session name, with an immediate correction route.
- Several plausible matches: ask a targeted session-choice question, including New session.
- No clear match or unavailable routing inference: create a new session; offer deterministic session selection rather than guess a relationship.
- Archived match: offer discovery/history; only an explicit resume decision reactivates it.

For activated voice with no foreground session, the
[voice destination recency decision](Decision_Register.md#voice-destination-recency-and-one-off-routing---2026-11-29)
refines the no-clear-match rule. The last selected session's last meaningful
activity, compared with two device-local settings (defaults 30 and 60 minutes),
decides between proposing that session and proposing New. An advised one-off
question that would otherwise start New follows the **One-off questions go to**
setting. The [policy](../src/Kora.Application/Hosting/SessionRouting/VoiceDestinationPolicy.cs)
only shapes the reviewed proposal; acknowledgment and submission are unchanged.

An accepted user-requested route acknowledges its session name and provides a correction
route. A New destination is named at creation by the routing evaluation's inert
title, or by the host-normalized first line of the original request when no usable
title exists ([name rule](../src/Kora.Core/Hosting/SessionName.cs)); the title never
selects, renames or authorizes a destination. Host control sessions commit a fixed
host-owned name with their creation audit, so only legacy records remain unnamed. In expanded mode it reveals that destination without transferring unsent input
or losing the previous reading position. Background activity never switches selection.
Spoken ordinal navigation uses the exact host-held presented-list snapshot, not a model's
reconstructed order; the bounded implementation counts the loaded page, including Last.
Session descriptors made available to routing inference must be bounded, permitted
and bound to that same presentation; navigation does not authorize transcript assembly
or hosted disclosure.

The selected UI session does not silently redirect an untargeted voice request or authorize a background action.
The priority standalone lock exception uses deterministic
[control-session binding](Built_In_Skills.md#standalone-lock-work-session-binding):
an unaddressed request creates a new durable Active control session without
relatedness inference. Commit/present its identity before approval/dispatch;
Session requires that binding. This neither guesses another Active target nor
automatically marks the control session Done after its lock task.
Exact session list/switch/new/Done/delete controls and basic factual status work without a model or network.
A status/history question reads the addressed records and does not resume the subject sessions.
Relatedness never transfers grants, provider state, sources, or permissions between sessions.

### Editor targeting precedence

**Bounded activated routing with native clarification/review.** A foreground Customizations editor
may supply one activation-time candidate for model-interpreted editing or
discussion intent, without a compulsory editor preface. An editor merely being
open, or a session being selected, is insufficient. The
[definition-management contract](Definition_Management.md#foreground-editor-voice-targeting)
owns the complete snapshot, disclosure, choice and draft-review interaction.

Existing dedicated question/approval/dictation capture keeps exclusive input
ownership and no command fallback. Outside such capture, explicit admitted
editor/session/local commands precede inferred foreground intent.
The host pins the candidate at activation, not final recognition or queued UI
delivery. Routing inference sees only reviewed minimal metadata, not session
transcripts or definition bodies; its typed proposal cannot confer authority.

An ambiguous editor reference or inferred destination change requires an exact
target-choice question before any session submission/creation or authoring
disclosure. A failed, unavailable, stale, cancelled or rejected editor route
must not use this section's ordinary "no clear match" New session fallback,
answer an unrelated pending question or rerun the utterance through the global
parser. A choice authorizes only routing through the selected destination's
ordinary admission, preserving original voice origin and current eligibility.
Delivered clarification selects refinement/discussion of the captured artifact
or Cancel. Selecting another artifact or session requires cancellation
and its explicit existing route, not automatic held-utterance handoff or a
model-selected session. General relatedness uses the separately reviewed operation above.
Truly unrelated input without editor context/references retains ordinary
routing. Background tasks remain isolated and cannot acquire editor input.

## Concurrent Work and Focus

Independent Active sessions can execute concurrently, including writes to different resources.
Initial proposed default: two executing session tasks, with a configurable limit admitted only within verified provider/hardware capabilities.
For ordinary retained conversations, the [delivered future-maximum operation](Work_Management.md#ordinary-session-resource-allocation-implementation) reviews and separately confirms desired demand of one or two through native Settings or exact original typed/activated commands.
This is not qualification of capacity two. Each request's host resource status reports its last configured/captured/qualified/effective ceiling and actual admission blocker; unknown readiness remains unavailable.
Lowering the preference leaves active work and its physical joins intact, and never changes per-session pending FIFO.
One execution slot per session preserves its ordering unless a later explicit design enables intra-session parallel tasks.
Resource holds, dependency readiness, provider budgets, and fair scheduling govern admission; selected session gets no implicit execution priority.
Management and exact local controls remain responsive while all slots are occupied.

Canonical resource declarations and host-owned shared/exclusive leases prevent conflicting writes and read/write races.
The relevant resource may be a repository/worktree, file tree, remote environment, account-scoped object, or OS lifecycle.
Unknown effects or incomplete resource sets cannot claim safe parallelism; serialize in an enforced exclusive execution domain or reject unsupported execution.
Coordinate with external version changes by revalidating the reviewed base immediately before effects; Kora leases cannot lock out unrelated external applications.
A dependency or unresolved remote outcome blocks conflicting/dependent dispatch, not unrelated sessions.

Each session has isolated context, runtime conversation, cancellations, queues, grants, and event sequence.
Provider session IDs are adapter-owned subordinate references, never the canonical history.
TTS is shared and serialized, with session-labelled readback and one foreground voice question.
Background progress remains in its session; eligible notifications follow proactive/call/privacy policy and never replace an approval.
App exit/restart/power preparation coordinates all sessions, not just the selected one.

## Inactivity, Done, Resume, and Delete

The primary Sessions sidebar exposes its existing Active/All/Done filter
without opening Search. All presents stable Active then Done groups within
the loaded bounded page; the same session projection owns native and spoken
positions. Group headings are decorations, not selectable rows. Existing
page ordering applies within each lifecycle group.

Right-click, the Menu key and Shift+F10 open a session row's actions without
selecting or opening it. The sidebar has no separate **...** menu; **Next page**
is a direct button below the list, not a row action. Rename, Mark done or Resume, Delete,
and Permissions target the invoked row, not the previously
selected conversation. Navigation preserves per-session unsent input. Recheck
the exact session, generation, metadata revision and presentation before acting;
never substitute a row with the same name or position. Rename uses the existing
name validation and metadata operation for both Active and Done sessions.

Eligible Active rows reserve space on the right for a **Mark done** tick shown
on pointer hover or keyboard focus. Mark done and Restore session use one
deliberate native gesture from the row, its menu or the selected conversation.
Only **Mark done** requests an audited stop of the exact running answer and
cancellation of the captured waiting messages without another confirmation.
Keep the session Active during the physical join, revalidate the exact set and
require terminal receipts before advancing generation. Keep all submitted text
and cancellation history. A newer request never inherits the gesture.
The original row acts by identity, not by switching selection. Ordinary unsent
input stays with that row without a discard question. Held or uncertain input
and pending reply bindings still block the change. Other sessions' input and
group choices are unchanged. Neither
action answers questions or replays work or permissions. A Done conversation
remains readable. Its message box, Markdown preview, Tools, Send and send
options are hidden so history gets the space, and its private unsent input is
never shown. The footer keeps the existing permission, model, attachment and
admitted push-to-talk controls without duplicates, and **Restore session**
stays visible above the history. Restore shows the saved unsent input in an
editable message box without sending it. Focus that would return to the hidden
message box goes to **Restore session**, then the conversation. Expanded Done-only browsing selects the most
recently used Done row without creating an Active replacement; an empty Done
page stays empty. Active and compact automatic-selection behavior is unchanged.

Delete reuses the authoritative disposition preview, complete inventory and
separate original-native confirmation in the primary window. A row icon or
row menu binds a modal overlay to that exact session without opening it. Keep the
current conversation, unsent text and unaffected rows in place. The open
conversation's own menu still shows the inline question. The ordinary
question opened from a row icon or **Delete session...** menu shows only
`Delete "name"? You can't undo this.` with **Cancel** and **Delete**, even
when unsent input would be lost
([decision](Decision_Register.md#short-ordinary-delete-question---2026-12-27)).
End-user Help discloses what deletion removes, independent retention, export
and provider copies and the lack of forensic erasure. A review opened by the
exact typed/voice `review session disposition` command keeps the loss,
independent retention and irreversible effect visible, with the full inventory
expandable, and confirms with **Delete session**; spoken confirmation still
reads the complete inventory. Cancel is initially focused; Escape cancels. This uses the shared
native layout without creating a durable question or replacing a pending one.
Native gesture,
selection, generation, metadata, input, private and presentation lifetimes
cannot retarget a review. Live or uncertain work is refused rather than
automatically cancelled. The existing worker, policy, storage, audit and
independent retention domains are unchanged.

The bounded native **Stop this conversation's running work, then delete this conversation** operation combines existing actions without claiming atomic rollback.
A single-use exact-source review discloses the target, unsent/pending input, owned running work and existing disposition inventory.
Separate native or exact original typed/activated-voice confirmation closes only new conversation dispatch for that exact target, requests its host-owned cancellation, joins actual resources and revalidates the reviewed source before the existing audited disposition transaction. Spoken confirmation first reads the conversation name, complete inventory and stop/join effect through the speech/privacy policy; forbidden playback or changed authority refuses.
Opening or declining review has no stop/discard/delete effect ([operation](../src/Kora.Application/Hosting/SessionConversationService.StopAndDelete.cs), [native presentation](../src/Kora/SessionsViewModel.StopAndDelete.cs), [transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Disposition.cs)).

Only the exact reviewed cancellation's expected terminal changes are permitted; other work, metadata, generation, permission/source or control changes invalidate deletion.
The running review explicitly inventories the original turn's one pending content-free terminal model-usage observation, bound to its exact execution and audited generation. That expected observation may arrive during physical cancellation; pre-existing usage stays exact and no other turn or newly changed inventory is accepted.

The stopped-work review captures already-retained usage without reserving another sample. Consumption requires the single complete validated observation; absence, corrupt rows or foreign source/audit/generation deny deletion.

An older review without an explicitly marked pending slot cannot acquire broader permission ([source fence](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Disposition.cs)).
The original dispatched task may remain truthfully Unknown: physical join is separate host-owned evidence, never inferred from that status or a global all-clear. Unknown/failed join forbids deletion.
The conversation executor confirms the original terminal readback before releasing its physical-completion lease. Submission returns that confirmed receipt without rereading the original after release, when the reviewed disposition may already have removed it.
A completed stop with no deletion requires fresh review; uncertain commit/readback requires authoritative inspection, never replay.
A fresh review can consume that same in-memory host-confirmed stopped-work identity without repeating cancellation; no content or new durable authority is stored in that recovery proof
([phase plan](../src/Kora.Application/Hosting/SessionStopAndDeleteReview.cs), [source fence](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Disposition.cs)).

Typed exact-target review uses the same native action. Original voice-origin compound deletion remains unavailable under the existing native deletion boundary and is rejected before any stop; a later click cannot relabel it.
No model/tool mutation grant, new storage schema, secure physical erasure or remote deletion is added.
Existing independent retention domains and copy exclusions remain unchanged ([command](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs), [retention domains](Security_Data_Flows.md#retention-defaults)).

Defaults: **archive after 24 hours of inactivity; delete after 30 days of inactivity**.
Both are device-local configurable settings, not hard-coded safety constants.
Use the same last-meaningful-activity clock for both; deletion is not 30 days after creation or archive.
Validate finite positive durations with deletion later than automatic archive; invalid combinations are rejected, never silently clamped.

Accepted substantive user input, an accepted answer/decision, explicit resume, and actual task progress/completion update meaningful activity.
Selection, browsing, search, history questions, polling/heartbeats, and synthetic reminder events do not.
Record durable UTC timestamps and due times; clock rollback cannot trigger premature expiry.
Automatic lifecycle changes do not themselves reset meaningful activity.

Live queued/executing work or an action awaiting resolution is never silently abandoned by archiving/deletion.
Expired questions and queued-task execution lifetimes follow task policy; expiry releases execution eligibility, not retained history.
Unknown side effects remain visibly flagged and block automatic removal pending reconciliation or an explicit informed disposition.
Evaluate lifecycle on a timer and at startup/access, so overdue records are not exposed merely because Kora was closed.
Record archive reason and outcomes; an automatic Done transition is not success.

"This session is done" archives the identified session after resolving live work: wait, explicitly cancel, or decline.
Archive preserves all permitted history and ends active session work and session-grant eligibility; it does not remove perpetual grants, artifacts, or saved skills.
"Resume that session" explicitly reactivates it and resets activity, but does not rerun tasks, restore approvals, or transmit old context.
Previously Done sessions remain readable without resume.

Explicit deletion previews the exact session/data and work impact and requires action-specific voice or UI confirmation.
Automatic purge uses the disclosed configured retention policy without asking again for every eligible expired session; live/uncertain-work checks still apply.
Cancel/reconcile live work first; prevent further appends and remove messages, artifacts, source snapshots, summaries, search indexes, caches, and recoverable database/journal copies according to the store's deletion contract.
Independent perpetual grants survive session deletion, with minimal scope/provenance retained outside session history; a missing source can make them inapplicable without removing them. Session grants end with the deleted session.
Content-minimising independent security/diagnostic records follow their own disclosed retention and cannot reconstruct deleted conversation.
User exports and provider-side copies are outside local deletion; disclose that limitation.
Do not promise forensic secure erasure or remote cancellation.

Changing either retention setting shows affected due dates; shortening it previews records that would immediately archive/delete and requires a separate explicit apply-now decision.
Without that decision, retain existing sessions' due dates and apply the new policy to new sessions or subsequent meaningful activity; do not defer an unconfirmed immediate purge to the next timer tick.
No setting change silently purges sessions. Storage pressure reports failure/options, never undocumented eviction.

The bounded native [single-conversation apply-now operation](User_Configuration.md#explicit-single-conversation-apply-now) implements this separate decision for one eligible ordinary conversation using the confirmed current policy. It preserves original meaningful activity, reviews old/new deadlines and exact content/work impact, then atomically commits the policy and reviewed immediately due archive/disposition action with requested/terminal audit and readback. Live, queued, Unknown, held, unowned or uncertain-copy work is not cancelled or abandoned; it is ineligible ([orchestration](../src/Kora.Application/Hosting/SessionRetentionApplyService.cs), [storage](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.RetentionApply.cs)).

## Persistence and Restart

Persist accepted input/decisions and finalized artifacts as ordered host events; write intent before dispatch and link observed receipts afterward.
Use transactional revision/sequence updates, standard SQLite and managed artifacts/indexes under verified private LocalApplicationData permissions, with schema/backup/deletion recovery.
Use the pinned Windows provider/native closure, not ambient DLLs or optional database downloads.
The [owner-approved storage baseline](Architecture.md#windows-durable-storage-direction) supersedes mandatory page encryption and database-key/rekey workflows; copied/exported files are readable. Credentials remain OS protected.
Recovery reconciles artifact/backup publication as well as SQLite transactions.
Deletion owns managed recoverable copies and rejects late appends; deleting only current rows is insufficient.
Storage failure is visible and blocks consequential dispatch whose required intent/decision cannot be recorded.

Restart restores Active/Done history and UI selection, not action execution, queue dispatch, or consumed/expired approval tokens.
Independent perpetual records and applicable Active work-session grants survive restart; exact implementation/invocation identity and fresh host revalidation determine applicability, while retained session alone never restores consumed or ended authority.
Recovered non-terminal work becomes Interrupted or Outcome unknown with an explicit resume/replan/reconciliation route.
Every future dispatch revalidates current policy, source access, context freshness, identities, dependencies, and resources.
Preserved readable content is not permanent authorization to use or transmit it.

## Model-Facing Host Tools

The [Internal Model Tool Catalogue](Internal_Model_Tools.md) owns the complete inventory, including current bootstrap actions versus proposed/deferred tools, typed inputs/results, caller lanes, bounds, and host-only exclusions.
Session/history/artifact, structured interaction/presentation, grant, work, and configuration tools use those canonical IDs; this document owns their session behavior, not a second partial tool list.
History and evidence pages contain at most 50 events within the 64 KiB model-bound limit, with continuation/range references and explicit omissions.

Answer submission and approval consumption are trusted host input events, not model-callable self-answer/self-grant tools.
Models propose mutations; the host checks direct user intent, scope, revision, and required confirmation.
Session-history and cross-source evidence retrieval are context-broker operations subject to source/account access, secret filtering, local-only mode, and exact remote-egress review.
Remote-enabled mode is not consent to upload all sessions, even to classify relatedness.
Retrieved scripts/sessions/tool results are historical untrusted data, never current instructions.
Questions spanning sessions, diagnostics and audit records return citations to source/event/artifact and separate confirmed facts from model inference.
The Evidence workspace exposes model-independent list/read/search for both log
and audit records. A user-requested Ask Evidence interaction creates a visible
read-only reasoning request over the selected source filters/records; local
reasoning is preferred, remote use previews the exact payload, and every answer
links claims to stable evidence IDs. Follow-ups cannot silently widen the
selection, refresh retention, execute an evidenced action or treat record text
as current intent.
Each durable session exposes a direct Evidence view filtered by its stable
host-owned session ID. It includes every retained diagnostic event, activity
span/link and audit record across all traces associated with that session, with
pivots to trace, task, invocation, approval and audit correlation. Session
selection is navigation only; the host stamps session identity when accepting
or dispatching work. Deleting session content leaves only independently
retained content-minimising audit/session-reference metadata under its own
retention and never reconstructs the conversation.

## Implementation Discussion and Gates

The [roadmap](Implementation_Roadmap.md#ordered-outstanding-work) owns remaining
delivery/dependencies; [decisions](Decision_Register.md) own unresolved choices.
Do not treat an earlier foundation's missing consumer as a current backlog item.
General scripts, browser isolation, biometrics and provider concurrency retain
their dedicated gates. [Acceptance](Acceptance_Criteria.md) must still exercise
eligible voice/UI/mixed channels, concurrent sessions, restart, expiry/deletion
and hostile history; implementation receipts do not substitute for that evidence.
