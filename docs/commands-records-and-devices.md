# Commands for files, records, calls and devices

These commands follow the rules in [Voice and typed commands](commands.md): type them without the assistant name, or hold **Push to talk** and say them after your configured name. Phrases are exact; a similar sentence may not match.

## Open native pickers by voice

Type these exact phrases, or say them after the current assistant name. They open only the owning native surface and its OS picker; selecting a file or folder stays a native gesture ([grammar](../src/Kora.Core/Context/PickerOpenerCommand.cs)).

- `attach a file` - Selected Active session; opens Sessions and its attachment picker.
- `export this answer` - Retained ASSISTANT answer actually displayed in Details, not the last answer or remembered selection.
- `export evidence page` - Current permitted page displayed in Evidence.
- `register skill folder` - Shared skill sources; selection grants only the existing read-only root registration.
- `register knowledge folder` - Knowledge sources; after choosing the folder, enter a name, choose whether to include subfolders and select **Check folder**.

Voice readback describes the exact operation without reading paths, answer bodies or evidence. Missing/stale targets, forbidden speech output, protected calls or unavailable ownership refuse. The typed voice audit records only the picker opening; it grants no attach/export/capture authority ([opener admission](../src/Kora.Application/ViewModels/MainViewModel.PickerOpeners.cs)).

A separate LocalUi request starts only after the OS picker returns a selection; cancellation starts none. Existing metadata reviews, durable-copy disclosure, new-file export confirmation, knowledge-source capture/save consent and currentness checks remain mandatory. No spoken path, automatic overwrite, source read, model send or GitHub exception report is added ([native opener lifecycle](../src/Kora/App.PickerOpeners.cs)).

## Review a GitHub exception report by voice

With exactly one **Review a problem report** window open, say these exact phrases after the current assistant name ([grammar](../src/Kora.Application/Diagnostics/ExceptionReportVoiceCommand.cs)):

- `exception report check` - Hear the fingerprint-only lookup disclosure for `api.github.com`.
- `exception report open new issue` - Review a new issue, or a possible regression when every matching issue is closed.
- `exception report open issue <number>` - Review one issue number currently listed in that window.
- `exception report confirm` - Separately confirm the completed spoken review once.
- `exception report cancel` - Cancel the pending review without opening or posting.

The native **Confirm exception report** button can also confirm a completed spoken review. Typed commands do not substitute for activated voice; native Check/Open buttons retain their existing behavior ([native review](../src/Kora/ExceptionReportWindow.cs)).

Check sends only the fingerprint after confirmation. New/regression opening repeats the duplicate check before handoff; a failed or changed result refuses. Existing-issue readbacks speak the exact address. New/regression URLs carry the report, so their readback is content-free and bound internally to the complete URL; the native window shows the full report and exact address ([report review](../src/Kora/ExceptionReportViewModel.cs)).

Exception content, stack traces and paths are not spoken, transcribed or audited. Missing/ambiguous windows, stale reports, forbidden speech, protected calls and changed privacy/network admission refuse. No URL is truncated. Opening hands the reviewed report to GitHub and the external browser, which may retain or sync it. Kora never posts an issue: sign in, review/edit, then select **Create** on GitHub ([lookup and handoff](../src/Kora.Application/Diagnostics/GitHubIssueReportWorkflow.cs)).

## Attach one text file to an exact Session

For a content-free overview, use **Sessions > Retained attachments... > Search / refresh metadata**. Default Browse or volatile ExactId observes retained slots, never original paths or bodies.
[Catalogue query rules and exact navigation](windows-and-tray.md#retained-session-attachments-metadata-only) cover canonical IDs, explicit Enter/Clear/Next, bounded empty pages and separate full-byte inspection. No typed/voice/model search or capture command is added.

Exact typed or current-name activated `prepare attachment catalogue <session-id>`
opens/focuses that same singleton native catalogue and prepares **ExactId** and
the exact query ID only. Use one nonempty canonical lowercase D-format GUID;
names, current/latest, corpus queries, extra clauses and malformed IDs refuse
without model/question fallback. `attachment catalogue help` is constant,
read-only syntax help and does not disclose IDs or current filters.
This is **preparation, not search**: no metadata query/count/probe, session
resolution/selection, body/path/source read, capture, inspection or task action
runs. Other native filter drafts remain **AND-composed**, including invalid
drafts. Review all visible filters, then separately choose **Search / refresh
metadata**. Preparation retires prior pages, continuation, selection/details,
Find and open readiness, cancelling/rejecting old callbacks. The supplied ID
grants no ownership, read authority or proof a retained copy exists. Native
focus/preparation must acknowledge the original private host request; stale,
unbound or unavailable presentation refuses, never falls back to Browse.

`prepare attachment catalogue selected` instead prepares the exact conversation currently selected in Sessions. Activated voice requires the configured assistant-name prefix and a permitted spoken conversation-name readback.
No selection or a selection change refuses; names are never matched. It still only prepares the filter, not a search, attachment inspection or catalogue-row Open ([preparation](../src/Kora.Application/ViewModels/MainViewModel.AttachmentCataloguePreparation.cs)).

Open **Sessions**, select the exact Active session, then **Attach text file to this exact Session**. A trusted native picker opens only metadata; review canonical path/native identity, source and host session, bytes/time, fixed limits and local durable retention/copy disclosure. **Confirm: capture and retain this exact file for this Session** is separate persistence consent, not the existing volatile preview confirmation.

One immutable UTF-8 `.txt`/`.md`/`.markdown` file per session; maximum 262,144 original bytes including BOM; sixteen retained files across the private profile; no eviction or silent overwrite. Attach refuses a second file. No typed/voice/model attachment path or confirmation command is delivered.

**Inspect retained attachment / remove Kora copies** reads full inert historical source and same lexical-lines exact citations after restart, including retained Done sessions. Browsing/search never resume a session, renew activity or trigger cleanup. The snapshot does not watch, refresh or re-read the original file.

### Inspect one retained attachment by exact session address

- `session attachment help` - Discover the bounded grammar
- `session attachment inspect <session-id>` - Open the addressed session's currently admitted retained historical attachment in the same private native inert viewer used by Sessions
- `session attachment inspect selected` - Open that viewer for the exact unchanged conversation selected in Sessions, after a policy-permitted spoken conversation-name readback for voice ([selected route](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs))

For voice, use the **current** assistant-name prefix, for example
`Kora, session attachment inspect 12345678-1234-1234-1234-123456789012`.
The address must be a complete nonempty canonical lowercase D GUID, or the exact word `selected` with one conversation selected in Sessions.
No selection, a selection change, window close or model replacement refuses the selected route. Names are never matched.
Names (including same-name sessions), inferred windows, paths, URIs, digest-only
identity, model targets, extra arguments and mutation verbs are not admitted.
Invalid reserved input never answers a pending question or falls back to a model.

The host observes exact source/revision/item/digest, session generation and
storage revision, then re-resolves that same provenance before native disclosure.
A swap or revision change refuses; it never opens a newer/same-name source.
Active and retained Done sessions are inspectable; Done stays Done.
Private ownership, original input/call/name admission and source lifetime remain
live gates. Protected/Unknown voice input, missing/held/corrupt/stale sources or
current-work/storage holds report unavailable with native recovery, never
recapture or read-original fallback. Finish or discard an existing native file
review explicitly first; inspection cannot silently cancel it.

This command opens an **inspection-only** view: no capture, attach, replacement
or removal controls/consent are granted. Capture and replacement remain separate
native gestures through Sessions; removal also has the reviewed voice route below. Bytes stay in the native inert viewer, never
the command response, transcript, speech/readback, model, log or clipboard.
Opening does not renew meaningful activity, resume, trigger retention/cleanup,
enqueue work or replay a request. No provider, hardware or installed-native
qualification is claimed. See the [source-bound route and evidence](../Design/File_And_Folder_Ingestion.md#delivered-exact-session-retained-attachment-inspection-command---2026-10-20).

Removal reviews the exact session/generation, source/revision/item/digest, storage revision and all owned copies, then requires **Confirm: Remove attachment and Kora copies**. Native use is revoked before secure SQLite body/free-page removal and committed-journal verification. Live/Unknown work and uninventoried copies hold completion; inspect durable state after uncertainty. Original files and unrelated/kept sessions/Perpetual grants remain unchanged.

With current-name activation, say `attachment removal review <session-id>`, then separately `attachment removal confirm <session-id>` or `attachment removal cancel <session-id>` using the same complete nonempty D GUID ([exact grammar](../src/Kora.Core/Commands/AttachmentRemovalVoiceCommand.cs)).
Alternatively, `attachment removal review selected` uses the exact conversation selected in Sessions and speaks its name before opening the same single-attachment review. No selection, changed selection or no single retained attachment refuses.
The existing metadata readback and separate exact-session confirmation remain unchanged; changing selection also retires that review ([selected review](../src/Kora.Application/ViewModels/MainViewModel.AttachmentRemovalVoice.cs)).
The same removal view opens. Spoken readback gives the conversation name, media type, stored bytes, retained/held status, revocation and deletion of Kora-owned copies, unchanged original file, and no undo. It never reads attachment content, full paths or digests.
The review is single-use and expires after two minutes. Generic yes, a different session, changed attachment/revision/inventory, privacy/ownership/control changes, forbidden speech, or a protected call without spoken approvals refuse. Voice confirmation retains voice authority and audit; capture, picker completion and replacement remain native-only ([review and confirmation](../src/Kora.Application/ViewModels/MainViewModel.AttachmentRemovalVoice.cs), [copy-removal admission](../src/Kora.Application/Hosting/SessionFileAttachmentService.cs)).

For an **Active** session with a retained file, choose **Replace retained attachment** from its historical viewer. A fresh picker selects the source; review old identity/digest/captured time/storage and inventory revisions alongside new metadata, persistence and copy-removal consequences.
Use **Confirm: replace this exact retained attachment with the newly selected file** within two minutes. Picking even the same path creates a new source identity; old consent and citations are never reused.
Replacement swaps only this one slot, even at the sixteen-file limit, and shows the new captured historical revision only after verifying old owned copies. Old views/search results are retired; no original path is reread automatically and neither original is modified.
Failure/cancellation before commit preserves the exact old durable record; explicitly inspect it again. A committed but uncertified swap holds both bodies unavailable. Inspect shows metadata-only reviewed removal of the held new snapshot and Kora copies, not refreshed content or restored history.
Live/Unknown work, unregistered copies, stale reviews or uncertain storage/journal block completion. There is no automatic replay or version history. See the [exact replacement and recovery contract](../Design/File_And_Folder_Ingestion.md#delivered-reviewed-retained-attachment-replacement---2026-10-10).

This is not managed knowledge or model ingestion. No body/query/excerpt enters history, preferences, logs, speech, clipboard or provider context. Folder attachments, multiple versions, model use, OCR/vector/egress and installed acceptance remain deferred. [Canonical limits, known formats and lifecycle](../Design/File_And_Folder_Ingestion.md#delivered-durable-single-file-session-attachment---2026-10-10).

## Create and manage reviewed session memories

Native **Sessions > Session memories** and exact typed/current-name activated commands share the [original-user workflow](../src/Kora.Application/Memory/MemoryManagementService.cs). Select an exact active session, choose an allowed classification, enter the exact value, then choose **New session memory from draft**. No existing memory ID is required; Kora issues the identity, lineage and initial revision.

- `memory help` / `list memories` - Discover exact syntax; no inventory or body
- `memory propose <session-id> <class> "<exact value>"` - Create only a volatile Proposed/Pending user candidate
- `memory list <session-id>` - Content-free identity/revision/scope/review/retention/creation metadata
- `memory inspect/get <session-id> <memory-id> <revision>` - Explicit exact body, classification and lineage inspection
- `memory review <session-id> <memory-id> <revision> accept|reject` - Review the same inspected revision; accept does not admit
- `memory admit <session-id> <memory-id> <revision>` - Separately admit only the exact Reviewed/Pending revision
- `memory edit/set <session-id> <memory-id> <revision> <class> "<exact value>"` - Replace, clear review and redact earlier durable body; new inspect/review/admit required
- `memory disable/forget <session-id> <memory-id> <revision>` - Disable use, or forget content while retaining a non-reusable tombstone

Use canonical nonempty D GUIDs and displayed positive revisions. Classes are `ExplicitFact`, `ResponsePreference`, `WorkflowPreference`, or `Decision`; classification is not secrecy detection. Values are bounded to 512 UTF-16 code units, 1,024 strict UTF-8 bytes and 2,048 serialized candidate bytes. Double a quote inside the final quoted value. No normalization, truncation or eviction occurs.

For selected-conversation commands, first choose one conversation in Sessions. Say the configured assistant name before each voice command:

- `memory list selected` - Read back the selected conversation name, then list a private numbered metadata snapshot.
- `memory inspect <number>` - Inspect that exact listed revision visually; never speak its value.
- `memory review <number> accept|reject`, `memory admit <number>`, `memory edit <number> <class> "<exact value>"`, `memory disable <number>`, `memory forget <number>` - Review one numbered choice, then separately say `confirm memory choice` or `cancel memory choice`.
- `memory propose selected <class> "<exact value>"` - Review a new proposal for the exact selected conversation, then use the same separate confirmation.

Readback names the conversation, operation, row number, classification, review state and revision; a new proposal has no row or revision yet. Memory values are never spoken. When Automatic voice replies is enabled, one exact confirm/cancel reply window follows the completed readback. A pending choice expires after two minutes; confirmation is single-use and uses the same input channel as its readback ([selected-memory flow](../src/Kora.Application/ViewModels/MainViewModel.MemorySelectedVoice.cs)).

Listening for that confirmation does not cancel its own memory choice. Changing the selected conversation while the reply window opens or listens cancels the choice; no memory change follows ([reply retirement tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.MemorySelectedVoice.cs)).

Numbers belong only to that unchanged list: changed selection, window/model ownership, control revision, memory identities/revisions, privacy or speech admission refuse rather than choosing another row. Request `memory list selected` again. Voice requires private speech outside a protected call; forbidden or incomplete readback never authorizes an operation. Existing GUID forms remain unchanged ([snapshot validation](../src/Kora.Application/Memory/MemoryManagementService.cs)).

After creation, list/select the metadata row, **Inspect exact memory**, explicitly accept/reject its exact content/classification, then separately **Admit reviewed revision**. Proposals and reviewed unadmitted bodies remain volatile; no body reaches disk before admission. The 128-identity bound includes durable shells/tombstones and current volatile proposals. Drafts and unadmitted bodies clear on native closure, session/ownership/privacy changes or restart.

After **List selected session memories**, native filters narrow only that frozen exact active-session metadata snapshot: a complete nonempty canonical D memory GUID (case-insensitive, empty for Any), **Scope** (Any, Unknown, Session, DeviceProfile, Project, Source), **Review** (Any, Proposed, Reviewed, Admitted, Rejected) and **Retention** (Any, Pending, Enabled, Disabled, Forgotten). Any is visibly selected initially and after Clear. Filters combine with AND; invalid GUIDs or undefined enum values show no results with Clear recovery guidance. Invalid row metadata invalidates the entire result and requires explicit List refresh. Scope is metadata, not permission or provider authority: non-session kinds and Unknown truthfully match no valid rows in the current session-only inventory. There is no content or classification search. Native list metadata omits classification; the selected-command readback includes classification without inspecting or speaking a value ([content-free capture](../src/Kora.Application/Memory/MemoryManagementService.cs)).

**Exact memory scope identity GUID** optionally matches the listed row's scope identity, independently of memory ID. Enter a complete nonempty canonical D GUID (case-insensitive), or leave empty for Any; partial GUIDs, alternate formats and surrounding whitespace are invalid. It combines with every other predicate, including inclusive revision and Created UTC ranges. Scope identity is snapshot metadata, not permission, device/provider ownership, scope authority, content or mutation authority; it cannot navigate to another scope.

**Snapshot order** starts at **Source order (default)**, preserving the returned list. Choose **Created oldest**, **Created newest**, **Revision lowest** or **Revision highest** with the arrow keys; Tab/Shift+Tab moves between controls.
Ties use ascending canonical lowercase D memory GUID text, compared ordinally, even for newest/highest. Ordering is snapshot metadata, not proof of freshness, completeness or current authority ([ordering contract](../Design/Model_Providers_Memory_And_Knowledge.md#delivered-native-content-free-session-memory-filters---2026-10-14)).

Typing, changing order or clearing filters does not read storage, inspect content, renew activity or authorize an action. Each edit retires selection, inspected content, detail, replacement draft and mutation eligibility, even if the same row remains visible. Select and inspect again before mutation ([native implementation](../src/Kora/SessionsViewModel.Memory.cs)).

**Clear memory filters** resets all filters and Source order, returning focus to the memory ID field. Escape in any memory filter or order control does the same but keeps control focus. **List** retains filters/order while refreshing explicitly and retiring prior action state.
Session/private closure discards these volatile choices ([native controls](../src/Kora/SessionsWindow.axaml.cs)). No preference or typed-command syntax is added.

These controls are visual-only; values are not speech, transcript/history, preferences, diagnostics or provider context. There is no model-origin/conversational **Remember this** trigger, automatic review/admit/use/recall, context attachment, hosted transmission or broader memory scope. Stale/foreign/missing original intent and changed admission refuse; inspect durable state after a receipt failure rather than assuming rollback or retrying automatically.

## Native exact handoff review

Open **Settings > Providers > Review pending exact provider handoff**. This original-user local surface consumes only actual pending host-issued offers; production currently shows unavailable/no pending qualified offer. There is no typed/voice/model command that supplies an arbitrary envelope or fabricates an offer.

Select an exact offer and choose **Read complete exact envelope**. The inert complete preview includes session/task/question/offer identities/revisions, destination/model/catalogue revision, typed reason and every evidence item's lineage/disclosure.

**Approve this exact context only**, **Decline**, **Cancel** and **Remove selected evidence** use the existing workflow. Removal retires the old question/offer and requires a fresh complete read; there is no affirmative preselection or inherited approval. Closing/expiry/cancellation/privacy loss never approves.

Review is local and volatile, with no content logging/persistence or copy/export. Context approval does not grant runtime, account or final-request egress authority; LocalOnly defaults and provider choices are unchanged ([handoff presentation](../src/Kora.Application/Dependencies/ModelHandoffPresentation.cs)).

For the selected original conversation, say **Kora, review provider handoff** (using your configured name). The existing review opens without taking focus; the spoken readback gives only provider, model, account/profile, evidence count and kinds, and the reason. Evidence content is never spoken ([voice workflow](../src/Kora.Application/ViewModels/MainViewModel.ProviderHandoffVoice.cs)).

Separately say **Kora, confirm provider handoff** or **Kora, decline provider handoff**. Generic yes and Approve all cannot replace this decision. Say **Kora, remove handoff evidence 1,3** to remove numbered items from the current snapshot; the replacement offer requires a fresh **review provider handoff** before confirmation ([review controller](../src/Kora/ModelHandoffWindowController.cs)).

Voice refuses protected calls, model invocations, ambiguous or background-session offers, unavailable private speech and stale reviews. It never signs in, switches provider or relaxes privacy/egress. Native controls keep their existing behavior ([voice admission](../src/Kora.Application/ViewModels/MainViewModel.ProviderHandoffVoice.cs)).

## Trusted local events

Native **Sessions > Quiet routine notices for this run** affects Work/Maintenance deliveries and notice rows only, until **Turn routine quiet off**, **Reset routine quiet to Off**, or restart. Default is Off; no choice is saved.
Status separates hidden/omitted counts from `RoutineSuppressedNoReplay` sources; suppressed sources are not Presented and consume no fatigue budget. Clear authorizes future new notices, not a backlog.

Failures, Attention, mandatory output, required questions/approvals and authoritative work/status/citations/recovery remain unchanged. Exact typed/current-name voice commands `quiet routine notices for this run` and `turn routine quiet off` review the selected session and run-wide effect; `confirm notice choice` applies the same-channel choice within sixty seconds, or `cancel notice choice` discards it ([notice command owner](../src/Kora.Application/ViewModels/MainViewModel.NoticeVoiceCommands.cs)).
The exact event commands below share their existing broker; routine defer cannot revive quiet-suppressed sources. Independent [scheduled speech-only quiet hours](conversation-notices.md#scheduled-proactive-speech-quiet-hours) support exact get/set/reset and separate confirmation. Multi-session reminders and broader proactive speech remain unavailable.

`enable completion voice notices for this run` and `turn off completion voice notices` use the same review/confirmation grammar, keeping the separate active voice-session/run consent. `read exact result` displays only the selected current terminal conversation notice's retained answer in Details. Sessions must already be open; spoken readback must be permitted and finish before applying a choice. Protected calls, changed targets/revisions or expired reviews refuse; no notice or answer body is spoken ([complete notice interaction](conversation-notices.md#exact-typed-and-spoken-notice-choices)).

An already-open **Sessions** selected work surface shows bounded trusted
local-version queue/question observations and already-verified maintenance
availability. No window opens, focus changes or speech occurs automatically.
Native **Review exact event**, **Dismiss exact event**, and **Defer exact event
15 minutes** share the same broker as these exact typed/current-name activated
commands:

- `event status <event-id> <revision>` - Passive current metadata and explicit delivery/stale/unavailable reason
- `event review <event-id> <revision>` - Same bounded passive review; not a question answer or maintenance Open
- `event dismiss <event-id> <revision>` - Reject only that exact event revision
- `event defer <event-id> <revision>` - Defer fifteen minutes, capped at the original source expiry

Copy the exact canonical D GUID and positive revision from the current native
row. Names, arbitrary IDs, stale revisions, extra words and old/current-source
changes refuse. Refresh and reselect after a mutation; its revision advances.
Activated input still needs normal current-name activation/voice consent, but
this response is always visual. Pending foreground questions/approvals remain
unchanged; answer them separately. No ambient microphone, model, network,
dispatch, deadline extension, grant or maintenance Check/Open is added.

PresentedNoReplay is status, not another notification. Category-limited,
dismissed, deferred and expired rows do not repeat their summary. Fixed
hourly limits are Work 3, Failure 2, Attention 2, Maintenance 1, with one-minute
spacing. At most eight rows are visible, with omitted counts. Corrupt,
unconfirmed, unavailable or full suppression storage holds the broker; work
inspection remains independent. Restart never reconstructs current events or
replays presented/dismissed/expired effects. Fresh native observation may admit
an unexpired explicit deferral under its original deadline.

## Deterministic local-version queue

Diagnostic-only queue productisation is retired.
Normal Sessions, Settings and command input cannot enqueue or dispatch the fixed metadata reads, clear them through the public diagnostic command, reorder records, configure capacity/deadlines, attach prerequisites or create expired replacements.
The six direct read-only capability observations remain available; internal scheduler/store/domain contracts are not general task qualification ([admission boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.Commands.cs), [catalogue](../src/Kora.Core/Tools/ReadOnlyCapabilityCatalog.cs)).

Existing records retain exact IDs, state, receipts and original deadlines. They are not dropped, replayed, automatically dispatched or reinterpreted as success. Shared actual task lifecycle/cancellation controls remain separate ([queue service](../src/Kora.Application/Hosting/SessionQueueService.cs), [task controls](../src/Kora.Application/Hosting/SessionWorkspaceService.Commands.cs)).

- `queue help` - Current bounded inspection/cancellation syntax
- `queue list <session-id>` - Passive bounded exact-session observation
- `queue status <session-id> <task-id>` - Inspect an existing retained queue receipt; never rerun it
- `queue pause-status <session-id>` - Inspect current pause/hold metadata; no change
- `queue cancel` / `queue remove` - Operate only on an exact eligible pending record with displayed generation, queue and entry revisions

Use `queue help` for the complete exact syntax and existing selected-subset review/confirm/discard operations. IDs and conflict tokens are still validated, not inferred from names or the selected window ([grammar](../src/Kora.Core/Commands/SessionCommand.Queue.cs)).

**Numbered pending-queue choices**

`queue list selected` shows a private numbered snapshot for the one conversation selected in Sessions. Generation, queue/control revisions, task IDs and entry revisions stay bound to that snapshot; request text and queue contents are never spoken ([selected route](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs)).

Use `queue status <number>`, `queue cancel <number>` or `queue remove <number>` only from that unchanged snapshot.
Voice first reads back the conversation name, item number and state; cancel/remove also describe the effect and require a separate exact `confirm queue choice` or `cancel queue choice` within two minutes.
Cancellation/removal affects only the pending entry, retains history and does not terminate running work, dispatch, renew deadlines or cancel dependents ([queue service](../src/Kora.Application/Hosting/SessionQueueService.cs)).

No selection, changed selection/control, stale queue/entry revisions, an out-of-range number, window close or model replacement refuses. Names are never matched; the GUID forms remain available.
`session queue cancellation review selected <number>[,<number>...]` prepares the native cancellation review for a unique subset from that unchanged numbered snapshot. Voice reads back the conversation name and count, never message text. No selection, a changed selection or stale snapshot refuses the whole preparation; names are never matched ([grammar](../src/Kora.Core/Commands/SessionQueueCancellationReviewCommand.cs), [selected preparation](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs)).

`session queue cancellation review <session-id> <task-id>[,<task-id>...]` prepares the existing private native review of an explicit bounded pending subset.
It does not commit cancellation; inspect the complete original records and separately confirm **Cancel these pending entries only**.
Missing, stale, previous-run or otherwise ineligible records refuse the whole request without selecting replacements ([preparation](../src/Kora.Application/Hosting/SessionWorkspaceService.QueueCancellationPreparation.cs), [native cancellation](../src/Kora/SessionsViewModel.QueueCancellation.cs)).

Say the configured assistant name followed by `session queue cancellation confirm` or `session queue cancellation discard` to answer the current review, whether prepared by voice or clicking. Before voice confirmation, Kora reads back the conversation name, count and effect, without message text ([voice review](../src/Kora.Application/ViewModels/MainViewModel.QueueCancellationPreparation.cs)).
Nothing is cancelled by that readback; a separate exact `session queue cancellation confirm` is required ([confirmation](../src/Kora.Application/ViewModels/MainViewModel.QueueCancellationPreparation.cs)).

Voice and native buttons may confirm or discard either kind of review. The write uses the answering channel; the immutable preparation origin is retained separately in the cancellation receipt. The answer belongs to the reviewed session, even when another conversation is active; it never retargets the foreground conversation ([bound answer](../src/Kora.Core/Hosting/DecisionAnswer.cs)).

Voice readback expires after two minutes. A changed review, selection, subset, queue, ownership or privacy state refuses confirmation. Running work is not stopped, and dependents remain blocked rather than cancelled. Model/invocation and host-system callers cannot answer ([native review](../src/Kora/SessionsViewModel.QueueCancellationPreparation.cs), [decision execution](../src/Kora/SessionsViewModel.QueueCancellation.cs)).

Native cancellation-review opening preserves the original session's unsent input in memory, without saving or a discard decision ([session buffers](../src/Kora/SessionsViewModel.Unsent.cs)).

## Clear one ordinary conversation's pending work

Use the exact original-user commands below, or the native **Clear queue - review all pending** control in the addressed Active conversation. This completes pending-only cancellation, not Stop All or diagnostic scheduling ([host operation](../src/Kora.Application/Hosting/SessionConversationService.PendingClear.cs)).

```text
session pending clear <session-id>
session pending confirm <session-id> <review-id>
session pending cancel <session-id> <review-id>
```

Review shows ALL current never-dispatched identities, positions, count, original expiry and impact without original bodies. Inspect an original separately through conversation history if needed. Confirm **clear pending only** once, or cancel the review without effects. Running/already-dispatching work, other conversations, unsent input and retained history remain ([native controls](../src/Kora/PendingConversationPanel.axaml)).

Activated voice requires the current assistant-name prefix. The displayed native **Confirm clear pending only** button preserves an activated review's original channel/source. A fresh activation that retires the original generation cannot confirm its old review; review again instead. Changed input, privacy, ownership, call policy, lane or expiry is never renewed by confirmation ([source-bound route](../src/Kora.Application/ViewModels/MainViewModel.PendingClear.cs)).

Read the actual per-entry cancelled/changed/unconfirmed outcomes and remaining host-lane metadata. Unconfirmed does not mean cancelled, no effect, rollback or permission to replay. Existing manual/failure/uncertainty holds are not released. Public diagnostic `queue clear`, pause/resume and requeue remain denied, including hand-built requests ([command guard](../src/Kora.Application/Hosting/SessionWorkspaceService.Commands.cs)).

## Prepare an exact local diagnostics plan

This workflow is retired. `session diagnostics plan` is rejected as reserved session input, not sent to a model, and opens no native plan. Use direct version, capability, readiness or runtime status queries instead ([command parser](../src/Kora.Core/Commands/SessionCommand.cs), [retirement tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.DiagnosticRetirement.cs)).

## Fixed queue settings

Diagnostic-only capacity, slots and deadline settings are no longer normal Settings or command controls.
Former fixed-read settings phrases report retirement without changing saved preferences, queued records or captured deadlines.
Internal configuration parsing and scheduler policy remain fail-closed ([input boundary](../src/Kora.Application/ViewModels/MainViewModel.cs), [internal configuration](../src/Kora.Application/Configuration/SessionQueueConfigurationService.cs)).

## In-call feedback override

Native **Settings > Calls** and exact typed/current-name ACTIVATED commands
share one device-local, original-input host workflow:

- `list call feedback settings` - One admitted descriptor: choices/UI default, scope, saved/default/unavailable provenance, desired/effective/applied mode, revisions, timing, hard gates and recovery
- `get settings.calls.output.feedback-mode` - Current preference and independent output policy
- `status settings.calls.output.feedback-mode` - Same bounded status
- `set settings.calls.output.feedback-mode to Voice` - Save only the in-call feedback preference
- `set settings.calls.output.feedback-mode to UI` - Save UI-only preference
- `set settings.calls.output.feedback-mode to Both` - Save combined preference
- `set settings.calls.output.feedback-mode to Inherit` - Restore ordinary response selection during calls
- `reset settings.calls.output.feedback-mode` - Remove only this override; unsaved UI default

Use the current configured prefix, not an old alias. Complete input/result
bounds are 1,024 UTF-8 bytes/64 KiB. Extra words, unknown targets, controls and
numeric/ordinary-mode aliases clarify locally; no model settings tool is added.
Active/Suspected (including manual Active) alone applies this before ordinary
output. Unknown/invalid evidence withholds speech and keeps full visual
recovery; Clear/Unavailable uses ordinary selection. Voice/Both never bypass
independent call speech suppression, privacy/lock/mute/capture/lifetime/safety
gates, or enable input/consent/grants.

Protected-call original-voice set/reset is refused, never relabelled by a later
click or deferred until clearance. Initiate a new eligible UI change. Host-held
choices and current name/input/call/configuration/session/native lifetime are
revalidated. Audits, atomic save/readback and durable intent outcome precede
activation; stale/corrupt/unconfirmed state stays unavailable with explicit
recovery, including across restart. No capture, detector, autoplay or replay.
See [Settings recovery](settings-appearance-and-voice.md#in-call-feedback-override).

## Explicit local file preview

- `preview file` - Native picker then metadata-only review of one local UTF-8 text/Markdown file
- `clear file preview` - Discard volatile review/revision, never the original
- `search file` / `inspect file` - Focus admitted native query/inspection; no implicit source
- `search file <query>` / `search folder <query>` - Search only the open, confirmed preview of that kind, using the exact query ([parser](../src/Kora.Core/Context/LocalFileCommand.cs))
- `preview folder` - Native picker and complete immediate-file inventory review
- `search folder` / `inspect folder` - Focus exact admitted folder retrieval
- `prepare file search for "<query>"` / `prepare folder search for "<query>"` - Prepare the exact current preview's native lexical query only; **REVIEW NEEDED**, then click native Search separately ([raw grammar](../src/Kora.Core/Context/PreparedLocalSearchCommand.cs))
- `clear folder preview` - Discard volatile folder review/revision
- `refresh file` / `refresh folder` - Retire old preview and open a fresh exact metadata review
- `confirm file read` / `confirm folder read` - By current-name voice only, hear the review readback, then separately repeat the exact confirm phrase
- `cancel file read` - Cancel the pending local read by current-name voice

Confirm with the native button, or by current-name voice after Kora's content-free
readback: name (not path), byte size, folder item count, two-minute expiry and one
bounded read of the exact reviewed version, with nothing sent to a model.
Automatic voice replies accepts one exact confirm or `cancel file read`, never
generic yes. When Automatic voice replies is Off, use push-to-talk for the separate
exact confirmation. Typed paths, IDs and document text cannot confirm. Stale or
changed reviews and privacy, ownership, call or speech-policy changes refuse the read.
Durable attachments and completion of the OS picker stay native
([voice route](../src/Kora.Application/ViewModels/MainViewModel.FileReadVoice.cs),
[read admission](../src/Kora.Tools/Files/LocalFilePreview.cs)).
Reviews expire after two minutes.
Refresh requires the same original physical identity; unsafe/replaced/missing
sources need the picker again, never silent rebinding.

- File - Fixed drive; strict UTF-8 `.txt`, `.md`, `.markdown`; 256 KiB original bytes including BOM
- Path - 240 characters / 32 components
- Folder - 1-32 immediate files, 1 MiB combined; no recursion or partial admission
- Native query - 256 UTF-16 characters / 512 UTF-8 bytes; 32 unique terms, 64 characters/term
- Results - Eight exact excerpts / 16 KiB UTF-8; each at most 2,048 UTF-16 characters / 128 lines

Queries execute in the native inspection, not conversation. Results carry exact
source/revision/item/digest and end-exclusive line/column/range citations.
Search never rereads the path. Privacy/ownership/call/source/query retirement
suppresses late results; clear/cancel/close never modifies originals.
No clipboard, query/match speech or history, model/egress, watcher, vector index or durable
folder attachment is added. Durable single-file attachments have separate
consent. See [native file workflow](windows-and-tray.md#native-local-file-inspection)
and [privacy](privacy-safety-and-logs.md#local-file-inspection).

Preparation accepts original typed input or exact current-name ACTIVATED voice, before shared normalization. Double `"` in the final quoted literal (`"A ""quote"""` means `A "quote"`); case, punctuation, Unicode and interior spaces stay exact.
Existing lexical/single-line bounds apply; malformed reserved `prepare file/folder` input refuses without question/model/approval fallback ([parser](../src/Kora.Core/Context/PreparedLocalSearchCommand.cs)).

An explicit already-confirmed singleton file or complete folder preview must match the requested kind. Admission freezes its immutable reference, including every folder item, and rechecks source, current name, input, privacy, ownership, call and voice eligibility at queued UI delivery.
No path, name or selected-window guessing occurs; stale/closed/replaced previews refuse ([host handoff](../src/Kora.Application/ViewModels/MainViewModel.PreparedLocalSearch.cs)).

The existing inspection window opens/focuses with **PREPARED / REVIEW NEEDED**, lexical mode and no result claim. Typing, focus and preparation execute nothing. Only the separate native Search button reaches the existing canonical audited executor; ActivatedVoice is never relabelled LocalUi.
No read, metadata capture, refresh, Attach, source-use consent, model/provider, clipboard, retention or query persistence is granted ([native hook](../src/Kora/LocalFilePreviewView.PreparedSearch.cs), [executor guard](../src/Kora.Application/ViewModels/MainViewModel.Files.cs)).

The query is volatile input, never a response, transcript, speech, log/audit field or Activity tag. Late/reused handoffs expire and repeated preparation clears old citations without searching. Retained attachments and native Literal Find are unchanged
([deterministic host tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.PreparedLocalSearch.cs), [native tests](../tests/Kora.Windows.IntegrationTests/PreparedLocalSearchWindowTests.cs)).

Typed or current-name voice `search file <query>` and `search folder <query>` execute the same search as the native Search button. Voice first reads back the content-free operation, then speaks only the match count/outcome; paths, query and matches are never spoken. Results appear in the exact preview window ([shared native path](../src/Kora/LocalFilePreviewView.PreparedSearch.cs)).

The query keeps case, punctuation, Unicode and spaces. Single-line lexical bounds apply. Without an open, confirmed preview of the requested kind, search refuses: use `preview file` or `preview folder` and confirm its native review first. Search grants no new access and never changes the retained-attachment search gate ([admission](../src/Kora.Application/ViewModels/MainViewModel.Files.cs)).

For **Literal Find**, focus the inspected original-file preview and say **Kora, find text exact literal**, **Kora, find next match**, **Kora, find previous match** or **Kora, clear find**, using your configured assistant name ([grammar](../src/Kora.Core/Context/LiteralFindVoiceCommand.cs)). Native **Find first / Find next / Find previous / Clear literal Find** remain available.

**Match case** defaults checked (ordinal); unchecked uses ordinal ignore case in this original-file Find only. Changing it clears the result without I/O and requires a separate **Find first**. Exact spaces/punctuation, nonoverlapping steps and no wrap apply; only one original-source match is disclosed ([file Find](../src/Kora/LocalFilePreviewView.Find.cs)).

See [native Find](windows-and-tray.md#find-a-literal-in-the-currently-inspected-original-file). Shared 256 UTF-16 / 512 strict UTF-8 bounds apply without lexical token rules; unsafe controls, malformed Unicode or empty input reject. Retained Find revalidates the stored original, never its filesystem path. Argument-free inspect/search focus and model retrieval are unchanged.

Voice reads back only the operation and focused-surface scope, never the literal or match. Missing or ambiguous focus, changed source or unavailable speech/privacy/call/ownership admission refuses Find. The literal is never spoken, logged, retained in history/transcripts or sent to a model ([voice boundary](../src/Kora.Application/ViewModels/MainViewModel.LiteralFindVoice.cs)).

## SQLite diagnostic retention

Native **Settings > Logging** and exact typed/current-name ACTIVATED commands
share one independent host-admitted workflow:

- `list logging settings` - Both independent diagnostic/audit options' integer schema/default/bounds, saved/effective provenance, revisions, timing, exclusions and recovery
- `get settings.logging.diagnostics.sqlite-diagnostic-retention-days` - Inspect the confirmed preference or explicit unavailable recovery
- `status settings.logging.diagnostics.sqlite-diagnostic-retention-days` - Same bounded current status
- `set settings.logging.diagnostics.sqlite-diagnostic-retention-days to 14` - Canonical integer 1–365; applies only to newly committed ordinary SQLite records after required audit and atomic save/readback/receipt
- `reset settings.logging.diagnostics.sqlite-diagnostic-retention-days` - Remove only this override; future commits use default 30

Use **Kora,** or the current configured prefix, not an old alias. The complete
input is at most 1,024 UTF-8 bytes and output 64 KiB; controls, ambiguous/extra
words, noncanonical integers and unrelated logging targets clarify/reject
locally. No natural-language/model mutation or guessed setting is admitted.
Original-channel host/session/generation/privacy/call/input and expected
revisions are fresh-checked. Pending exact questions/approvals remain intact.
Protected-call original voice mutation is denied, never deferred or relabelled.

**Existing deadlines stay exactly unchanged. Apply-now/immediate deletion is
unavailable.** No set/reset triggers pruning. Independent audit retention,
daily files 30 days/30 files, session/session/history, grants/approvals and cleanup
schedule are unchanged. Perpetual grants have no time expiry/retention/eviction.
See [settings and explicit recovery](settings.md#sqlite-diagnostic-retention).

## Future-only audit retention

Native **Settings > Logging** and exact typed/current-name ACTIVATED input
share the independent audit workflow:

- `get settings.logging.security-audit.audit-retention-days` - Complete saved/default/effective policy, 30–365 bounds/default 90, revision, timing/exclusions and explicit held recovery
- `status settings.logging.security-audit.audit-retention-days` - Same bounded current status
- `set settings.logging.security-audit.audit-retention-days to 180` - Canonical integer 30–365; changes NEW required authority audit and independent diagnostic audit projections after required prior-policy receipts and atomic save/readback/intent outcome
- `reset settings.logging.security-audit.audit-retention-days` - Removes only the audit override; future audit commits use 90

Use the current assistant prefix, not an old alias. `list logging settings`
includes this option alongside independent ordinary SQLite days. Inputs remain
bounded to 1,024 UTF-8 bytes and complete output to 64 KiB; malformed reserved
commands stay local and never route to inference. Original owner/session/
generation/privacy/topology/input/call/native-lifetime and proposal revisions
must remain eligible; protected-call original voice mutation is denied.

Existing deadlines/payloads/citations are unchanged. Apply-now, immediate
deletion, pruning and cleanup triggers are unavailable. This is not a grant
lifetime control: every grant and its validity/scopes remain, and Perpetual
records have no expiry/retention/eviction. No session/history/approval/task/
question pruning or ordinary/file policy changes. See
[held evidence and restart recovery](settings.md#future-only-audit-retention).

## Assistant display / PTT command-prefix setting

Typed input and explicitly activated voice use the same host configuration
workflow as **Settings > Speech & audio > Assistant name** and its **Reset name to Kora** cog action:

- `list assistant settings` - Schema/default/bounds/scope/effect/timing/reset and current revision/provenance/recovery for the one admitted setting
- `get settings.speech-audio.input.name` - Current display/PTT prefix and saved/default provenance, or explicit unavailable recovery
- `set settings.speech-audio.input.name to Nova Prime` - Validate with the existing name rules and atomically save one device-local value
- `reset settings.speech-audio.input.name` - Restore Kora only; no durable identity, session-name, grant, approval, data-path or namespace reset

The [same parser](../src/Kora.Application/Configuration/AssistantNameCommand.cs) also admits these whole-utterance natural commands, case-insensitively with an optional current-name prefix:

- `what is your name` or `what is your name?` - Get
- `call yourself <name>` - Set
- `change your name to <name>` - Set
- `reset your name` - Reset

Use the old **currently configured** prefix for the rename, for example **Kora, call yourself Nova Prime**; only after a successful commit use **Nova Prime, what is your name?**. There is no fuzzy, substring, old-prefix or generic agent-identity rename route ([parser and consumer tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.AssistantNameConfiguration.cs)).

Natural set grammar uses the literal spaces shown above and preserves the entire raw proposed name, including case, Unicode and whitespace, until the [existing service](../src/Kora.Application/Configuration/AssistantNameConfigurationService.cs) applies authoritative normalization/validation.
Empty proposals or malformed recognized grammar clarify locally; invalid domain names are audited denials, never repaired or sent to inference. Extra punctuation is not accepted for get/reset except the one optional query `?` ([grammar tests](../tests/Kora.Application.UnitTests/Configuration/AssistantNameCommandTests.cs)).

The spoken target **assistant name** is equivalent to `settings.speech-audio.input.name`.
The active configured prefix is optional: **Kora, set assistant name to Nova**.
After success use **Nova, get assistant name** or **Kora, get assistant name**;
Kora is always accepted, but other previous names are not aliases.
Input is bounded to 320 characters after prefix removal, and names retain
their existing exact case/Unicode validation with whitespace trimming/collapse.
Unknown targets and malformed grammar clarify locally; invalid names are
audited denials, never inference or arbitrary configuration execution.

Set/reset require current host ownership/privacy and configuration/call
revisions. Protected/unknown calls reject original voice requests. These
commands do not answer, replace or approve a pending exact question/approval.
Mutation retires stale capture/transcript/completion generations and does not
replay input or re-enable listening. Explicit **Enable listening** and a new PTT
are required. Grammar-start failure is visible with no old-prefix fallback.
Corrupt saved state disables prefix routing; native recovery and unprefixed
get/set/reset, stop/cancel and Settings remain available.
This is **not production wake-name capability**, a model settings tool, an
acoustic acceptance result or completion of all R10.

## Exact cached release maintenance

Typed input and explicitly activated voice use the same guarded native
maintenance workflow:

- `maintenance status` - Cached channel/status, last verification/staleness and review/snooze readiness; missing or failed checks remain Unknown/error, not "up to date"
- `maintenance review` - Review the exact fresh host-held canonical record/source/architecture/digest/unsigned disclosure and reveal the existing native review window
- `maintenance snooze` - Snooze only that fresh, reviewed Available notice for 24 hours within this run; no persistent reminder policy or other prompt change
- `maintenance open` - Voice: read back the exact reviewed version and canonical URL, explicitly outside Kora, then await separate confirmation
- `maintenance refresh` - Voice: read back one canonical public-metadata check and its network destination, then await separate confirmation; existing network permission and cadence still apply
- `maintenance checks on` / `maintenance checks off` - Voice: review enabling/disabling startup and periodic public-metadata checks for this run
- `maintenance channel production` / `maintenance channel preview` - Voice: review stable-only / stable-and-published-beta selection for this run
- `maintenance interval <1-168> hours` - Voice: review one exact whole-hour interval; existing cadence/backoff is not shortened
- `maintenance confirm` / `maintenance cancel` - Voice: consume the single pending spoken review, applying or cancelling it; confirmation cannot be replayed
- `maintenance check [latest|version]` - Check canonical GitHub releases using already-saved network consent; optional exact version such as `1.2.3-beta7`
- `maintenance upgrade [latest|version]` - Check, obtain exact native unsigned-installer approval, then start the verified installer; setup handles Kora shutdown and installation

The optional **Kora,** prefix uses the current configured name. The complete
original input is at most 128 characters; phrases are case-insensitive with
outer whitespace trimming, not fuzzy punctuation/extra-word matching.
Complete visual results are at most 8,192 characters; oversized results fail
explicitly, not by truncation. Cached status/review/snooze never speak, probe devices, activate
capture, invoke a model/provider or treat release text/URLs as authority.

The new voice reviews require complete readback through the speech/privacy policy; forbidden speech refuses the route. Say **Kora, maintenance confirm** in a separate utterance within 60 seconds, or **Kora, maintenance cancel**.
Any changed target, settings revision, ownership, privacy or protected-call admission retires the review. Voice remains the recorded channel; native controls stay available ([review owner](../src/Kora.Application/Maintenance/MaintenanceCommands.cs), [speech gate](../src/Kora.Application/ViewModels/MainViewModel.Maintenance.cs)).

Use native Maintenance to **save** settings across restart. Spoken settings apply only to this run; enabling checks may start an initial network request to `api.github.com` and permits periodic requests.
The readback also names `release-assets.githubusercontent.com`, used only for the bounded public release manifest. Checks never install automatically.
These spoken actions add no model-tool or external MCP Check/Open route, application download or installer authority ([settings and exact readback](../src/Kora.Application/Maintenance/MaintenanceViewModel.cs)).
The original status/review/snooze cached commands
never check/refresh, grant/renew consent, open a browser, download, install,
elevate or activate source. Stale or failed metadata requires a deliberate
check after admission recovery, not automatic command fallback.
Commands preserve the complete current exact question/approval and cannot
answer it. Unknown ownership/privacy, protected/unknown calls, stale/foreign
records, changed original voice generation/session or failed required audit/
receipt deny success and require a fresh explicit request. This is bounded
command parity, not a general notification broker, production wake or
installed/native/runtime acceptance.

For installation, review the exact newer x64 release, select its separate unsigned-installer approval and choose **Download and run reviewed installer**. Setup requests graceful Kora shutdown and starts the installed version only after success.
A changed target, expired verification or admission closure requires fresh approval; installer startup does not mean installation completed ([upgrade owner](../src/Kora.Application/Maintenance/MaintenanceViewModel.Upgrade.cs), [installer](../installer/README.md)).

## Optional communications activity observations

Optional source observation is a separate device-local setting, not manual call state:

```text
list call observation settings
get settings.calls.detection.activity-source
status settings.calls.detection.activity-source
set settings.calls.detection.activity-source to WindowsCommunicationsAudio
set settings.calls.detection.activity-source to None
reset settings.calls.detection.activity-source
```

The current activation prefix is optional for exact typed commands.
These use the same [source control](../src/Kora.Application/Configuration/CommunicationActivityConfigurationService.cs) as Settings > Calls.
The production Windows profile is **unqualified/unavailable**: enable is denied without a write or native subscription, not a working detector claim.
Protected original voice mutations remain denied; passive status is visual and never opens capture.
See [source availability and limitations](settings-appearance-and-voice.md#optional-communications-audio-observations).

## Exact current-run manual call control

Native **Settings > Calls** and typed/already **activated** voice share:

- `list call settings` - Complete schema, default-off, run-only scope, timing, reset and cached policy/source revision
- `get call.manual-active` / `status call.manual-active` - Manual flag, independent automatic observation/availability, effective conservative protection and saved flags
- `set call.manual-active to on` - Enable only the current-run manual layer
- `set call.manual-active to off` - Clear only that layer; never assert detector Clear
- `reset call.manual-active` - Same manual-off effect; no saved preference reset

The optional prefix is the current installed display/PTT name, not a hidden
old-name alias or production wake. Grammar is case-insensitive with outer
whitespace trimming. `on`/`off` are the only set choices; extra words, controls,
unknown call targets and inputs over **1,024 UTF-8 bytes** clarify locally.
Complete versioned JSON is limited to **64 KiB**, never truncated.
These reserved routes run before pending-question input. Inspection is passive
and cached: no control intent, meaningful activity, approval, detector probe,
model, speech, capture or unrelated effect. Results appear in the transcript/
native cached status without replacing the full question, approval or preview.
Mutation is refused while a question/approval is pending; it cannot answer,
approve, rebind or defer a change until clearance.

Set/reset require original input captured before asynchronous work, genuine
host-created committed intent/session generation, own live request context,
current source/policy revision and current ownership/privacy/input gates.
Protected/Unknown calls deny original voice mutations, including off/reset;
a later mouse confirmation cannot relabel that voice input. Start a new
eligible native/typed request instead.
Changed manual state fences old synthesis/playback, input and callbacks;
old requests may finish visually but cannot synthesize/replay after off/reset.
Capture stays closed until a separate fresh **Enable listening** and PTT.
No consent, microphone, saved call flags, grant record, output mode or volume
is changed. Mandatory full visual information remains intact.

Required typed authority audits precede the fenced process-memory transition
and record its truthful outcome on the existing shared SQLite lease. This is
not atomic persistence of the manual flag. A lost audit/receipt or unconfirmed
retirement reports **not-confirmed** and retains explicit conservative
evidence-unavailable protection; it never claims rollback, retries, or uses
unknown evidence to authorize less protection. Startup remains manual-off
with honest detector-unavailable status. Automatic detection, call-wide
protection relaxation and full R15/native/acoustic acceptance remain absent.

## Review one call speech exception

Use these exact whole commands, optionally prefixed by the current assistant name ([parser](../src/Kora.Application/Voice/CallSpeechCommand.cs)):

- `review call speech` - Open the complete exact current ordinary response and destination/output state in native Details; nothing is played.
- `confirm call speech` - Separately confirm that same single-use review and attempt only its response under mandatory speech gates.
- `cancel call speech` - Retire the review and join its owned playback; no replay.
- `call speech status` - Inspect current review/playback status without starting speech.

Review/confirmation require fresh original local UI input, even during Active/Suspected/Unknown protection; voice cannot be relabelled through a later click. Voice status/cancel remain available. The review expires after two minutes; changed source, call, input, owner/privacy or output retires it. Ordinary VisualOnly, both summary caps, mute, capture and speech availability still win. No saved preference or general protection changes ([complete interaction](responses-and-calls.md#speak-one-current-response-during-call-protection), [host operation](../src/Kora.Application/ViewModels/MainViewModel.CallSpeech.cs)).

**Cancel call speech** also withdraws a review that is still being prepared.
Late preparation cannot open a new review or enable confirmation after cancellation.
If the exact review is already open, it becomes ineligible and cannot play.
Wait for preparation to finish before starting a fresh review; status is passive
and does not cancel or extend preparation.
Type `cancel call speech` even while the original typed review or confirmation
is still running. Other call-speech commands cannot interrupt that typed operation.
Cancellation waits for owned playback to finish, including playback that ignores
the stop request; it does not make the original command idle early or queue replay.

## Read-only host discovery

These exact local commands require the active, unlocked Kora host and do not
invoke a model, install anything, or refresh probes:

- **list capabilities** / **capabilities.list** - Six admitted read-only descriptors with schema version, typed input/output shape, read-only effect, caller lanes, availability and limits
- **describe capability** followed by a canonical ID / **capabilities.get** followed by that ID - The single admitted descriptor; unknown IDs are denied
- **show registry version** / **application.get_version** - Actual running version; deployment information is explicitly not observed by the current provider
- **show dependency readiness** / **readiness.get** - Recorded dependency observations and timestamps; unobserved dependencies are explicit
- **list runtimes** / **runtime.list** - The existing local inference adapter's recorded status, not a catalogue of planned providers
- **show local runtime status** / **runtime.get_status** - The same `local.inference` observation; tool-loop qualification remains false

Optional configured-name prefixes and normal exact-command punctuation/case
handling apply. For example, **Kora, describe capability runtime.get_status**.
The complete serialized UTF-8 response is at most 4,096 bytes; lists contain
at most six records. The host API accepts only `{}` for version,
`{"offset":0,"count":6}` (both fields optional) for lists, and a required
`{"id":"..."}` for descriptor/runtime lookup. Unknown fields, duplicate fields,
invalid ranges, foreign/expired host context and unknown lanes are denied.
The native commands supply those inputs deterministically, rather than accepting
arbitrary JSON from the message box.

These results do not contain raw probe details, paths, endpoints, credentials,
model content, skill instructions, or execution tools. Observations are cached:
use the existing Readiness UI for a deliberate fresh check and recovery details.
An observed ready dependency does not grant execution permission. No hosted
provider, MCP adapter, or model tool/result loop is delivered by this registry.
Existing help, version, setup/status, lock and power phrases retain their behavior.

## Exact speech-input profile review

For capture timing, use `get voice.timing`, `set settings.speech-audio.input.command-start-wait to 7`, `set settings.speech-audio.input.reply-start-wait to 20`, `set settings.speech-audio.input.trailing-silence to 2`, or `set settings.speech-audio.input.maximum-capture to 40`. The maximum supports 10-60 exact decimal seconds, default 60; values have no suffix. Review, then `confirm voice.timing` or `cancel voice.timing`; `reset settings.speech-audio.input.maximum-capture` reviews restoration to 60 without changing companions. Saving affects the next eligible capture, never in-flight timing or listening/review authority ([bounds and complete operation](voice-and-audio.md#speech-capture-timing)).

Use `get settings.speech-audio.input.components` or `status settings.speech-audio.input.components` to inspect saved, desired and effective selection. `set settings.speech-audio.input.components to windows-activated-v1 WindowsManaged CaptureLifetime` opens review, not an immediate save. Complete the same original-channel operation with `confirm settings.speech-audio.input.components` or `cancel settings.speech-audio.input.components` ([parser](../src/Kora.Application/Configuration/SpeechInputCommand.cs)).

Two tuples are confirmable: `windows-activated-v1 WindowsManaged CaptureLifetime` and, once its speech data is downloaded and the assistant name is Kora, the wake word `pocketsphinx-5-1-1-en-us-cpu-v1 Cpu CaptureLifetime`. Old unsupported intent is not silently replaced. Confirmation joins owned runtime retirement before cutover, without enabling listening, downloading or opening capture ([wake word](voice-and-audio.md#wake-word)).

`compare speech input` opens the distinct local setup-comparison review; `test speech comparison` explicitly confirms its disclosed microphone use, and `cancel speech comparison` cancels/joins and discards results. Calibration phrases never enter these command routes. Production comparison capabilities are currently unavailable; no installed profile is assumed qualified ([interaction, safety and limits](voice-and-audio.md#local-speech-setup-comparison)).

## Exact input-device preference

Typed input and **activated** voice use:

- **list input settings** — metadata-only discovery with the existing
  five-second single-flight deadline;
- **get settings.speech-audio.input.device** — recorded desired/effective choice, source,
  metadata/call revisions, availability/readiness and recovery;
- **set settings.speech-audio.input.device to {exact listed endpoint ID}** — preference only;
- **reset settings.speech-audio.input.device** — explicitly selects `system-default` (System).

The configured-name prefix is supported. Option grammar is case-insensitive;
endpoint IDs are exact and case-sensitive. Friendly names, indices, fuzzy
targeting and natural-language aliases are not selectors. Duplicate friendly
names are distinct IDs. System follows the Windows multimedia default;
unavailable pins remain pinned. Complete versioned JSON results are at most
64 KiB; original commands are at most 1,024 UTF-8 bytes without controls.
Oversize results are rejected, not partially presented.

These routes share the native Settings/tray/recovery-card preference workflow.
Selection/reset never enables listening, grants consent/permission, tests audio
or changes model/OS settings. Changed selection closes stale input; manual
disablement and recovery holds remain closed. Protected/unknown calls reject
original voice mutations; stale metadata, unknown ownership/privacy/permission,
pending questions/approvals and failures require a new explicit operation.
Terminal audit failure may follow a file replacement: inspect before retrying,
not automatic rollback/replay. There is no model tool or pending-question bridge.

## Explicit local clipboard preview

These exact commands use the local clipboard preview workflow without a model:

- **preview clipboard** / **preview the clipboard** / **snapshot clipboard** - Require a clipboard read grant, then read one fresh bounded Unicode plain-text snapshot and open its immutable native preview
- **explain clipboard** / **explain the clipboard** - Review the immutable snapshot in its native preview; inference requires a separate confirmation and clipboard tool permission
- **reuse clipboard snapshot {exact snapshot ID}** - Reopen/select that same snapshot only; never reread or silently substitute changed clipboard text
- **clear clipboard preview** / **revoke clipboard snapshot** - Discard Kora's snapshot and preview, not the Windows clipboard

Before any fresh read, the [host read workflow](../src/Kora.Application/Context/ClipboardReadWorkflow.cs)
validates a clipboard read grant. The native permission question offers Once,
This session and Always; Cancel question denies without reading. Original input,
built-in tool status and model-generated requests do not replace permission.
A read grant does not authorize explanation; model use retains its separate
grant and exact-snapshot confirmation.

**clipboard snapshot status {snapshot-id}** reports only whether that exact
currently admitted immutable snapshot is present, its host snapshot ID and its
existing UTF-8 byte count. **clipboard snapshot help** shows syntax without
revealing the current ID. These commands require single ASCII spaces; status
requires a nonempty lowercase `D` GUID (`xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx`), without
braces, punctuation repair, extra arguments or trailing whitespace. Command
words are case-insensitive. Voice requires the current assistant-name prefix.
Malformed reserved `clipboard snapshot` input is rejected locally before
questions, approvals or model routing.

Status is transcript-only, with no automatic speech or response/pending-panel
replacement. Missing, replaced, revoked or ineligible snapshots are explicitly
unavailable, not an empty-clipboard claim. Status never reads or refreshes the
system clipboard, reuses/revokes a snapshot, extends review lifetime, or admits
source use. No source text, excerpt, fingerprint, capture time, native read
version, source ID or inferred sensitivity is reported.

Configured-name prefixes and the normal exact-command case/punctuation rules
apply to the older preview/reuse/revoke commands. The preview shows the host source/snapshot IDs, `CF_UNICODETEXT` format,
read version, capture time and exact UTF-8 byte count. Its **Reuse this exact
snapshot ID** button uses the displayed ID; **Revoke and clear**, closing the
preview, cancel, privacy/ownership loss, call-policy change and host exit clear
or suppress it. A new capture replaces the prior selection with a new ID.

For **Literal Find**, focus the already captured clipboard preview and say **Kora, find text exact literal**, **Kora, find next match**, **Kora, find previous match** or **Kora, clear find**, using your configured assistant name ([grammar](../src/Kora.Core/Context/LiteralFindVoiceCommand.cs)).

Native **Find first / Find next / Find previous / Clear literal Find** remain available; neither route rereads the clipboard, reuses/revokes a snapshot or renews activity ([clipboard Find](../src/Kora/ClipboardPreviewView.Find.cs)). Voice reads back only the operation and focused-surface scope; the literal is never spoken, logged, retained in history/transcripts or sent to a model.
Missing or ambiguous focus, changed source or unavailable speech/privacy/call/ownership admission refuses Find ([voice boundary](../src/Kora.Application/ViewModels/MainViewModel.LiteralFindVoice.cs)).

Exact case/spaces, one-line strict Unicode, 256 UTF-16 / 512 UTF-8 limits and visible invalid-input rejection apply. See [native clipboard Find](windows-and-tray.md#local-clipboard-preview) and its [contract](../Design/Security_Data_Flows.md#delivered-r07-local-clipboard-preview---2026-10-07).

The whole text must fit 256 KiB UTF-8, with valid paired Unicode surrogates.
Empty, unsupported, oversize, busy, denied, changed-version and malformed
reads are explicit; there is no truncation, queued retry, background watcher,
URL fetch, HTML/image/file capture, clipboard write, history or persistence.
Whitespace and line endings are preserved. Text is untrusted and may contain
secrets; preview/reuse is neither execution authority nor transmission approval.
For explanation, review the complete snapshot, check **I reviewed this exact text
and confirm one local-only explanation**, then choose **Review and explain locally**.
The permission question supports denial, **Once**, **This session** or **Always**.
You are responsible for sensitive text you place in the clipboard; Kora does not
classify or scan it. A reusable tool grant never replaces each snapshot's separate
model confirmation. Session grants apply to the active clipboard explanation
session; Always grants can be revoked through the existing grant controls.

To ask a new question about the same capture, expand **Ask a question about this
same snapshot** in the preview. Type your original question, choose **Review
question and same snapshot**, read the complete question/source and LocalOnly
destination, then separately confirm and choose **Ask locally using this same
snapshot**. The first explanation's confirmation is not reused. Only this
question and the exact capture are sent to the qualified local model, with no
tools, previous answer or history. Editing or cancellation retires the review;
**Cancel clipboard question** waits for owned work to finish. Nothing is
recaptured, saved or spoken, and the original 15-minute source expiry is unchanged.
Original questions are rejected whole if empty, malformed, credential-like or
over 4096 UTF-16 characters / 16384 UTF-8 bytes. The full model-envelope limit
below still applies; source evidence is not scanned or truncated.

With that exact preview open, say **Kora, clipboard question \<original question\>**
to fill the same native full question/source review. The body remains literal,
memory-only text; it is never spoken or logged. Then say **Kora, clipboard
question review**, inspect the full native question and source, and separately
say **Kora, clipboard question confirm** for one LocalOnly use. **Kora,
clipboard question cancel** retires the review and joins owned work
([voice route](../src/Kora.Application/ViewModels/MainViewModel.Clipboard.cs),
[native review](../src/Kora/ClipboardPreviewView.Question.cs)).

The spoken readback names the exact capture, destination, expiry and one-use
scope, not the private source or question body. Unavailable or forbidden speech,
protected calls without spoken-approval permission, editing, source replacement,
privacy or ownership changes refuse confirmation. Tool permission remains
separate; there is no automatic recapture, hosted fallback or spoken answer
([admission](../src/Kora.Application/ViewModels/MainViewModel.Clipboard.cs)).

A qualified local runtime is required. The exact complete envelope must fit
32768 UTF-8 bytes without truncation; review expires 15 minutes after capture,
and each model envelope lasts at most 15 seconds. The genuine answer appears only
in that snapshot's native preview after terminal task evidence. It is not saved,
spoken, added to conversation history or sent to hosted/bootstrap fallback.
Unavailable runtimes and denied, expired or changed authority produce explicit
outcomes rather than a synthetic explanation.
See [privacy](privacy-safety-and-logs.md#clipboard-snapshots).
