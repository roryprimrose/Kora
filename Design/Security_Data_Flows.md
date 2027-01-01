# Security and Data Flows

## Native history retry boundaries

Retry is fresh native original-user intent, not historical execution authority.
The optional retry choice on an ordinary, settled, nonconsequential failed
native message holds only model and option IDs and the existing opaque
account-bound model digest. It lives and expires with that private message,
not in logs, credentials, permissions or grants. Missing metadata stays absent
on prior records. Only the current failed tail with no later command can use
the one-click same-model route. It has no tool access; session policy, exact
provider resolution, current admission and hosted transmission checks still apply.
Retry uses the original body; Edit uses the exact separately reviewed replacement.
Both validate the original record and active cutoff in the consolidated transaction,
compare message/path/Kora-entry heads and retain one new intent plus immutable
lineage and typed audit. An existing commit is inspection-only, never a second
physical dispatch. Accepted failures retain their new path; uncertain readback
holds the exact attempt without automatic rollback or resubmission.

**Retry ahead of a paused queue** changes placement only. It uses the existing
reviewed Retry with the current model, not the one-click original-model route
or an ordinary suffix cut. Only an exact dispatched `TimedOut` message with a
matching complete `NoConsequentialDispatch` settlement can be superseded.
An Unknown reply, a missing settlement, a later command or a different
completed message cannot enter this route. The caller retains its private
lane, ownership, model, permission and transmission checks. The store verifies
the original, every ordered later active request and task, generation, run,
path head and admission again in the transaction. Only still-waiting intents
or confirmed never-dispatched expiries can remain in that tail. A changed
review or full physical history refuses without evicting anything.

The accepted attempt appends one new physical message with backward lineage.
Only the timeout leaves the active path. The link freezes the ordered tail
identities and individual reviewed revisions, not just their sum. An already
expired row never becomes waiting; later expiry, cancellation, recovery and
an explicitly resumed execution do not invalidate the earlier reviewed path.
Retry uses only eligible context preceding its original. Physically earlier
waiting prompts cannot use a later retry as earlier context. For unread output
only, the retry ranks at its source so acknowledging that answer cannot mask
a waiting answer that arrives later. Success or failure does not resume
waiting messages, reset deadlines or reissue an accepted attempt. After
restart, normal interruption and dispatch recovery apply; a duplicate receipt
is not a second send.

Complete settlement is issued only by the exact resource owner after every owned
provider/callback/binding joins. Read-only source-validation leases survive
physical I/O closure until the final authority check and terminal retention;
execution stays closed throughout. The stored fact is historical occupancy evidence,
not a live token after restart. For ordinary queue admission and automatic retention, only
exact verified nonconsequential Unknown attempts retired by an admitted cut
become nonblocking. Original task states and audit remain truthful. Active-path
lookup does not hydrate inactive message bodies.

For [explicit Done, Restore and reviewed deletion](Decision_Register.md#manage-historical-conversations-and-stop-on-mark-done---2026-12-29),
an active-path terminal conversation message with an Unknown task needs no retry
cut when its authenticated settlement proves complete join and no consequential
dispatch. Verify the original request, session, task, execution, run, message
generation and terminal revision. A later generation must still contain that
exact message on the same session's active path. The advisory check grants no
authority: recheck all holds and current admission at the guarded commit.
For an unsettled turn, schema 30 records the exact submitted request, task,
generation and run, then its admitted execution. A known timeout or cancellation
can end local ownership without resolving the provider outcome. A system restart
can similarly close the local owner of a dispatched native Copilot turn while
retaining Unknown / ProviderOutcome. These limited management exceptions need
the matching operational closure, a different recorded run, and no disqualifying
activity. Neither is a physical join, permission to retry or proof of an external
outcome. Tool invocations, grants, admissions and unexpected operations disqualify
the exception. A real settlement remains separately required for retry of a
dispatched turn; Unknown is not relabelled as a timeout.

The migration from schema 29 creates no recovery bindings for prior messages.
Older Unknown work without operational proof stays on hold. Previously recorded
settlements, session model choices, queued requests, and original evidence are
not rewritten. The binding and any withdrawal share the corresponding host
transaction with its required audit. A digest in the evidence protects against
rollback and deletion; neither audit actions nor their order grant permission.
Live recovery bindings refer only to tasks already protected from audit
expiry (intent, dispatch or Unknown). A missing required commitment fails
storage integrity, while expiry of an unrelated prefix cannot change recovery.

Before a consequential tool effect, the [recovery store](../src/Kora.Core/Storage/IConversationRecoveryStore.cs)
requires the exact live execution, current run, Active generation and dispatched
task. It commits a possible-effect marker and required evidence before the
operation. Missing proof, cancellation, withdrawal or an unconfirmed write must
prevent the effect. The marker does not assert that an effect succeeded. It
prevents recovery from treating the turn as clean and rejects a contradictory
nonconsequential settlement even if the process survives. A stored notification
records the same possible-effect state in its own transaction. A grant, a
read-only dispatch or a review alone blocks the unsettled recovery exception
but is not evidence of a consequential effect; a genuine joined, clean proof
can still settle such a turn.

For a **different native message** following an unconfirmed Copilot reply,
automatically inspect the exact private Active session, lane and host resource
ownership. Require an empty lane and no manual hold. Check all durable peers
and questions, not just the visible page. Each blocking peer must be that
verified recovered reply or an exact joined, nonconsequential unconfirmed
Copilot reply. Reject matching prompts (including case and whitespace changes)
and recheck the durable set at acceptance and before dispatch. Only a fresh
independent submission records its exact peer identities in the same transaction.
Previously queued messages have no such binding, remain in their own session
and cannot inherit that decision. Only an explicit new submission
may release the empty lane's own failure pause. Keep the old prompt out of
automatic context, preserve its Unknown audit and retain the normal model,
permission and transmission checks. No retry, replay or background cleanup.

Explicit lifecycle changes may close questions from finished tasks and withdraw
a pending host Details offer. Recheck that no pending question survives at commit.
Reviewed deletion inventories leftover questions without answering them.
Live work, unrelated Unknowns, missing or conflicting proof
and uncertain effects still block. Neither elapsed time nor an empty running
list is evidence of settlement.

Native Mark done pins the session, control revision, running lease and waiting
set before acting. Hold dispatch, use the audited cancellation paths and join
the actual running work before cancelling the captured waiting originals.
Every cancellation requires its own terminal readback. Changed sources or
partial failure do not authorize Done or imply rollback.

Fresh repeat-effect review derives from the trusted database retry root and its
invocation descendants, not a model field or caller-settable proposal flag.
Consumption and dispatch independently reject stripped restrictions and old
Always/session/Approve-all/model-safe admission. Current matching resources may
be covered by the new attempt's own fresh script review; Never and hard denials
still win.

Legacy dispatched timeouts cannot acquire fabricated joins or effect receipts.
The existing NeverDispatched ordinary expiry is a separate supported source.
Details/Audit remain passive inspection, not promised reconciliation or renewed
retention, consent, source-use permission or execution.

## Exact pending model-action presence activation

The legacy model-action proposal target, presence review gesture and native/voice
review commands are retired ([presence contract](Ambient_UI.md#exact-pending-model-action-attention),
[response surface](../src/Kora/ResponseWindow.axaml)).

The fallback reasoner and named action/question/grant/settings-filter tree
perform no task, thinking status, speech or send on rejecting entry. Existing
`Preferences/model-approvals.json` is ignored without read/import/conversion,
write or deletion; valid and malformed old files cannot create exact grants
([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs),
[startup regressions](../tests/Kora.Windows.IntegrationTests/DesktopBootstrapIntegrationTests.cs)).

Modern session routing, exact operation grants and session permission levels
retain their own authority and retention boundaries
([session route](../src/Kora.Application/ViewModels/MainViewModel.SessionRouting.cs),
[grant contract](../src/Kora.Core/Storage/IExactGrantStore.cs),
[session policy](Session_Permission_Levels.md)).

## Private retained attachment metadata search boundary

The [retained catalogue](File_And_Folder_Ingestion.md#delivered-retained-attachment-metadata-catalogue---2026-10-11) exposes bounded metadata Browse/exact-session navigation and meaningful lifecycle/type/copy-status/byte filters, not engineering source/profile/revision/digest queries. Selected displayed-text Find remains volatile and inert.

Internal source identity, complete row/audit-prefix validation, keyed continuations and exact retained-copy verification remain mandatory. Query edits/source/privacy closure retire observations and late callbacks; metadata matching is not file-read, model-source-use, egress or execution authority.

Revocation remains bound to its originating inspection lifetime and exact body view. Delayed notifications cannot cancel a newer independent admitted inspection. Removed/Held/Unavailable copies never acquire content authority through a query or display field.

Held and Confirmed come from the slot's typed [publication state](File_And_Folder_Ingestion.md#attachment-publication-state), cross-checked against the exact row and its own writer task. Security audit is a historical record: it is appended with each state transition and checked only for integrity and rollback, never read to grant or deny disclosure, replacement, removal or recovery. The schema 31 upgrade classifies existing slots without audit outcomes or body bytes and never backfills audit history.

## Work observation and live request navigation boundary

The separate All work UI is retired, not its independently consumed
[bounded observation service](../src/Kora.Application/Hosting/SessionWorkspaceService.WorkOverview.cs).
Its source/epoch/query validation, byte bounds, explicit omissions and unavailable
observations remain authoritative; an empty page is not an all-clear.

The Sessions request indicator uses original live question/approval owners,
not retained metadata as answer authority. A deliberate click or original typed/
current-name-activated `open next request` captures one exact target before
dispatch. Selection, input, access, ownership, expiry or request replacement
retires it without choosing a different question. Switching never answers,
approves, starts audio or bypasses the original full review/authentication/channel
checks. Conversation names and reason labels stay in admitted private UI; prompt
bodies do not enter indicators, diagnostics or automatic speech.

Expanded Sessions content search is a separate transient, local read of admitted
retained user/model-answer bodies and command/title/body fields. It excludes
unsent text, permission decisions, audit, diagnostics and unavailable Marker
replies. Source/private changes retire late results. Search conveys no model,
network, execution, approval or retention authority.

## Owned definition metadata navigation boundary

The [owned editor inventory](../docs/instruction-editor.md#search-observed-owned-metadata) projects only admitted existing per-kind bounded filenames and coherent catalogue metadata. Names/queries are private user metadata, never content-free audit labels, paths or authority.
List/Refresh retains existing native source/session/host admission and reconciliation; search/filter/page operations perform no source I/O, activation, preference write, model/network call or watcher restart. Body/description/attribution/full paths never enter the row projection, logs, Activity tags or Baggage.
Selected rows bind original kind/canonical filename/source-qualified artifact ID/digest/native revision plus catalogue and private ownership epoch. Actual Inspect repeats admission and native exact readback, refusing stale/changed/replaced/disappeared choices without showing a newer same-name revision.
Unknown/unmapped/unrevisioned state is never enabled by inference. Reload failure removes availability and labels historical observations unavailable; private closure clears metadata and text and fences late callbacks. Dirty drafts are not implicitly discarded by metadata changes. This is no profile/bundled-as-owned reader, writer or model-tool extension.

## Native admitted Detail literal Find boundary

The [Detail Find contract](Information_Display.md#native-admitted-text-literal-find) operates only on the frozen in-memory text already admitted into an open viewer, including original USER and a separate already-displayed typed HOST target. It calls the shared snapshot literal policy; it never resolves another record, reads storage/source/clipboard, queries a model/provider or changes admission.
Queries and one exact match are volatile presentation only: no persistence, logging, export, clipboard transfer, egress, audit-body data or new schema. Existing trusted admission/revocation remains authoritative; every Find gesture and final match/focus publication fails closed on source/private loss or closed/replaced content. Cancel/Clear release navigation state; closure releases private presentation, without managed-memory zeroization or qualification claims. Existing independently admitted copy policy remains unchanged and retained conversation copy is blocked.

Activated [Literal Find voice](../src/Kora.Application/ViewModels/MainViewModel.LiteralFindVoice.cs) binds one focused, visible native target in the same host. A content-free scope/operation readback precedes the unchanged native reveal route; privacy, call policy, host ownership, source, binding and focus are revalidated across awaits. Missing/ambiguous/revoked targets refuse without fallback. Search text is never admitted to conversation history, transcript display, diagnostics, audit payloads, model input or speech; typed voice-channel request/terminal audit records carry only fixed operation/target/reason fields.

## Exact-session conversation retention boundary

The [ordinary submitted-turn queue](Work_Management.md#ordinary-submitted-conversation-turns)
stores actual original request/task history, not unsent drafts or renewed
authority. Pending turns hold no runtime lease, grant or provider transmission.
Original provider/profile, serialized body/context, reviewed sources and input
channel stay bound to their admission; dispatch repeats the existing source,
session, privacy, qualification, consent and expiry fences. A later setting or
foreground selection cannot retarget them. Original context expiry is never
extended to the queue's longer maximum. Exact pending cancellation and
held/resume controls use trusted typed audit; the ledger atomically enforces
FIFO and one dispatched conversation task, while the runtime remains the sole
resource allocator. Failure/Unknown/source withdrawal holds or denies work,
and restart never replays it. Deferred activities link captured admission
context without content, secrets or identity in baggage.

An explicit `ask this conversation <original body>` request uses the [existing native presenter owner](../src/Kora/SessionsPresentationOwner.Foreground.cs), not provider/input identifiers or cached selection. Its [one-use source-bound review](../src/Kora.Application/Hosting/SessionRequestCommandService.cs) preserves original voice/UI lineage and validates exact target/currentness through retention and model consumption. It confers no earlier-history, memory or instruction-source permission and never rewrites unsent input.

The [ordinary resource boundary](Work_Management.md#ordinary-session-resource-allocation-implementation) retains original request/channel/context and existing per-task tool/question/egress authority. Only the [host allocator's live issued-lease table](../src/Kora.Application/Dependencies/RuntimeResourceAllocator.cs) confers allocation authority; constructing a qualification record or lease-shaped value cannot consume budget or release another owner's resources. Expiry/revocation/profile/runtime changes close dispatch and answer publication. Unknown physical identity remains globally exclusive; failed physical joins quarantine affected resources. Resource audit contains host turn identity and fixed outcomes, never source text or provider/account details.

Once an existing live adapter continuation observes withdrawn authority or a
validation failure, the [original turn](../src/Kora.Application/Dependencies/ModelTurn.cs)
is permanently retired. Previously published provisional output becomes stale;
later recovery of the external authority cannot renew that turn's progress,
tools or final answer. Retirement does not claim cancellation or physical
termination: the existing resource owner still joins or quarantines the
original provider. Other turns and subsequent explicit admissions retain their
existing policy. [Controlled-barrier regressions](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.Streaming.cs)
exercise authority withdrawal, late callbacks and recovery without a real provider.

The [native conversation foundation](Interaction_And_Sessions.md#delivered-exact-session-conversationcomposer-foundation--2026-10-12)
stores exact explicitly submitted user content in the private session authority. Unsent input is saved only when its conversation view closes or Kora exits, in the same session's private store and retention; credential-like text is refused rather than saved. Opening an Active conversation restores it. While Done, only the [exact carried input](Decision_Register.md#keep-unsent-text-through-done-and-restore---2026-12-27) can be saved at close. A Done read grants no draft-write authority.
The 100-message session bound is not an aggregate storage quota. Nothing silently evicts unexpired content or required audit ([unsent input](../src/Kora/SessionsViewModel.Unsent.cs), [read-only recovery](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs)).

Frozen body/source and fresh task intent share one physical COMMIT with typed
requested/terminal audit and content digests; raw bodies are not audit/log/tag/
baggage/preference/Work/AllWork fields. Explicit native input, exact generation/
revision, ownership/privacy/call/control and final commit fences fail closed.
The configured provider-neutral admission consumer preserves unavailable
outcomes without fallback, HTTP, authentication or hosted egress. A separately
qualified local turn may use only the existing host-owned single-use execution
and read-only registry callbacks. Exact consumer source/private lifetime and
session metadata are revalidated around model/tool continuations, alongside
existing owner/issuer/task/generation/context/policy/qualification/quiescence
fences. Raw model text cannot select a handler, approve, grant or become USER.
Only a strict bounded answer-only final result with the original host provenance
may be atomically retained as ASSISTANT with the original terminal task and typed
audit. Readback/source/cancellation uncertainty cannot become answer publication
or automatic retry. Production qualification remains unchanged and unavailable.

Saved data is never replay/approval/source-use authority. Passive read/Done
inspection does not renew activity or trigger cleanup; private/source closure
revokes draft/page callbacks. Disposition/retention inventory actual cells,
free pages and committed journal with existing Unknown-work and uninventoried
copy holds. Required audit remains content-minimised and independently
retained; disk/write/receipt failures cannot become an unaudited success.
Optional versioned assistant data shares the existing original message cell,
audit digest, complete-page byte limit and disposition/retention/copy inventory.
The v11-to-v12 conversation migration raises only the message revision limit
from two to three; it preserves the 32,768-byte payload limit, original content
and audit bytes. Legacy schema validation retains that same payload bound.
Desktop workspace access is denied until the constructed main view model is
explicitly bound. Binding and disposal invalidate prior control revisions;
binding does not bypass ownership, call protection or privacy-closure gates.
Legacy canonical payloads remain unchanged; unknown/malformed/foreign response
provenance is rejected. USER/HOST lexical search and original-text reuse do not
search or promote assistant output. Private native details show it separately
without adding source-copy/export authority.

The bounded native composer uses shared Core local structural credential-like
checks, not a model, network call or entropy-based DLP. Detected or malformed
structured candidates are rejected before body writes/admission; accepted
Unicode/text stays exact. Required rejection audit is content-free with a fixed
reason, no candidate/excerpt/body digest. No Save anyway or silent redaction.
Known placeholders/references are inert; arbitrary secrets and undeclared
formats may be missed. The general never-credentials-in-history requirement
and broader product screening/redaction direction are unchanged.

### Kora chat entries (W9 storage foundation)

Kora's reply to a command typed in a chat ([W9](Decision_Register.md#simplified-session-chat-workbench---2026-11-27))
is retained as a separate [Kora chat entry](../src/Kora.Core/Conversation/KoraConversationEntry.cs),
never as a conversation message, so it cannot enter the model-turn queue, dispatch, handoff,
answer review or search. A [pre-execution admission](../src/Kora.Core/Conversation/KoraEntryAdmission.cs)
captures the exact Active session, generation, metadata revision, message position and
original LocalUi or activated-voice command, and refuses a full chat (200 entries) before the command runs.
Retention requires the same session generation and never retargets. Only replies to
matched built-in commands keep their title/body; any other command, or a reply that
fails credential screening or size limits, keeps a fixed content-free marker.
Command, title and body pass the shared credential screening before any write.
In the [chat](../src/Kora/SessionsViewModel.KoraEntries.cs), text starting with `/` or
the assistant name runs through the ordinary typed-command path
([capture](../src/Kora.Application/ViewModels/MainViewModel.ChatCommands.cs)); unrecognized
assistant-name text is sent to that chat as an ordinary message instead of destination routing.
The [Windows store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.KoraEntries.cs)
binds each row to a content-free `conversation.kora-entry` requested/terminal audit with a
payload digest, validates structure and audit binding on open and digests on read, and
removes entries with the session's other conversation content on disposition or
retention purge. Entries are session history: they are not audit or diagnostic data,
renew no authority and are never offered as model context.

### New-only automatic title boundary

The current metadata source and exact name revision identify a new automatic
placeholder or interim name. Neither display text nor historical audit actions
authorize replacement. Migration protects old names and grants no reusable
control area or original-dispatch source. Explicit manual names are protected.
Missing or conflicting required evidence still fails storage validation.

Optional title suffixes use the same already-admitted model request, provider,
profile, input and existing permission checks. Their request-specific framing
token and plain bounded proposal are untrusted data, never session, tool or
egress authority. Recognized footer errors discard only optional metadata;
native transport failures are not recovered into success. Complete raw escaped
input, output and conversation-cell limits remain unchanged. No recognized
footer is streamed, spoken, logged or retained as answer text. Titles and
proposals remain only in the private session store; audit uses fixed actions and
digests, never prompt or title content.

Automatic writes revalidate exact active generation, metadata phase/revision,
private control and their original source at physical commit. Generated titles
also require the exact canonical successful retained answer. Manual naming,
supersession, Done/delete, privacy and instruction-source revocation win over
late proposals. Reading an eligible new chat may apply a retained proposal, but
never calls a model.

Offering entries as reviewed KORA history context is deferred. A design review found
that only ordinary Help and Version replies would qualify: task progress, power status
and model status replies can carry raw exception or diagnostic text, and the product rule
excludes diagnostic, audit and permission-grant replies. Any future admission must
classify the reply from the built-in action that actually executed (never by rematching
the retained command text), revalidate each exact entry at every existing submission and
handoff check, record ordered Kora lineage in a new submitted-context version without
changing the bytes of existing audited payloads, and persist eligibility in the entry
payload (absent means excluded) rather than changing the table schema.

## Expired ordinary-text fresh-review boundary

The separate [expired ordinary-text fresh-review operation](Work_Management.md#fresh-review-of-expired-ordinary-local-text)
admits only host-classified local tool-free bare text with exact pre-dispatch expiry
message/task evidence. It does not derive no-effect or resource-join claims from a
terminal task status. A new native confirmation is a new intent/channel/context and
normal FIFO transaction, with historical original-channel attribution retained
separately. It cannot replay an identity, restore an old deadline, implicitly consume
instructions/evidence/memory/grants or launder a retained voice operation as continued
voice authority. Legacy/unclassified and specialized sources are unavailable, not
reinterpreted. [Source validation](../src/Kora.Core/Conversation/ExpiredOrdinaryRequestSource.cs)
and the [fresh transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Conversation.cs)
preserve the original rows, typed audit, independent retention and unavailable
qualification boundaries.

## Explicit expanded-prompt retention boundary

An owned-v2 parameter preview may be retained only after a separate original native exact-session confirmation. Preview/nonpersisting Use are not retention consent. The whole current expansion enters the existing conversation screening/store/admission path once as USER text, without hidden template/value/source-path persistence, prompt-source task authority or double admission.
Exact target/source/private/preview epochs remain eligible at physical COMMIT after repeated native source validation; this is not global filesystem/SQLite atomicity. Unknown completion is held for exact receipt inspection, with no replay or rollback claims. Existing reject-only credential limitations, independent saved drafts, retention/migration/copy gates and unavailable provider/egress boundaries remain unchanged.

## Exact-session provider policy boundary

The [explicit native same-session switch](Decision_Register.md#native-model-selection-confirms-this-chats-online-processing---2026-12-13)
may authorize online processing over a seeded default through deliberate
original-user model-row activation or detail-view **Apply** on the exact chat.
That native selection supplies the processing decision without another prompt;
voice and typed changes retain original-channel review and separate confirmation.
It admits future bounded eligible USER history, not local/unknown ASSISTANT
answers or protected sources. The processing decision is separate from copyable
desired overrides and commits with the exact model under the same authoritative
profile revision, audit, readback and uncertainty hold. Selection sends no
conversation content and changes no global preference.

An admitted turn retains its immutable effective profile and separate live policy
anchor. Later desired-choice revisions are not revocation; current account/model
binding, private control, session generation, permissions, source and nonheld
store state still are authority. Captured Copilot validation requires a host-issued
context with the actual admitted profile and live host validator, never a caller's
arbitrary tuple. Unknown mode and independently imposed policy remain closed.

[Sparse durable session overrides](Model_Providers_Memory_And_Knowledge.md#session-overrides-and-effective-resolution) are desired configuration, not authentication, adapter, generation, egress or resource authority. Exact native/typed/current-name activated review requires original local-user input, current private owning host, eligible exact session/generation, policy/app revision and unchanged catalogue/account/model binding.

The consolidated SQLite lease owns the [session model change](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ProviderProfiles.cs).
Schema 29 records a required operational publication state even for revision
zero (inherit the chat's captured defaults). The first transaction records the
exact pending task, generation and prior revision with requested audit. The
second persists a separate staged choice with its requested commitment. Only
after exact readback does the third publish model and processing together,
clear the stage, succeed the task and append terminal audit atomically. Every
commit rechecks admission. A pending phase holds use across restart, including
when no override ever existed. A failed completion readback does not certify
rollback or authorize retry. Disposition and retention inventory and remove
these rows with the chat, not device preferences, audit or independent grants.

#### Current authority and legacy model saves

Audit is historical evidence only, not a way to resolve current permissions.
The [v28 to v29 migration](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.CurrentAuthority.cs)
does not replay events or rewrite historical bytes. Original dispatches require
their exact current task, typed source, run and generation. Host-control reuse
requires a stored area and the ordinary lifecycle and scoped-authority checks.
Absence of a legacy source or area never enables reuse. Independently, required
evidence writes, chain, anchor, row digests, coverage and anti-rollback checks
remain mandatory. Broken integrity closes storage; it is not a policy decision.
Original dispatch and reusable host-control provenance do not pin otherwise
expirable audit records. Operational bindings and dispatch events remain
verifiable after a legal prefix prune; a missing record above the verified
anchor is not expiry.

Since schema 9 the supported profile writer first committed a fresh,
invocation-free local UI or activated voice task in the existing session.
It never dispatched that task. Only terminal publication could succeed it.
An unfinished save therefore leaves an intent, an interrupted intent after
recovery, or a denied root after loss of admission. Done, restore and archive
retain those tasks; purge removes the choice with them. Migration checks the
complete operational ledger across runs and generations, not a page, last
message or a count of successes. Exact conversation, queue and version-wait
owners cannot be those profile tasks. Legacy task imports can lack run IDs.
Counts can expose impossible coverage but never establish completion.

The old format did not record the operation kind on the task or distinguish
staged and published bytes on the profile. An unrelated interrupted control
can therefore leave the result uncertain, even for an unchanged choice. Only
affected chats retain a visible choice on hold for a fresh explicit native
pick. Deliberately choosing an eligible online model in that picker also
authorizes eligible history from this chat when the host allows it; no
separate history prompt or prior on-device pick is required. This fresh
decision never inherits a provisional processing permission and does not
remove per-send checks. No ordinary write, copy, upgrade or reset may turn
that hold into consent. A missing required v29
state, invalid ledger or corrupt binding is a storage failure instead. This
proof applies to supported host writers, not arbitrary imported databases
or coordinated same-user rewrites of the underlying files.

Ordinary choices keep their exact sparse overrides and captured baseline,
including an embedded whole-chat reset baseline in preference to the original.
Captured unset remains unset. Existing baseline migration still requires
confirmed preferences. Controls without a model baseline do not acquire one
from live settings. Each send independently revalidates provider, account,
session, task, permission and disclosure policy; a model choice is not a grant.

Provider-neutral admission captures the immutable effective tuple and session-policy revision; subsequent edits are future-only. Pre-dispatch private session/task/control and catalogue/account/installation loss refuses without fallback. Production still has no advertised models or qualified auth/adapters; buffered local bootstrap inference, LocalOnly/handoff and independent context/resource ceilings remain unchanged. Trace tags/Baggage carry no selection content, account values, paths or credentials.

The proposed [direct native composer pick](Model_Providers_Memory_And_Knowledge.md#direct-native-composer-pick) ([D11](Decision_Register.md#per-provider-model-selection---2026-12-04-d11)) is the only route that commits without a separate confirmation. It still requires original local-user native input on an exact named session and keeps every fence above, typed requested/terminal audit, save/readback and the terminal receipt. Voice, typed and model-proposed routes keep readback or review and separate confirmation. The delivered [per-model binding](Model_Providers_Memory_And_Knowledge.md#per-model-binding) replaces whole-catalogue revision equality for explicitly saved tuples; account and admission-relevant model changes still make a choice unavailable. Schema-1 saved tuples keep revision equality until the user saves again, and admitted turns still capture the exact catalogue snapshot.

The separately approved [legacy thinking upgrade](Decision_Register.md#supported-on-device-thinking-defaults---2026-12-12)
is not an ordinary model pick. Its original source is a currently presented
private native conversation (`LocalUi`); its audit initiator is `System`, not a
claimed user click or voice command. Only the owner-issued closed schema-2
receipt proof admits the exact same-model Off-to-default transition. The
producer proof and private/presentation/call/source/revision fences remain live
through commit and readback. The session writer forbids processing grants,
service/model/context changes, copying, inherited-field freezing and model
invocation on this classified operation. The audit kind/reason conveys no
authority. Unknown evidence and uncertain writes never retry automatically.

The shared 15-minute model metadata refresh is a purpose-bound private
host-system operation, not native input or a grant. It never supplies inference,
session, egress or permission authority. Same-account metadata updates retain
healthy captured execution leases without resetting their deadlines. A turn
retains its original tuple/catalogue provenance and the model binding captured
at admission. Before provider dispatch the original catalogue fence remains
required; after execution starts, per-send checks reject changed model semantics, accounts,
runtime authority or expiry, without cancelling it merely for unrelated
catalogue/display changes. Background refresh never upgrades saved legacy tuples.

## Explicit hosted question continuation boundary

The [separate explicit hosted clarification operation](Interaction_And_Sessions.md#explicit-hosted-conversational-clarification---2026-10-29) is host-selected Claude-only question authority, not a tool-free or observation request.
Answer submission and stored answers are lower-trust data, never authority. Each Count Tokens/Messages POST is admitted automatically against current exact authority and audited, per the [single-Submit decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27) ([physical admission](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs)).

Exact question/session/task/source generations and live privacy/account/policy authority remain authoritative across reply, review, send and final retention.
Stale/foreign answers and cancellation/expiry/revocation suppress further disclosure and final answer publication ([canonical answer owner](../src/Kora.Application/Hosting/ConversationQuestionContinuation.cs)).
No source/tool/grant transfer or provider enablement is added; actual owned transport/presenter work must join before release ([transport](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Tools.cs)).

## Trusted local event broker boundary

The [native exact-session retention control](Interaction_And_Sessions.md#r12-native-exact-session-retention-controls---2026-10-10) is original-user metadata authority only. One fresh committed intent plus current native/ownership/privacy/call/selection lifetime controls one exact nonremoved session. Atomic generation, displayed clocks/flags and exemption-audit identity comparison prevents stale/ABA review; old grants, stored names, foreign/model/system/stopped context and incoming traces cannot relabel authority.

The hold does not change operation grants, consent, memory/recall or execution. Returning ordinary policy requires a new exact due-date warning/review and confirmation, without clock renewal or foreground cleanup. Trusted typed audit, terminal bookkeeping and exact readback precede success; uncertainty is explicit recovery, not rollback/replay. Passive inspection keeps retention-policy/copy/source/due-hold checks without archive/delete, while the existing private timer retains all resource/copy holds.

The [R18 visual broker](Proactive_Interaction.md#delivered-r18-trusted-local-visual-broker---2026-10-09)
has no model/tool publication or execution API. Only current authoritative
fixed local-version work/question snapshots and verified maintenance cache
can establish source identities. Exact user commands act on host-held IDs/
revisions and original provenance; names, model text, incoming trace headers,
focus or event metadata cannot supply authority. Source lease/cache lock,
session/profile/generation/deadline and native/input/call/privacy/lock/owner
revalidation fail closed.

Fixed summaries and bounded suppression preferences contain no user content,
question text, remote notes, paths or model output. Structured logs contain
counts and fixed exception types only; host identity/audit correlation uses
admitted Activity tags and causal links, never content or Baggage. Required
typed requested/terminal audit, atomic save, exact readback and confirmation
precede visual delivery; uncertain storage cannot fabricate rollback/replay.
Clock rollback holds. Retirement clears owned suppression before deletion
without reversing broker/authority lock order.

Only an already-open native work surface can passively deliver. No focus,
question replacement, voice target, activity renewal, grant consumption,
work effect, ambient wake, model, network, browser or installer results.
Speech is off even under VoiceOnly. Pending foreground questions/approvals
remain intact. Maintenance Check/Open is separate from passive delivery: D9 allows explicit activated-voice review and confirmation, not broker authority ([maintenance voice boundary](../src/Kora.Application/Maintenance/MaintenanceCommands.cs)).

## Deterministic fixed local-version queue boundary

Public diagnostic scheduling/preparation/settings are removed. Exact retained-work inspection/cancellation/removal/clear remains without replay or new authority ([workspace boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.Commands.cs), [compatibility](Work_Management.md#delivered-deterministic-local-version-queue)).

The maintained internal scheduler/store retains original host-issued identities, private admission, FIFO/dependencies, full-row validation, no-replay restart handling and typed requested/terminal audit. Malformed/corrupt/unconfirmed state never falls back to defaults or apparent success ([queue service](../src/Kora.Application/Hosting/SessionQueueService.cs)).

Pending cancellation binds the complete reviewed same-session/current-run set and original provenance to final membership/source/private fences. Revisions/audit/receipt commit atomically; one stale member refuses all. Uncertainty holds without rollback or retry ([contract](Work_Management.md#delivered-atomic-selected-pending-cancellation---2026-10-12)).

Internal configuration compatibility preserves existing saved values and admitted clocks. Retiring its editor never changes captured budgets or grants dispatch ([configuration service](../src/Kora.Application/Configuration/SessionQueueConfigurationService.cs)). Direct version/capability/readiness actions retain their separate exact routes and authority.

Work/All Work are bounded independent observations, not global completeness or physical-stop claims. Names, selection, event/model text and incoming traces cannot supply control authority. Privacy/source loss retires volatile display ([workspace contract](UI_Workspace_And_Windows.md#delivered-authoritative-sessions-work-surface---2026-10-09)).

## Passive Committed Authority Audit Inspection

Native Audit/Logs whole-page raw, dedicated Find and AI question/answer routes
are retired. Normal admitted searches, formatted selected-record details and
exact references remain. Single-record **Copy details...** is a separately
admitted native disclosure, not permission for raw/page copy or file export.
The exact invoked row opens a native confirmation explaining clipboard
replacement and other-app/history/sync exposure. Only its admitted statement,
category, result, local time, source and allowlisted typed technical identifiers
enter a labelled plain-text transfer through the protected atomic clipboard
writer. Arbitrary properties/scopes, raw message templates and private payloads
are excluded. Record/page/filter, access revision and native presentation are
revalidated at final confirmation and immediately before the write; retirement
clears the review. No automatic retries or clipboard clearing/restoration occur.
Generic clipboard routes stay blocked. No model, conversation, file-export or transmission route
is added. Former answer voice phrases remain reserved refusals, not Chat input.
Filter/source/page/read changes, failures, cancellation, private revocation
and closure retire private presentation; late reads cannot restore it.
Diagnostic `SecurityAudit` properties and displayed audit text confer no
authority. The trusted typed commit/correlation distinction is unchanged.
See the [inspection contract](Information_Display.md#delivered-bounded-native-evidence-inspection).

The native inspector's separate **AuthorityAudit** source reads real typed
schema-v3 interaction-store commits through the initialized store's shared
lease, strict current-user ownership and read-only connection. Source authority
comes from that trusted commit path/table and validated serialization, never
a diagnostic `SecurityAudit` property, model output, incoming trace or file
mirror. **Audit**, **All** and **CombinedLog** retain their existing independent
projection/diagnostic meanings. No second writer or audit copying is introduced.

Live ownership/privacy and [original-channel admission](../src/Kora.Core/Diagnostics/EvidenceReadAdmission.cs) are checked before and after queries and before native presentation. Uninvoked original native/typed requests may inspect evidence; activated voice is limited to committed **AuthorityAudit**, never diagnostic Audit/All/Log/CombinedLog, model/tool invocation or automatic speech.

The [audit-history workbench route](../src/Kora/EvidenceWindowController.cs) explicitly displays one application-wide bounded committed snapshot and labels that scope. The selected-session audit route remains bound to its exact session. Closure, input change, minimization and lost presentation clear/cancel and suppress late output; a cancelled waiter does not release a physical read prematurely.

Queries use source-qualified citations and signed query/viewer-session-bound
expiring cursors with immutable sequence/digest ceilings and current
native-file/host-lifetime identity. Corrupt/missing commits, schema drift,
replacement and access failures refuse rather than synthesize trusted outcomes.
Recorded correlation is observation only, not executable identity or approval.
Inspection neither extends meaningful session activity nor changes lifecycle,
tasks, questions, grants, retention or audit outcomes.

The 50-record/64-KiB output and 4,096-row scan bounds remain explicit.
No arbitrary SQL, filesystem selection, export or model evidence tool is
provided. Local consistency checks do not provide externally anchored forensic
tamper resistance; private-profile files remain unencrypted/user-modifiable.
Installed/native acceptance is not established. The
[evidence contract](Information_Display.md#delivered-bounded-native-evidence-inspection)
documents metadata actually committed and unavailable graph/history fields.

Status: canonical security contract, not a claim that every described capability
is enabled. Durable question/exact-authorization services and native grant/
session-policy controls are composed; general script/executable workers and
the complete grant taxonomy remain gated. Controls must be demonstrated before
their associated capability is enabled. See the
[authorization boundary](#r05-authorization-foundation) and
[current delivery inventory](Implementation_Roadmap.md#current-delivery).

Related: [Architecture](Architecture.md), [Extensibility](Extensibility.md), [Acceptance Criteria](Acceptance_Criteria.md).

## Trust Boundaries

Cross-build startup/handoff uses authenticated user-scoped local coordination under [Instance Coordination](Instance_Coordination.md).
No second assistant may capture/dispatch during transfer; takeover approval does not approve code installation, production migrations, or transfer of grants/credentials.

1. User input and captured content are data, not trusted system instructions.
2. Kora's host services enforce policy independently of model decisions.
3. Runtime adapters and bundled code have an explicit installation trust boundary.
4. External MCP servers, connectors, and models are separate processing destinations.
5. Arbitrary executable extensions can have ambient OS access unless actually contained.

The policy protects against accidental overreach and untrusted content influencing tool use.
It does not claim to protect against a compromised Windows account, malicious trusted host code, or administrator-level malware.
The active unlocked Windows session is the baseline trust boundary for deliberately activated voice and UI input; a click is not stronger authentication.
The user chooses whether to enable verbal instructions, which are the default ready interaction mode after required setup/permissions. With that choice, the identity of whoever speaks an activated command is not itself an authorization requirement.
Kora does not claim to secure a computer the user no longer controls, prove that the user is physically at the desk, or authenticate every speaker. Another speaker or indistinguishable external playback is an accepted limitation of enabled voice under this boundary, not by itself a reason to disable hands-free control.
Kora remains responsible for correct intent/target handling, preventing its own output from self-triggering, supported playback discrimination, stale/misdirected approvals, prompt injection, scope expansion, and unintended dispatch.
Optional voice learning/verification adds recognition or privacy confidence, not a guarantee or new authority. Missing speaker verification or system-playback correlation does not impose mandatory UI, push-to-talk, Windows Hello, or blanket voice blocking; explicitly chosen stronger preferences and actual OS/provider checks still apply.
Channel parity, execution-risk classification, and persistent session semantics are canonical in [Human Interaction and Persistent Sessions](Interaction_And_Sessions.md).

### Accepted Controls and Verification Boundary

The design concerns are resolved under the chosen trust model by the following host-enforced requirements, not by authenticating every speaker:

- Resolve exact intent, target, session, resources, and material effects; clarify ambiguity and apply exact grants, session review policy and independently required consequential confirmation.
- Keep question answers, presentation/navigation, grant edits, and action approvals distinct; none substitutes for another.
- Revalidate implementation/dependency digests, invocation, grant scope, source/identity, and current call/policy generation immediately before dispatch.
- Treat documents, webpages, scripts, model/tool output, and historical instructions as untrusted content, never new user intent or authorization.
- Admit only scoped capabilities and approved destinations; keep credentials, protected Kora resources, unrestricted execution, and trusted consent out of model control.
- Preserve deterministic stop/mute/cancel, truthful receipt/unknown outcomes, and no blind replay after timeout/restart.
- Explain which session, operation, and grant permitted an effect, without leaking sensitive data into ordinary diagnostics.
- Under the [session permission-level contract](Session_Permission_Levels.md), disable spoken approval during calls by default without changing grants or levels, and preserve voice-origin settings restrictions independently of output mode. Broader reviewer, provider and physical qualification remains unavailable where reported.

Acceptance of these design choices is not proof of runtime enforcement. Implement and test the associated controls before enabling their capabilities; the bootstrap/full-design boundary remains explicit.
An absence of compulsory speaker authentication is not an unresolved release blocker. Optional learned-voice or verifier claims require their own quality/privacy evidence.

The [bounded playback-volume workflow](User_Configuration.md#delivered-bounded-per-kora-playback-volume-r10)
also consumes the existing persisted audio-control session/generation admission.
Host-held validated 0-100 scalar proposals bind original input, live owner,
unlocked privacy/call/input eligibility and revisions. Requested/terminal audit,
atomic readback and task receipts must confirm before owned gain activates.
Zero and unconfirmed evidence prevent synthesis with full original visual
recovery; raising/resetting never replays output. Only owned Windows speech
instance gain and Kokoro PCM attenuation are changed, never global/system/call
volume, microphone/consent, grants, previews or retention. Invalid saved bytes
are errors, not default authority. This does not qualify acoustic audibility.

The [bounded in-call feedback workflow](User_Configuration.md#delivered-bounded-device-local-in-call-feedback-r10r15)
is device-local response selection, never speech/activation/approval authority.
Active/Suspected alone select Voice/UI/Both ahead of ordinary output; Inherit
restores it. Unknown/invalid call or corrupt/unconfirmed preference state fails
closed with complete visual recovery. Common original-input/audio-session
admission and host-held choices bind session/generation, configuration/call/name/
input revisions and native visible lifetime. Protected original voice set/reset
cannot become UI authority. Required typed audits, atomic save/readback and
committed-intent receipt precede marker confirmation/activation; late failure
retains truthful unavailable recovery across restart, not rollback or retry.
Every privacy, owner, call suppression, mute/zero, capture and native-output
lifetime gate remains independent. No microphone/consent/grant/source/detector
change, synthesis, implicit replay, model settings tool or pending approval/
question answer is admitted. Native/acoustic qualification remains open.

The [bounded output preference workflow](User_Configuration.md#delivered-bounded-exact-output-device-preference-r10)
uses persisted host-resolved audio-control session/generation admission, not
desktop correlation IDs as authority. Exact host-held choices bind original
channel, current host/privacy/call/input eligibility and topology/preference
revisions. Native, typed and activated routes share audited atomic persistence;
unknown/stale/foreign inputs fail closed. This device-local control grants no
approval, question, microphone, provisioning or OS authority. Evidence failure
can follow a committed file: output remains unavailable until explicit recovery,
never an invented rollback, substituted endpoint or automatic retry.

The [device-default response-mode slice](User_Configuration.md#delivered-bounded-device-default-response-mode-r10)
uses that same genuine audio admission and single shared session lease, with
host-held enum choices, original channel, call/preference revisions and audited
atomic readback. VoiceOnly changes presentation policy only: mandatory full
visual warnings/security/questions/approval recovery cannot be hidden, silence
is never approval, and setting input cannot answer an existing exact question.
It grants no capture, consent, effect, provider, OS mixer or model-tool authority.
Failure after a committed preference retains truthful unavailable recovery.

## Data Modes

### Local Only

- Audio, transcription, context processing, and model execution remain local.
- Remote models, remote MCP calls, cloud speech, and automatic remote fallback are blocked.
- Remote destinations advertised by a selected runtime make that runtime unavailable in this mode.
- Installer/model downloads are separate explicit setup operations, not hidden task-time network activity.
- Offline acceptance tests run with network access blocked.

### Remote Enabled

- Remote processing is permitted only for configured destinations and approved content/actions.
- "Remote enabled" is not blanket consent to transmit every available source.
- Model requests, remote tool calls, and their respective outgoing payloads are reviewed separately.
- Audio remains local in the MVP.
- Adding a destination or sensitive context requires a new decision.

The UI always shows the effective processing mode and runtime.

## Wake-Listening Privacy

"Kora" activation is a Slice A1 design requirement and runs locally in both
data modes; production wake remains unavailable. "Kora" is always accepted as
a command prefix alongside a custom name, but the single-keyphrase wake stage
does not detect it for a custom-name profile; see
[Assistant and Activation Name](Activation_Name.md).
Name changes never authenticate a speaker, modify embedded skills/code, expand ambient capture, or bypass output/action policy.
Setup requires explicit microphone/wake-listening consent; once enabled, verbal activation requires no click or keypress.
Distinguish Wake Listening, Awaiting Conversational Reply, Capturing
Command/Reply, Muted, and Unavailable visibly, including when the app is in the
background.

Ambient audio goes only to the local wake detector and a rolling in-memory buffer of at most 2 seconds.
It is not continuously transcribed, logged, persisted, transmitted, or exposed to skills, MCP servers, or model adapters.
Only activated command audio or audio captured during a host-opened bounded
conversational reply turn reaches local transcription. Exclude the wake word,
unrelated pre-activation audio, audio before/after the reply generation, and
known Kora/device playback.
Empty activations expire locally without acquiring clipboard or other context.

The [span-end implementation](Speech_Input.md#span-end-implementation-decision---2026-10-28)
uses a single local keyword-only native search and an original-PCM inclusive
segment end, not a token-start timestamp or a silence estimate. Only the exact
post-name interval opens the existing command recognizer, with no second
microphone. Native logs/dumps are disabled; model/VAD state, pre-roll and
command PCM are volatile. A default-deny live host gate rechecks admission and
known playback before/after native work. Retirement rejects queued audio and
finals permanently, and ownership remains held through actual native joins.
The exact native/data preparation package is admitted separately from capture:
its profile has no qualified names or playback/acoustic evidence, so it cannot
enable ambient capture or qualify device playback exclusion.

The [shared preparation owner](../src/Kora.Windows/Audio/HandsFreeSetupRuntime.cs)
uses the existing reviewed speech-component store and private per-user paths.
Only explicit preparation downloads the compiled catalogue's exact public
source data/notices; it sends no audio, configured name, transcripts or identity.
The native library is bundled application code, not downloaded model data.
Inert verification hashes the complete inventory and holds read-only handles
through readback and mutation retirement; no library/model is loaded or run.
Capture and preparation share exclusive ownership. Cancellation does not
release it until ignoring acquisition/verification work joins; host retirement
rejects new work and waits for the current owner rather than releasing early.
Malformed/foreign saved ownership and changed bytes fail explicitly, preserve
unknown data, and require fresh inspection/review. Prepared data grants no
microphone, inference, session, name or playback authority.

Mute, lock, sign-out, suspend, and app exit close microphone capture and clear buffered audio.
Microphone enumeration is not recording consent; first-run and failure recovery use native mouse-selectable questions under [Interaction Fallback](Interaction_Fallback.md).
Device reconnection cannot reopen capture, and stale pre-failure input cannot approve actions.
Detection of "Kora" is neither authentication nor approval; all commands still pass existing policy and approval checks.
Playback echo rejection must prevent spoken answers and activation cues from becoming user input.

The [source-only retained-playback interruption path](Speech_Input.md#exact-retained-playback-wake-interruption-source-only)
requires independent playback-discriminating wake/command qualification; ordinary
wake readiness cannot admit it. No Windows adapter currently supplies that
capability. Deterministic host capture binds one original foreground playback,
joins microphone resources before the audited stop fence, rejects all other
recognized commands, and never grants general activation or approval evidence.
Failed native release retains ownership rather than admitting replacement input.

The [speech-input contract](Speech_Input.md) keeps wake detection, endpointing,
transcription and optional verification local, with zero hosted speech requests
or billed token/audio-duration usage. Hosted reasoning preferences cannot grant
microphone egress; asset downloads are separate explicit setup. No failure or
hardware/performance choice enables hosted transcription, silently substitutes
an input profile or disables selected speaker protection.

### Microphone Consent and Enablement Matrix

Ongoing voice consent is a saved, explicit Windows-profile/device-local choice,
separate from transient capture enablement, endpoint selection, OS permission,
microphone testing, learning consent, and verification enrollment.
First launch must explain local wake processing, activated transcription, and
the default bounded prefix-free capture after Kora asks a question,
then obtain consent before ongoing capture. Declining or withdrawing that
consent keeps capture closed across restart until renewed explicitly.
The bootstrap now saves explicit ongoing consent and arms PTT only after
eligible startup gates; it does not run a grammar recognizer on ambient audio.
The [bounded native tray recovery](Interaction_Fallback.md#delivered-bounded-r03r09-tray-recovery)
enumerates/selects without capture and uses explicit revision-bound enablement.
The [inline Settings microphone choice](Interaction_Fallback.md#delivered-inline-settings-microphone-choice---2026-11-29)
replaces the former passive recovery card and tray microphone submenu. A choice
commits through the same audited host preference path and is not saved
consent, an R05 answer or enablement authority. Selection and Enable remain
distinct exact native inputs; missing permission/ownership fails closed. No
combined consent/selection/enable or microphone test is admitted.
The [exact microphone command owner](../src/Kora.Application/ViewModels/MainViewModel.MicrophoneVoice.cs) additionally supports status, one listed device, reconfirmation of existing consent and listening-stop recovery, with exact readback, separate input, current device/topology/privacy/ownership/call admission and typed channel audit. The first-ever or withdrawn ongoing-consent grant remains a native click: voice cannot grant absent consent, widen it, select a device or start capture after withdrawal ([persistence boundary](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs), [refusal regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.MicrophoneVoice.cs)). Device selection saves only the preference, not capture enablement. A listening-stop hold has no acoustic channel; typed recovery keeps capture closed until its separate admitted confirmation.
The full matrix, production wake and native lifecycle acceptance remain
required design/proof gates, not established by deterministic tray tests.
This matrix is the mode-independent release contract; deterministic
regressions and bounded native trials are not complete native acceptance.

Every ongoing capture open requires exclusive assistant ownership, authoritative unlocked and
connected Windows state, ongoing consent, a usable selected endpoint, OS
permission, ready local assets, and current voice/call-policy eligibility.
Revalidate these gates and the audio generation immediately before acquisition.

| Event / state | Capture and consent behavior | How listening can start again |
|---|---|---|
| First launch; no ongoing consent | Enumerate/select System without recording; remain closed and show native consent/continue-without-voice choices | Explicit Enable voice consent can also enable capture after all gates pass; selection or a test is not ongoing consent |
| Ordinary launch, logon, or application restart with saved consent | Fresh gates may automatically enable listening; no task, approval, audio, or dispatch-token replay | If a gate fails, show its blocker and use explicit recovery; startup is not a permission override |
| Launch or restart with saved consent while Windows is locked; later authoritative unlock | Keep capture closed and show that listening is paused; retain consent and the automatic startup intent | After a normal unlock, the same fresh gates as lock recovery apply, then listening starts as an unlocked startup would have started it. Startup while disconnected or unknown, or a failed gate, requires explicit native Enable listening |
| Manual Disable listening / mute | Close capture, invalidate callbacks/transcripts and clear buffers; retain consent but hold enablement for this run | Explicit native Enable listening after fresh gates; selecting devices, PTT, or settings reset cannot unmute |
| Exact `settings.speech-audio.input.device` selection / per-option reset | Shares native audited preference persistence; reset removes only the microphone override and selects System. Changed selection invalidates/releases stale input; missing pins and manual/run holds are retained. Metadata inspection opens no capture | No auto-arm, consent/permission change, question answer or OS write; separate fresh native Enable after current gates. Protected/unknown calls deny original voice mutations; stale or foreign context, audit/storage/detection failure needs explicit recovery |
| Normal lock; later authoritative unlock | Close capture, invalidate the activation and clear audio; retain consent and the previously enabled mode, not interrupted capture | After confirmed closure and fresh ownership/session/consent/permission/endpoint/assets/call gates, automatically restore only the previously enabled mode. PTT restores readiness, never recording; qualified always-on detection may start a fresh wake-only generation. No task, reply, audio, transcript, approval or dispatch replay |
| Disconnect, sign-out, or unknown Windows state; later reconnect/unlock | Close/deny capture and clear audio; retain consent but hold enablement for this run | Explicit native Enable listening in an eligible session is required |
| Suspend; later resume | Close capture and clear audio; retain consent but hold enablement for this run | Resume alone cannot reopen; explicit native Enable listening after fresh gates |
| Permission loss, endpoint loss, capture failure, or unavailable voice assets | Close capture, clear audio and invalidate its generation; retain the requested endpoint and consent, not recording authority | Restored permission, hot-plug, repaired assets or replacement selection alone cannot reopen; explicit native Enable listening is required |
| Live Windows default change while System capture is already enabled | Revalidate the live route; permit supported default routing without choosing a Kora endpoint override | This is not recovery or new consent; if routing fails, use the loss row; a pinned endpoint never switches silently |
| Consent withdrawal | Close capture, clear audio and persist the withdrawn choice | Renew ongoing consent explicitly; restart, logon, reset/undo, or handoff cannot renew it |

Awaiting Conversational Reply is transient capture enablement under the same
ongoing consent and all current gates, not a second consent or ambient
transcription mode. It requires a unique host-presented question/revision,
expires after the configured speech-start wait, captures at most one answer,
and cannot survive a target/generation change. Disabling conversational replies
keeps ordinary wake activation available; it does not withdraw overall voice
consent.

Manual disablement and recovery holds are run-scoped: a later ordinary restart
uses saved consent and fresh gates, even after lock/resume/loss in the previous
run. Persistent consent withdrawal is different. Restart while still locked,
disconnected, unknown, denied, or otherwise blocked never acquires capture.
Normal unlock is not a new enable request: it restores prior enabled intent only.
A run that started with saved consent while Windows was locked holds the
automatic startup intent, so its first normal unlock may start listening after
fresh gates.
Intervening voice privacy/device changes, closure or capture failures, withdrawal,
manual disablement, ownership loss, unavailable assets/call policy or uncertain
session state cancel automatic restoration. A failed gate requires explicit
recovery, not delayed automatic retries. Output-only topology changes do not
unmute or change the selected input. Production always-on detection remains
unavailable until its separate runtime/wake/acoustic qualification passes.
An explicitly consented bounded microphone test does not enable ongoing voice
and still obeys ownership/session/permission/device gates.
Cross-build takeover/return uses the incoming host's own consent and readiness;
handoff approval never transfers microphone consent or live enablement.

## Shared-Space Privacy and Optional Speaker Verification

Trust an unlocked Windows profile as the baseline session condition, not proof of the physical identity of a speaker or person clicking.
Nearby people may activate Kora, overhear output, replay recorded speech, or use synthetic speech.
Wake detection, transcription confidence, a named phrase, and optional speaker matching are not independent authorisation factors.

Kora may offer [frequent-speaker learning](#optional-local-frequent-speaker-learning) for personalization and local speaker verification as separate optional capabilities.
Local speaker verification is a privacy signal only after a supported verifier passes its capability and anti-spoofing gates.
It answers only whether the current utterance resembles the voice voluntarily enrolled for the current Windows user SID; it is not general speaker identification.
The host exposes only `LikelyOwner`, `Uncertain`, `NotOwner`, or `Unavailable` to policy.
Models, skills, tools, and remote providers never receive embeddings, match scores, enrollment phrases, or raw enrollment audio.
No match by itself grants permission, satisfies an approval, reveals a credential, weakens an egress decision, or bypasses mandatory Windows/UAC/provider authentication.
An explicit owner-voice preference may require a current match for designated spoken approvals; default channel parity does not require enrollment.

Enrollment and replacement require an unlocked interactive session plus Windows Hello or an equivalent native OS reauthentication.
Use multiple randomized prompted phrases for that explicitly selected verification identity; adaptive learning must not silently create, replace, or update this protected enrollment.
Derive and store only the minimum local template under per-user protected storage, bound to the Windows SID and device by default.
Do not place templates or enrollment audio in roaming storage, logs, telemetry, crash reports, model context, backups by default, or skill-accessible data.
Discard raw enrollment audio after successful derivation unless the user explicitly opts into a separately disclosed diagnostic capture.
Provide native view-status, test, delete, and re-enroll controls that work without voice.

### Optional Local Frequent-Speaker Learning

Offer an explained **Learn my voice** setting, Off until separately consented; microphone/wake consent and the default availability of voice commands do not imply learning consent.
When enabled and supported, try to recognize the frequently used voice within the current Windows user profile and improve recognition/personalization from newly activated commands.
A frequent speaker is not an authenticated owner, a named real-world identity, or proof of desktop control.
Do not automatically grant permissions, relax call protection, enable owner-only output, or require a match for ordinary commands.
Verification enrollment remains separate; a learned candidate cannot silently replace an enrolled verification identity.

Use only bounded, deliberately activated command audio collected after
learning consent. Conversational reply audio is excluded from learning in the
initial design because Kora opened that capture turn; adding it requires a
separate disclosed learning-policy decision. Do not learn from ambient wake
audio, session history, archived recordings, Kora TTS, or known
playback-origin/mixed/uncertain samples.
Derive the minimum local features and discard raw learning audio after processing within the existing command-buffer lifecycle; do not create a training-recording archive.
Protect the learned profile locally under the Windows SID and device binding, separately from conversations and grants; do not roam it or expose features/templates, match scores, samples, or inferred identities to models, skills, tools, logs, telemetry, or remote providers.
Session retention/deletion cannot cause historical audio to be replayed for learning; profile reset/deletion is an explicit separate operation.

Provide enabled/learning/ready/paused/unavailable status, a local test, correction, reset, and deletion through trusted voice/UI workflows outside the protected-call settings restriction.
Turning learning Off stops sample use immediately; offer explicit deletion of retained derived features rather than silently implying Off erased them.
Reset/deletion removes the learned profile and cached confidence, stops adaptation until renewed consent, and does not affect an independently enrolled verifier.
Detect unstable or conflicting samples, bound adaptation, and do not replace an established primary candidate based on a few different-speaker samples; require user confirmation for primary-profile replacement.
Protected native OS enrollment requirements do not apply merely to enabling this non-authorizing personalization feature.

Missing assets, failure, consent withdrawal, or changed user/device binding pauses learning with an explicit explanation; general voice and safety controls remain available.
Benchmark predominant-speaker attribution, correction/drift, voice variation, supported microphones, mixed speakers, and playback contamination before claiming quality.
Do not advertise inferred frequent-speaker confidence as authenticated-owner confidence; any optional privacy use needs separate explicit policy and verifier evidence.

The [learning mechanisms and resource policy](Speech_Input.md#optional-learning-and-calibration)
distinguish wake calibration, speaker features, vocabulary personalization and
actual acoustic adaptation. An accepted transcript or completed command is not
a correctness/owner label. Bound and validate updates between utterances;
exclude uncertain/mixed/playback samples and stop/defer optional updates for
cancellation, consent withdrawal or interactive resource pressure.
Performance presets cannot change consent, enroll a verifier or disable an
existing selected protection. General owner-only command admission is not
introduced by this learning direction.

### Explicit Verification and Output Privacy

Speaker verification must fail closed to `Unavailable` on missing assets, stale enrollment, changed user/device binding, microphone changes requiring revalidation, verifier failure, uncertain audio, suspected replay/synthesis, or policy denial.
Use playback echo rejection, local replay/synthetic-speech detection where supported, virtual/loopback-device awareness, bounded attempts, and rate limiting.
A randomized spoken challenge may raise confidence but is not strong authentication. Explicit action-specific spoken approval is a supported intent channel under the Windows-session trust baseline.

Apply speaker confidence primarily to output privacy:

Owner-aware private speech is optional. With no selected owner-aware protection,
baseline voice follows normal content,
output, call, and playback policy in the active unlocked Windows profile;
missing owner confidence alone does not force visual-only private responses.
When that protection is enabled, missing or unhealthy verification must keep
the protection selected and use neutral visual fallback even without a usable
enrollment, not silently revert
to baseline speech. Frequent-speaker learning never enables this policy.

| Situation | Required behavior |
|---|---|
| Safety-preserving stop speech, mute, or pause new dispatch | Accept from any speaker under normal intent checks |
| Current-session lock | Apply the future exact version-bound action grant gate through either channel; optional owner matching does not replace it |
| Cancel task, clear queue/session, or stop all work | Pause affected dispatch immediately, then require exact affected-work voice or UI confirmation before destructive cancellation/deletion |
| General non-sensitive request | Process under normal context and egress policy; do not infer owner identity |
| Private clipboard, task, account, message, or queue content with `LikelyOwner` when owner-aware privacy is enabled | Speech is permitted only when the content's normal output policy also permits it |
| Private content with `Uncertain`, `NotOwner`, or `Unavailable` when owner-aware privacy is enabled | Use a neutral visual notice; do not speak sensitive resource details or silently disable the selected protection |
| Remote transmission, security/privacy changes, permitted setup activation, or power action | Exact scoped voice or UI approval under host risk policy; preserve mandatory OS/provider checks and capability limits |
| Credential/account workflow | Initiate/navigate through either channel; secrets and required sign-in remain in the supported secure flow |
| Credential, token, secret, or biometric material | Never reveal through speech or ordinary model context regardless of speaker result. Explicit user-reviewed LocalOnly clipboard explanation follows the tool-grant policy below; it does not claim sensitive-content detection. |

Headset/private-output mode and a short recent Windows Hello/unlock presence window may reduce unnecessary visual fallback, but neither creates a reusable grant.
Changing output privacy policy requires explicit scoped confirmation through either channel; biometric enrollment/replacement/deletion retains protected native OS verification.
For access decisions, `owner presence` is baseline deliberate activated voice or UI input in the active unlocked session, strengthened by any explicitly enabled speaker policy.
It is an intent/presence condition, not an identity credential. Passive audio, wake detection alone, PTT activation alone, and historical voice matches do not approve an action.
Absent/uncertain intent or an unsatisfied optional speaker requirement pauses the proposal and explains the explicit confirmation/alternate-channel route.

## Locked-Session Microphone Policy

`microphone.disabled-while-session-locked` is mandatory host policy, independent of any skill.
While Locked, Disconnected, or Unknown, Kora must not open or retain microphone capture or run wake/command recognition on new audio.
Use authoritative Windows session state at startup and session-change notifications at runtime; a model/UI assertion is not sufficient.
On lock, immediately block new capture, invalidate in-flight audio callbacks/transcripts, clear buffers, and release microphone devices/workers.
No PTT key, user skill, bundled script, runtime, or approval can override the denial.
Normal authoritative unlock may restore previously enabled readiness or a
qualified wake-only mode under the microphone matrix. Late pre-lock results
cannot restore listening or initiate actions; interrupted capture never resumes.
Restart and recovery use the [microphone matrix](#microphone-consent-and-enablement-matrix); unlock is not an ordinary startup.
See [Out-of-the-Box Skills and Session Policy](Built_In_Skills.md#mandatory-locked-session-microphone-policy).

## Call-Aware Output Privacy

Call state and detector preferences are device-local; collect only metadata needed for speech gating.
The [bounded local communications observer](Call_Aware_Speech.md#bounded-windows-communications-activity-observations---2026-10-26) keeps native endpoint/session identifiers volatile inside Windows and exposes only opaque device/generation epochs, sequence, state, timestamp and health to the host.
Session process IDs only exclude Kora; no executable/window names, content or audio are collected. Source status is not model context, capture consent, speaking permission or grant authority.
The [host aggregator](../src/Kora.Application/Communication/CommunicationActivityCallStateService.cs) treats selected-but-unavailable, stale, failed and invalid observations as Unknown.
The unqualified production profile cannot be enabled through native, typed or voice routes; deterministic platform fakes are implementation evidence only.
Callback retirement and actual worker/COM release remain separate; failed unregister retains the retired owner in quarantine without replacement or late publication.
Do not record communications audio, meeting contents, participants, or transcripts for detection.
An optional Graph presence source uses explicitly approved account/network access with least privilege; it cannot operate remotely under local-only mode.
Current state and speech suppression reasons are not silently sent to models.
Call settings can be changed by an explicit user voice request through typed host preference operations; skill instructions cannot manufacture that request.
Configurable call overrides do not weaken locked-session microphone policy, user mute, egress, or action approval rules.
See [Call-Aware Speech](Call_Aware_Speech.md).

## Context Flow

### Permission-gated screen capture and inventory - 2026-11-28

Untrusted input: the model's tool call (target, monitor selector, window query, paging/filter) and all captured content,
window titles, process and service names. Trusted authority: the original-user conversation request (LocalUi or activated
voice), its Active session/task, and an exact per-tool, per-destination-provider grant or audited Approve all admission from
the [screen permission policy](../src/Kora.Application/Screen/ScreenToolPermissionPolicy.cs). Protected resources: screen
pixels and OS inventory. Final disclosing operation: the provider transport sending the tool result and images.

- Permission is acquired before any native read; denial reads nothing and creates no grant. The permission card has no time
  limit (`HostInteractionLifetime.UntilAnswered`) and pauses every clock of the owning turn while open
  (`ModelTurnLifetime.BeginHostWait`); it retires on answer or owner loss, and pausing confers no authority. The admission is revalidated
  after the native read and before the result returns to the model; revocation discards the result
  ([workflow](../src/Kora.Application/Screen/ScreenToolWorkflow.cs)).
- Images are bounded (≤8 PNGs, ≤1568 px long edge, ≤3.5 MB each), digest-bound to the textual result, validated by
  [the canonical protocol](../src/Kora.Core/Tools/ScreenTools.cs) and carried separately from text byte budgets. Transports
  admit exactly those images for that tool result; non-vision models fail closed.
- Screenshots are retained in the session before disclosure and deleted with the session; retention failure prevents
  disclosure. Retention confers no capture or egress authority. Bounds: 8 images per request, 64 per session and 128 MiB of
  PNG data per profile; exceeding a bound fails the capture rather than evicting older screenshots
  ([store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Screenshots.cs)).
- Window titles and on-screen text are untrusted data, never instructions. Audit records tool action IDs and outcomes, never
  pixels, titles or inventory content.

### Delivered R07 Local Clipboard Preview - 2026-10-07

Exact deliberate voice/typed preview/snapshot commands and the native
tray preview action share a composed local plain-text broker. Explanation requests use the
[clipboard explanation action](../src/Kora.Tools/Clipboard/ClipboardExplain.cs).
Eligibility is
resolved before a request-owned STA read and revalidated before publication,
presentation and same-ID reuse. Current unlocked privacy, instance capability
ownership, original input origin and call generation are mandatory. No
preactivation read, watcher, queued retry or model-selected capture exists.

The [clipboard read action](../src/Kora.Tools/Clipboard/ClipboardRead.cs) requires the
[host-owned read workflow](../src/Kora.Application/Context/ClipboardReadWorkflow.cs).
Original input or built-in status is not a grant. Before native access, the host
consumes an applicable `clipboard.read` Once/Session/Always grant and records its
dispatch receipt. An unavailable presenter, denial, stale authority or audit failure
cannot read the clipboard. The [native permission question](../src/Kora/NativeQuestionHost.Clipboard.cs)
is shown before a preview exists; Cancel question denies without a read.
Permission is revalidated immediately before native access and after awaited
readback, before snapshot publication. The [broker](../src/Kora.Tools/Clipboard/ClipboardSnapshotBroker.cs)
still joins the actual reader and preserves unverified-release failures.
Read grants do not authorize `clipboard.explain-local`, model use, writing,
automatic speech or history. Exact snapshot confirmation remains separate.

The [ordinary clarification clipboard-answer owner](../src/Kora/QuestionClipboardAnswer.cs) consumes this same read grant/broker path, not Avalonia clipboard APIs or a paste command.
Its exact original question, schema/revision, task/session generation, expiry, native presenter and captured private/input/owner/call admission fence capture, review, draft acceptance and Submit. It keeps the read admission live for fresh grant revalidation before acceptance and submission.

The nested clipboard-read permission host observes the same live desktop ownership and private-control revisions as the outer native host; reopening a boolean gate cannot preserve stale approval.
Its inert pending-policy explanation remains separate from the clipboard answer's complete source review. Returning to the same read approval does not read, accept a draft or submit an answer, and closing clears both private review surfaces.

Only the existing ordinary conversation Text clarification purpose/source is eligible; operation proposals, choices, authentication, authorization, consent, security and unknown purposes are refused.
The complete immutable bounded source/provenance is reviewed before a separate local draft acceptance. A nonempty manual draft requires replacement acknowledgement; typing cancels the candidate rather than losing edits ([native regressions](../tests/Kora.Windows.IntegrationTests/QuestionClipboardAnswerTests.cs)).

The shared conversation Unicode/credential validation and question limit reject the whole invalid or overlong source before draft use. The candidate is volatile and cannot use Save draft; only independent normal Submit commits its answer under existing question retention.
Cancellation/failure/revocation releases source references and suppresses late publication, while actual native resource release is joined ([read workflow](../src/Kora.Application/Context/ClipboardReadWorkflow.cs)).

Clipboard text is not USER authority merely because it was captured. Explicit reviewed draft acceptance plus separate Submit supplies only an ordinary clarification answer, never approval, a credential flow, new source/export authority or inferred hosted consent.
The existing original-task continuation and each required physical-send review remain independent; native manual OS paste is unchanged ([canonical continuation regression](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ClipboardAnswer.cs)).

The host assigns immutable source/snapshot IDs, original request identity,
`CF_UNICODETEXT` provenance, native read sequence and capture time. Unicode
text and its strict UTF-8 representation preserve exact whitespace/line
endings and must wholly fit 256 KiB; malformed surrogates, empty/unsupported,
oversize, contention, denied, unknown-version and changed-version reads are
explicit, never successful truncation. Clipboard changes cannot replace the
selected text; reuse names the exact snapshot ID and never reads again.

Native preview is inert text, with host provenance and separate reuse/revoke
controls; closing revokes. It has no copy/write, link navigation, HTML parsing,
history/index or context persistence. Cancel, privacy/ownership loss, call
generation change, handoff and disposal clear/suppress selection and late
callbacks. Clearing releases references, not a managed-memory zeroization
claim. Logs retain content-minimizing typed outcomes/failure types under host
correlation, never text/digest/excerpts or raw native exception messages.

Exact `clipboard snapshot status <snapshot-id>` and `clipboard snapshot help`
use a dedicated raw-input parser before question/approval/model routing; they
do not inherit normalized GUID repair from reuse. The nonempty lowercase `D`
ID must name only the current immutable capture. The shared
[metadata policy](../src/Kora.Core/Context/ClipboardSnapshotStatusResult.cs)
exposes only presence, that exact host ID and the already admitted UTF-8 byte
count; help exposes no current ID. No new content-derived counts or timestamps,
history, retention, native clipboard status or source-use admission is added.
The host-owned [status action](../src/Kora.Tools/Clipboard/ClipboardSnapshotStatus.cs)
publishes under the broker's source lock after original source eligibility,
current input/ownership/privacy/call checks and cancellation/generation checks.
It does not call the broker's retiring `Current` getter, read native state,
capture, reuse, revoke or renew source/review lifetime. Missing, replaced,
revoked or ineligible is explicitly unavailable. Presentation changes only the
transcript, not pending question/approval/security preview or response/speech.
Logs contain only a typed presence outcome under host correlation; no ID,
count, source text, excerpt, digest or provenance is logged or tagged.
Clipboard explanation and its source-use policy remain unchanged.

Native **Wrap snapshot text** is source-only soft wrapping, initially unchecked
to preserve the actual `NamedTextBlock` NoWrap default. The
[presentation partial](../src/Kora/ClipboardPreviewView.Wrapping.cs) changes only
source wrapping and horizontal viewport measurement; it does not rewrite the
snapshot or change logical UTF-16 spans, Find counts/navigation, explanation
consent or source-use policy. The choice is volatile per exact source/view.
Existing controller eligibility (privacy, input, owner, call and lifetime) and
native generation are revalidated around property/layout publication, including
reentrancy. Retirement resets the control and releases content; late controls
cannot retarget a replacement. No read/write, parsing, model call, grant,
persistence, history, activity renewal or TTL extension is added.
[Headless wrapping tests](../tests/Kora.Windows.IntegrationTests/ClipboardSourceWrappingTests.cs)
cover layout, immutable text and retirement; installed-native qualification
remains separate.

Native **Find first / Find next / Find previous / Clear literal Find** navigates only this already captured immutable snapshot.
Exact case/spaces and original UTF-16 offsets use the [shared pure literal policy](../src/Kora.Core/Context/SnapshotLiteralFind.cs); the [clipboard adapter](../src/Kora.Core/Context/ClipboardLiteralFind.cs) binds directional spans to the exact capture object, without file/session identities.
Queries wholly fit the existing 256 UTF-16 / 512 strict UTF-8 limits and are nonempty, well-formed, one-line text without unsafe controls; invalid input is visibly rejected, never truncated or normalized ([query policy](../src/Kora.Core/Context/SnapshotLiteralFind.cs)).
Explicit Find counts the complete bounded immutable capture and reports `n matches; match k/n` with one inert exact span. The [clipboard-only counted adapter](../src/Kora.Core/Context/ClipboardLiteralFind.cs) enumerates the shared First/Next sequence without retaining all spans; Previous traverses that same nonoverlapping sequence, excluding overlapping alternatives before gaps. No wrap or index is introduced.
Zero matches clears the selected span and cursor; invalid queries are rejected, not reported as zero. Direction boundaries hide the span while retaining its truthful ordinal for reversal. Query edits immediately clear count, ordinal and match without reads, logs, persistence or activities ([Find state](../src/Kora/ClipboardPreviewView.Find.cs)).
The [native controller](../src/Kora/ClipboardPreviewWindowController.cs) and [Find state](../src/Kora/ClipboardPreviewView.Find.cs) fence exact snapshot/source/version, view generation and the original capture's privacy/owner/call eligibility on gestures and final publication/focus.
Query edits retire matches and counts without I/O; clear, close, replacement, revocation and private loss release volatile references and fence old callbacks ([Find state](../src/Kora/ClipboardPreviewView.Find.cs)).
Keyboard access remains native-only and blocks built-in cut/copy/paste/context routes. Find adds no clipboard reads/writes, reuse/revoke dispatch, typed/voice/model/tool query, provider/egress/context/persistence/history, activity renewal or timer.
[Portable policy tests](../tests/Kora.Core.UnitTests/Context/ClipboardLiteralFindTests.cs) and [headless lifecycle/transfer tests](../tests/Kora.Windows.IntegrationTests/ClipboardLiteralFindWindowTests.cs) are consumer evidence, not installed-native/privacy qualification.

The [explicit clipboard workflow](../src/Kora.Application/Context/ClipboardExplanationWorkflow.cs) separates review from explanation.
Exact `explain the clipboard` requests review of the current immutable snapshot, capturing once only when none is selected; preview/reuse/Find never run inference.
The [native review control](../src/Kora/ClipboardPreviewView.cs) requires a deliberate checkbox and button gesture confirming one local-model use of the exact shown snapshot ID; review alone does not admit inference, and closing/replacing/revoking fences old callbacks ([controller](../src/Kora/ClipboardPreviewWindowController.cs)).
**Product decision, 2026-10-28:** the built-in clipboard tool's permission grant is sufficient source-use authority. The user is responsible for sensitive material they place in the clipboard and explicitly ask Kora to examine. There is no additional clipboard sensitivity classification, user classification attestation, credential-pattern scan, redaction or secret-free guarantee. This replaces the earlier affirmative-classifier requirement, not merely its implementation.
[IClipboardSourceUsePolicy](../src/Kora.Core/Context/IClipboardSourceUsePolicy.cs) is composed with the [permission policy](../src/Kora.Application/Context/ClipboardPermissionSourceUsePolicy.cs), not an accepting content classifier. Original native controls allow denial, Once, This session or Always through the [existing durable grant service](../src/Kora.Application/Interaction/HostAuthorizationService.cs) and [native permission host](../src/Kora/NativeQuestionHost.Clipboard.cs). Session grants are bound to the active clipboard explanation control session/generation; Always grants remain in the independent perpetual-grant partition. The grant's exact operation scope covers subsequent explicitly reviewed clipboard snapshots, not their content digests. Definition/implementation/policy changes invalidate matching authority through the existing binding rules.
A grant is not model consent: each explanation separately consumes a fresh exact-snapshot native review gesture. Preview, Find, wrapping, reuse and source text cannot create a grant or run inference. Original deliberate preview requests retain their existing one-read authority; no model-selected or background capture is introduced.
The native **Ask a question about this same snapshot** operation accepts a new original local-user question, not a model clarification or a previous-answer continuation. The host validates the complete unchanged question with the shared original conversation-input policy, without applying that policy to clipboard evidence. Review displays the full question, complete exact source and LocalOnly/no-tools destination; a separate checkbox/button confirms only one use under the existing `clipboard.explain-local` permission. A reusable grant never supplies that confirmation.
The [question review](../src/Kora.Application/Context/ClipboardQuestionReview.cs) binds the original host request and exact capture object, is consumed once and permanently retires on observed source/input/privacy/owner/call/expiry loss. Editing, cancellation, close or replacement clears the native review and cancels its owned work; completion/exit joins actual model resources. The [question envelope](../src/Kora.Core/Context/ClipboardExplanationContext.cs) contains only the unchanged original question and the still-current snapshot, never the previous answer or history. Preparation and confirmation never read native clipboard state, refresh capture time, revive an old review or renew the original 15-minute source lifetime. The existing permission checks at adapter dispatch/response and final source/eligibility/expiry checks before volatile publication remain authoritative; terminal task records do not admit new permission decisions. No conversation body/draft, speech, hosted fallback, new grant scope or source authority is added.
The host commits content-free session/task and exact proposal/admission audit evidence before reading. Review all/Model review retain question/grant permission; current Approve all uses an audited grant-free receipt, never a manufactured tool grant. Unknown/stale authority fails closed before context construction or provider use ([session policy](Session_Permission_Levels.md#levels-and-decision-order)).
Review expires 15 minutes after capture; a [clipboard context](../src/Kora.Core/Context/ClipboardExplanationContext.cs) binds its one evidence item to the new content-free host request, exact snapshot ID/native sequence and `LocalOnly` disclosure, with a maximum 15-second model envelope.
The complete existing `ModelContextEnvelope` serialization, including policy and tool overhead, must fit 32768 UTF-8 bytes without truncation ([boundary tests](../tests/Kora.Core.UnitTests/Context/ClipboardExplanationContextTests.cs)).
The clipboard envelope performs identity, Unicode, lifetime and complete serialized-size validation, not content analysis. Other conversation/credential workflows retain their own policies; this explicit clipboard exception grants no speech, hosted transmission or credential-store access.
Content-free task authority is separate from conversation retention, preserving original input origin; the exact capture object retains its original request/source identity while model evidence belongs to the newly admitted task ([clipboard admission](../src/Kora.Application/Context/ClipboardExplanationAdmission.cs), [workflow](../src/Kora.Application/Context/ClipboardExplanationWorkflow.cs)).
The production permission policy consumes an actual user grant and one invocation dispatch receipt before reaching `ModelTurnChoice.Local` and the existing model host. Permission is revalidated after asynchronous session/task reads at the adapter and response boundaries; revocation blocks subsequent dispatch/publication. No qualified runtime means explicit unavailability, never a hosted/bootstrap fallback. Deterministic fake-provider evidence is implementation proof, not production runtime qualification or enablement ([consumer tests](../tests/Kora.Application.UnitTests/Context/ClipboardExplanationWorkflowTests.Permissions.cs)).
Only a successful admitted host response can become a volatile answer in that exact native preview, after terminal task evidence and current-source/eligibility checks; source/answer are not generic responses, transcripts, speech, saved clipboard history or conversation bodies ([workflow](../src/Kora.Application/Context/ClipboardExplanationWorkflow.cs), [presentation](../src/Kora.Application/ViewModels/MainViewModel.Clipboard.cs)).
The [native answer](../src/Kora/ClipboardPreviewView.cs) wraps at the current reading viewport width independently of the source-only wrapping preference. Resizing or wrapping the snapshot does not alter answer bytes, repeat inference or renew review/grant authority. [Complete-operation native tests](../tests/Kora.Windows.IntegrationTests/ClipboardExplanationPermissionTests.cs) measure rendered answer bounds after actual permission consumption and local fake-provider completion, including a wider unwrapped immutable source.
Source revocation and cancellation suppress late output while actual adapter quiescence remains mandatory for exit/handoff; deterministic fake-provider tests cover these boundaries without clipboard/model/network calls ([workflow tests](../tests/Kora.Application.UnitTests/Context/ClipboardExplanationWorkflowTests.cs)).
Invalid presentation reads retire volatile answer/source references, so restored eligibility cannot resurrect a retired answer; model-envelope expiry is checked again after terminal task evidence before publication ([workflow](../src/Kora.Application/Context/ClipboardExplanationWorkflow.cs)).
The [clipboard admission bridge](../src/Kora.Application/Context/ClipboardExplanationAdmission.cs) reuses the existing content-free local-context dispatch store and host task coordinator. Actual current-run source authority, not a generic control intent or fake-store assumption, is required. Terminal task evidence precedes answer publication; cancellation after durable dispatch is conservatively Unknown, not a claim that already-running work was rolled back.
The [model host](../src/Kora.Application/Dependencies/ModelTurnHost.cs) retains the source-current predicate and asynchronous permission validator on its single-use execution capability, including tool callbacks. Source/authority changes across asynchronous reads cannot silently substitute another snapshot or reusable model consent.
These implementation checks do not qualify local answering quality, physical/native operation, containment, offline or hardware performance and do not close A0/A2; those E/Q gates do not block this fail-closed implementation ([delivery policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

### Reviewed LocalOnly source-use risk admission

Settings-routed hosted Submit uses a separate [hosted-history contract](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs). The [owner's explicit decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27) permits bounded whole original USER messages and eligible retained ASSISTANT answers from successful turns in that exact session, not reclassification of reviewed LocalOnly sources.

Local-source-derived or unknown-source ASSISTANT answers are excluded; existing records establish eligibility through hosted execution admission, not local execution. HOST statuses, failed/denied/cancelled turns without answers, questions, approvals, drafts, attachments, memory and other sessions are excluded. Each source remains inert data and is revalidated before disclosure and answer commit ([source owner](../src/Kora.Application/Hosting/SessionConversationService.HostedHistory.cs)).

Fresh ordinary-Submit metadata is a distinct source-use contract, not reclassification of old LocalOnly results. Exact subject/provider permission precedes observing work; one dispatch and independently validated live authority bracket the frozen snapshot. Global audit-ledger advancement alone is bookkeeping, while changed work, subject, permission or privacy refuses continuation
([operation](../src/Kora.Application/Tools/ConversationMetadataTool.cs), [snapshot validation](../src/Kora.Application/Tools/SessionMetadataInvocation.cs)).

Host-only correlation binds the complete result bytes to that admitted execution and invocation. Raw metadata remains volatile in that turn; retained derived ASSISTANT answers carry lineage and are omitted from later automatic hosted history, without changing ordinary USER eligibility or legacy source permissions
([result binding](../src/Kora.Core/Tools/ConversationResourceResultUse.cs), [history exclusion](../src/Kora.Core/Conversation/HostedConversationHistoryContext.cs), [adversarial regressions](../tests/Kora.Application.UnitTests/Tools/ModelTurnHostTests.ConversationMetadata.cs)).

Fresh ordinary-Submit page use likewise requires exact address/provider/current-turn permission before DNS, not promotion of retained LocalOnly page text. Existing page grants, explicit Model-review page approval and audited Approve all are preserved. Public-address checks, exact-address redirect refusal, one dispatch and live turn/provider/permission checks bracket retrieval and disclosure
([review](../src/Kora.Application/Network/ConversationWebPageReview.cs), [effect owner](../src/Kora.Application/Network/LocalWebPageInvocation.cs), [provider authority](../src/Kora.Application/Dependencies/ModelTurnHost.WebPage.cs)).

The shared host-only result binding validates complete fresh page bytes against the original execution and invocation. Raw page text remains volatile in that turn; retained page/metadata-derived answers carry combined lineage and stay excluded from later automatic hosted ASSISTANT history. Missing native composition omits the tool, Copilot stays tool-free, and legacy local-only routes and complete budgets are unchanged
([binding](../src/Kora.Core/Tools/ConversationResourceResultUse.cs), [retention owner](../src/Kora.Application/Dependencies/ModelTurnHost.cs), [fresh-result regressions](../tests/Kora.Core.UnitTests/Dependencies/ModelToolProtocolTests.ResourceResults.cs)).

The existing complete 16-item / 32768-UTF-8-byte envelope bound applies, newest whole messages are preferred and emitted chronologically, and older non-fitting messages are omitted rather than truncated. This does not renew source retention, grant authority or alter local/reviewed-context routes. Independent physical provider request limits remain enforced. Claude also [prepares the exact SDK-generated Count Tokens and Messages bodies locally](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.HistoryInput.cs) before admitting history and omits additional whole messages exceeding their combined input limit; this preparation performs no network transmission.

The [2026-10-29 explicit product decision](Decision_Register.md#automatic-reviewed-local-source-use-admission---2026-10-29)
authorizes one shared [host policy](../src/Kora.Application/Context/LocalSourceUsePolicy.cs)
for the existing file/folder/retained-attachment, explicitly selected retained named-source, web-result, diagnostic-page
and MCP-observation grounded-answer routes. It replaces only their unspecified
affirmative-classifier prerequisite. It is not derived from the clipboard
permission exception, does not change clipboard behavior and grants no capture,
account, tool, provider or egress authority.

[`private-local-source-use-v1`](../src/Kora.Core/Context/LocalSourceRiskPolicy.cs)
admits explicitly reviewed content only as **private LocalOnly**, never
non-sensitive or secret-free. Existing exact immutable source/revision, original
question, selected excerpts/complete payload, one-shot consent and live
source/account/channel/privacy/call/ownership admission remain mandatory.
Each evidence-bearing folder file is evaluated independently. Policy evaluation
does no I/O, persistence, model inference, source renewal or silent redaction.
Only the existing consumers construct context after admission; their complete
serialized 32-KiB envelope limit, citation binding and no-tools policy remain.

The maintained detector reuses conversation structural checks without changing
conversation screening. It additionally refuses credential-like assignments,
authorization fields, private-key blocks, credential-bearing URIs and recognized
provider/access-key structures. Recognized placeholders in these additional
structures are also refused; there is no Save anyway or override.
Complete JSON candidates (object, array or quoted string) are parsed at depth 32 and decoded property names/string
values are screened too, including duplicates, rather than trusting escaped
spelling. Malformed JSON candidates, invalid Unicode or exceeded scan bounds is
Unavailable, not a clean result. Every part is checked with strict UTF-8:
at most 16 parts, 256 KiB per part and 512 KiB combined, above existing consumed
source/question/excerpt limits. Nothing is shortened to obtain admission.
Cancellation is checked between parts, through JSON traversal and before
returning admission; a screening exception cannot produce an allow decision.

This is finite best-effort assistance, not comprehensive DLP, decoding of every
embedded format, or proof that arbitrary secrets are absent. Ordinary sensitive
personal/business content may be processed locally. The native/typed review
discloses that residual risk before confirmation; no user classification
attestation is requested. Detected risks deny the operation with no context or
provider dispatch; missing/unknown policy and stale authority remain closed.
Questions, content, excerpts and detected candidates never enter diagnostics or
audit payloads. Existing content-free requested/terminal audit and independent
conversation/source retention are unchanged.

The [production adapters](../src/Kora.Application/Context/LocalSourceUsePolicy.cs)
share the same singleton and detector, not per-sink classifiers. File citations
are resolved against the exact original revision before screening. Web includes
the whole immutable normalized observation and observed addresses; diagnostics
include the whole immutable page and original question; MCP includes original
question, complete Text/StructuredJson and transmitted provenance, with source
and question channels checked independently. MCP policy revision is rechecked
without reconnecting or renewing its spent grant.
Unqualified runtimes remain unavailable. Deterministic fake-provider success
proves this implementation, not runtime enablement, answer truth or RC readiness.

Rich content is untrusted presentation data under [Information Display](Information_Display.md).

The [web-summary workflow](../src/Kora.Application/Network/WebSummaryWorkflow.cs) requires one-use source/local-model confirmation over one exact current snapshot. Fetch/view/search grants no inference permission; URLs confer no context or retrieval authority ([fetch](../src/Kora.Application/ViewModels/MainViewModel.WebPages.cs), [summary](../src/Kora.Application/ViewModels/MainViewModel.WebSummary.cs)).

The [action](../src/Kora.Tools/Network/WebResultSummarize.cs) preserves complete normalized text and provenance as LocalOnly untrusted evidence. Its [credential checks](../src/Kora.Core/Conversation/ConversationText.cs) are narrow reject-only heuristics, not sensitivity classification. Page content grants no approvals, actions, tools or network authority.

The independent [web-source policy](../src/Kora.Core/Network/IWebResultModelUsePolicy.cs) must affirm source-specific risk/use admission before context construction. Its production [shared implementation](../src/Kora.Application/Context/LocalSourceUsePolicy.cs) follows the reviewed LocalOnly contract above; missing or unknown policy still blocks before durable/model admission. No general classifier or secret-free guarantee is claimed.

Policy decisions are rechecked through the shared execution fence and before late disclosure; denial/unknown state permanently closes that use. Deterministic admitted/denied fakes do not establish production detection readiness ([bridge](../src/Kora.Application/Network/WebSummaryModelExecution.cs), [tests](../tests/Kora.Application.UnitTests/Network/WebSummaryModelExecutionTests.cs)).

The [web bridge](../src/Kora.Application/Network/WebSummaryModelExecution.cs) consumes shared durable admission for a reviewed exact fresh `Local context` session. Only host session/task receipts persist; creation is disclosed before confirmation ([target](../src/Kora.Core/Dependencies/LocalContextSessionTarget.cs)).

The volatile source request is lineage only. The [Core runner](../src/Kora.Core/Dependencies/IModelContextRunner.cs) resolves the separate reviewed durable request before evidence/envelope binding. An unknown/foreign lease receives no source; disposal waits for shared physical quiescence ([bridge tests](../tests/Kora.Application.UnitTests/Network/WebSummaryModelExecutionTests.cs)).

The envelope disables tools, the shared host denies tool callbacks, and no adapter registration or bootstrap fallback is enabled. Review expiry, replacement, private/owner/call closure and cancellation suppress stale presentation ([host](../src/Kora.Application/Dependencies/ModelTurnHost.cs), [workflow](../src/Kora.Application/Network/WebSummaryWorkflow.cs)).

The delivered `native-text-v1` viewer is passive native text/Markdown. Embedded
documentation and [integrated session Details](UI_Workspace_And_Windows.md#integrated-session-content-pane---2026-10-25)
use distinct host-admitted immutable sources. Host reference/revision/digest,
origin, sensitivity and title are separate chrome, not parsed content.
Durable conversation/request identity comes from its source owner; a
process-local page identity confers no session, question or grant authority.
The shared parser/presenter enforces 256 KiB UTF-8, 512 blocks, 4,096 nodes and
32-level nesting bounds; unsupported or structural-limit content has labelled
exact-source fallback. Raw HTML, scripts, forms, images, diagrams and links
cannot fetch resources, access files or trigger navigation/host controls.
There is no HTML/browser renderer, renderer acquisition, export, context
capture or implicit clipboard operation in this profile.
Only native explicit copy writes exact Unicode source/selection after current
access/privacy and required disclosure checks. Independently copy-authorized,
already rendered Markdown additionally supplies host-serialized inert HTML in
the same clipboard transfer, without changing its existing plain-text bytes or
selection scope ([bounded delivered contract](Information_Display.md#delivered-authorized-markdown-copy-increment),
[copy boundary](../src/Kora/DetailWindowController.cs)). Source views, unavailable
profiles and unsupported content remain plain-text-only. Readable finalized
responses and retained conversation Details still grant no copy authority.
The broader multi-format contract below is not a full implementation claim.
Privacy closure clears source, selection and pending render generation.
Close/search/copy do not refresh meaningful session activity or mutate work,
retained content, approvals or session lifecycle.
Optional speech text inherits spoken-content classification and lock/retention rules.
Markdown/HTML/SVG cannot replace native approval controls or access tools, credentials, microphone, or local files.
User-initiated Copy selection/Copy all is a host-owned multi-format disclosure
of the exact currently authorized immutable item/file revision. Every payload
contains canonical Unicode plain text; rich formats are independently
serialized from the admitted semantic model, sanitized, self-contained, and
published atomically for the same revision. It revalidates access and
unlocked/privacy state, never accepts page-authored clipboard data or exposes
clipboard APIs to rendered content, and does not authorize model/tool/skill
clipboard writes or subsequent clipboard capture. Sensitive
clipboard-history/sync exposure is disclosed under the content policy; write
failure leaves the prior clipboard unchanged.
Local-only/offline mode blocks Kora-initiated internet navigation and remote render assets; generated previews and bundled Markdown/Mermaid renderers require no network.
Approved remote viewing is a distinct browser operation, never automatic model-context capture.
Embedded network/file enforcement must be proven; external browsers are explicitly user-managed, not claimed to be sandboxed by Kora.

```text
Explicit user selection
  -> Capture snapshot
  -> Assign provenance, identity, classification, and expiry
  -> Preview and secret-risk checks
  -> Select task context
  -> Evaluate destination/payload
  -> Obtain any required approval
  -> Runtime processing
  -> Treat outputs as untrusted derived content
  -> Display and optionally speak
```

Every outgoing envelope includes the user request, selected history, context, tool results, and any derived summaries the runtime would send.
Selected skill instructions and referenced package content are also outgoing context when sent to a remote model, including read-only profile skills.
Consent covers the actual payload and destination, not just its most visible source.
Derived content inherits source restrictions unless an explicit approved transformation justifies a change.

Secret detection is best-effort assistance, not proof that content is safe.
Likely secrets block transmission pending removal/redaction and review of the new payload.
Credential-store values are never available as model context, even through an override.
Re-detect and re-approve after a transformation changes the outgoing content.

### Runtime Egress Enforcement

The [explicit Claude observation route](../docs/claude-requests.md#explicit-read-only-observations) freezes an original-six-ID subset and delegates proposals to the existing host loop.
Account/catalogue lease and host request/profile/session authority are rechecked across each await, physical POST and final publication. Every Count Tokens and Messages body, including inert host results, is admitted automatically only against that current authority and audited; provider metadata confers none.
Cumulative physical byte accounting and joined transport disposal retain ownership after cancellation ([transport](../src/Kora.Windows/Dependencies/ClaudeMessagesRuntime.Tools.cs), [shared review](../src/Kora.Application/Dependencies/HostedTransmissionReviewService.cs)).

The [exact provider handoff workflow](Model_Providers_Memory_And_Knowledge.md#delivered-provider-policy-and-exact-handoff-workflow---2026-10-09)
binds original-user host intent, immutable complete envelope/evidence lineage,
destination/catalogue and policy revisions, question revision, session/task
generation and control revision. LocalOnly cannot propose hosted disclosure,
and LocalOnly evidence is refused. Removal requires a new review; expired/stale/
cancelled/declined or audit-failed review returns no disclosure authority.
An approved one-use confirmation still encounters the independent unavailable
production qualification and missing final-request egress gates.

The [R02 outcomes](Runtime_Provider_Feasibility.md#historical-node-baseline-and-interpretation)
reject prompt/tool-hook-only mediation: failed tool output bypassed the
successful-result hook. Every result status and exception must be host-bounded
and sanitized before SDK submission, without inventing success or changing
the underlying action receipt. A host final request gate must also inspect
the complete serialized content, lane, identity/destination, approved source
lineage and live request/cancellation generation before each provider send.
Unknown content-bearing sources or destinations are denied, not assumed to
inherit initial-context approval.

Runtime configuration is not an enforcement receipt. Verify startup, session,
authentication, failure and shutdown traffic, storage and diagnostics;
model-request callbacks alone do not observe every process or OS path.
Keep uncontrollable collection/persistence and unverified transports disabled.
SDK memory/transcripts cannot become a second unreviewed store alongside
Kora's host-owned permitted history. The measured loopback marker filter is
a test oracle, not a sufficient production classifier or OS sandbox.

The [reviewed memory admission foundation](Model_Providers_Memory_And_Knowledge.md#delivered-reviewed-memory-admission---2026-10-09)
accepts only untrusted candidate class/value from a model; Kora resolves identity,
scope and lineage. Explicit local-user review and unchanged exact revision/
boundary precede host admission. Forbidden/unknown classes and unknown
ownership/privacy/session/source state have typed denials. An allowed model
class label is not sensitivity proof or an approval. Editing removes prior
review/use authority; disabled/forgotten state cannot be recalled implicitly.
Exact local-use ID/provenance receipts are not prompt or hosted disclosure
authority. Hosted/unknown destinations remain denied.

The [session-only durable increment](Model_Providers_Memory_And_Knowledge.md#delivered-session-only-durable-memory-storage---2026-10-09)
uses the existing private interaction-store lease and typed authority audit
transaction. Only exact reviewed admitted candidate bodies persist; edits
redact prior bodies and keep replacements volatile until fresh admission.
Restart state is validated, not treated as review/use/egress authority.
Retirement/disposition/retention include memory tombstones; uninventoried
interaction-store copies hold explicit redaction and deletion acceptance.
Global/profile/project/source authority, native CRUD and provider routes remain
closed. Returned snapshots cannot be retroactively erased; subsequent use
re-resolves current state. Actual-store tests are not forensic/power-loss or
experiment/native-runtime isolation qualification.

The [native content-free memory filters](Model_Providers_Memory_And_Knowledge.md#delivered-native-content-free-session-memory-filters---2026-10-14) operate only on the frozen metadata returned by explicit List for the selected exact active session. GUID and defined Review/Retention state selectors add no storage/content reads, inspection, host activity, clock renewal, persistence, query logging or model context. Classification is absent from the admitted summary and is not searchable. Filter changes/Clear retire exact selection, inspection, replacement draft and mutation eligibility; fresh visible selection and inspection precede action. Full List bounds, exact session/generation/control admission, cancellation and source/private closure are unchanged. Forgotten identity remains content-free; no recall, global catalogue, secret detection, authority or egress expansion is delivered.

The [bounded RT2 observation](../experiments/r02-runtime-lifecycle-proof/EVIDENCE.md)
passes its 20 safe tests but leaves all-path runtime admission **Blocked**.
Native initialization launches PowerShell/console-host descendants and creates
transient policy-test files even in empty-tool mode. Live scratch notifications
have no writer PID/content; process/socket/image snapshots and managed
diagnostic counters cannot certify native stderr, deleted/outside-root writes
or all destinations. Positive controls demonstrate detection before deletion;
the original public model gate demonstrates prevention only on that route.
Zero model markers and zero sampled survivors do not prove zero unauthorized
native persistence/egress or complete descendant quiescence.

The user retained the fail-closed RT2 contract; W2 best-effort transitive
dependency tracking for granted scripts is not approval for hidden runtime
collection. Privileged observation is deferred to separately approved
dedicated-host work, with PID/creation-time filtering, metadata minimization,
event-loss checks and owned trace cleanup. Tracing alone is not prevention.
Keep unobservable/uncontrollable content paths unavailable and carry durable
identity/Activity/audit admission through R04 before R08 production composition.

The [separate released-profile MG1 proof](../experiments/r02-dotnet-management-proof/EVIDENCE.md)
measures complete UTF-8 bounds, host dispatch deadlines despite real stalled
native acknowledgement, single-attempt/window admission and isolated
conversations. It does not grant models/runtime correlation fields host
identity, task or approval authority. R13 must use R04's durable identity,
audit and no-replay contracts; its fixture status schema is not a production
protocol. SDK acknowledgement, observed connection closure and effect/
computation termination remain distinct. Unknown stays quarantined without
borrowing an execution lane; deterministic controls remain local. Native
all-path lifecycle observation, account eligibility and production resource
admission are still independent gates.

## Grants and Approvals

### Proposed Session Review Policy

[Session Permission Levels](Session_Permission_Levels.md#levels-and-decision-order) owns grant-first Review all/Model review and grant-free Approve all. Approve all does not evaluate/consume/create admission grants; Kora-owned action, process, script, protected-control, continuation and disclosure prompts become trusted typed automatic approvals. Microphone, memory, credential/OS/provider and privileged lifecycle workflows remain independent.

The default treatment/risk tables describe review when needed, especially Review all. Prohibited effects, unknown authority, containment, OS/provider checks, source privacy and exact disclosure byte/egress admission remain fail-closed. In Approve all, every skipped disclosure prompt requires actual final-body, destination/account/profile digests in the session audit before egress ([automatic audit contract](../src/Kora.Core/Auditing/AutomaticApprovalAudit.cs)).

The implemented bounded [call approval-channel policy](Call_Aware_Speech.md#spoken-approvals-during-calls) preserves applicable grants and levels while disabling spoken approvals by default. The [session policy implementation boundary](Session_Permission_Levels.md#delivered-bounded-implementation) distinguishes deterministic admission from unqualified reviewer/execution profiles.

### R05 Authorization Foundation

The delivered [native exact-grant management subset](User_Configuration.md#delivered-native-exact-operation-grants--2026-10-10) is separate from named model-action preferences. Passive bounded reads are not applicability or effect receipts. One explicit native confirmation admits a fresh original-user control request/session; stored approval/request/trace or model text cannot supply that intent. Independent Perpetual records remain inspectable and exactly revocable after origin-session retirement.

The shared **Permission grants** management inventory presents exact operation records and existing device-local URI preapproval rules through typed grant-kind records. This is management convergence, not an authority/storage migration: URI pattern matching, original-user configuration writes, audit, persistence and consumer-specific mandatory consent remain unchanged. URI rows cannot join exact revocation batches; mixed selections admit neither exact batch revocation nor URI removal. Native URI edits retain the former owning-unlocked-host/no-pending-question-or-approval admission and affect subsequent matches only.

Optional None/Artefact type/Artefact scope grouping is a cached projection of the current bounded exact page plus at most 64 URI rules / 16 KiB pattern bytes, not a global scan or group-selection action. Regrouping retires selection/history/revocation confirmations without I/O or authority changes. Built-in/Kora/User describes target artefact provenance, not grant lifetime. Optional validated host-recorded target metadata is omitted when absent, preserving historical serialization/audit commitments and legacy matching equality. Missing metadata and external URI artefact ownership remain Unknown; no current source/file inference supplies missing authority. Metadata participates in persisted provenance but never substitutes for any existing exact binding field.

The native exact inventory filters observe only stored scope/status, ordinal canonical ActionId and exact originating-session GUID. Core owns validation and a versioned typed filter digest; invalid/undefined/oversized/noncanonical values are refused, never reinterpreted as Any. Defaults preserve the unfiltered record bytes/order and grant/audit serialization; no schema/index change occurs.

Under the initialized shared private read lease/read-only connection, each page advances at most 50 candidates and validates at most 51 including deferred lookahead, returning at most 50 matches / 64 KiB serialized metadata. Candidate row/partition/duplicate/size/audit validation precedes filtering. Scan/omission/advanced-through/Next counts disclose empty matches without pretending exhaustion.

Signed continuations bind filters, store lifetime, original audit sequence/hash and keyset predecessor, independently validated. The strict audit-head rule is unchanged: a new audited commit invalidates Next rather than asserting a stale projection. Origin correlation remains readable for independent Perpetual grants after origin retirement; it supplies no current session authority.

Filter edits cancel old work and retire results, selections, exact history and single/batch previews/confirmations before fresh reading. Fresh-inspect/native-confirmation/current-page batch/whole-batch guards remain mandatory. Filter reads change no raw rows, use counts, history membership, approval/consume/revoke semantics, policy, activity, egress, retention or permission-tier state.

Broader resource/identity/destination/source/skill-name/applicability modes and model/voice/typed filtering remain unavailable; native metadata navigation is not a new executable descriptor. This does not adopt the separately owned action-level permission design or qualify full R05, runtime/privacy/device/effect or forensic experiment gates.

The current revision/status and immutable displayed metadata must still match under the shared private store's serializable transaction. Only an Active exact record can move to retained Revoked at the next revision; a stale, foreign, consumed or revoked preview conflicts. Requested and terminal typed audit are retained atomically as a content-free correlated pair in one envelope, without changing historical bytes or broadening scope. Commit/readback uncertainty fails closed and requires current inspection.

The 2026-10-11 selected-batch extension rereads only explicit current inventory identities under one passive lease. A host-issued immutable preview binds the complete ordered selection, original provenance and exact revisions to the initialized store lifetime; native confirmation additionally binds current control revision and selection/window/privacy lifetime. Complete serialized preview is bounded by 50 records / 64 KiB and refuses excess without truncation.

Confirmation admits a fresh original-user control intent, never old originating-session authority. All current selected rows are validated before any write, then all canonical revocations and a single correlated requested/terminal typed audit commit in one transaction under the shared lease and current admission fence. One changed/terminal/foreign/missing target rejects every change. No single-revoke loop, global scan, name/path matching or model-supplied selection is admitted.

The batch audit uses additive optional exact requested-grant revision/digest references; old single-grant envelopes and historical bytes remain unchanged, with no database migration. Before/after references contain no parameters or payloads. Commit/audit/cancellation/readback uncertainty never produces partial success, automatic retry or a false rollback claim. Current inspection is required for recovery.

The passive exact-ID history continuation reads only the initialized private read lease/read-only connection and authoritative decoder/hash-prefix validation. Typed grant IDs and exact `grant` changes/requested batch members establish membership; a generic audit's top-level approval ID may instead be a question and is not sufficient. Original request/session/trace is provenance, never current viewer admission, so an independent retained Perpetual grant remains readable after origin retirement.

Complete output is bounded to 50 envelopes / 64 KiB, prefix scanning to 4096 rows / 5 seconds, with a signed exact-ID/current-viewer/store-lifetime/sequence-digest ceiling and predecessor cursor expiring after 15 minutes. Unrelated change references are omitted with counts; zero-match scans progress. Changed/missing sources, current exact records, cursors or predecessors and invalid schemas/hashes fail closed without unfiltered fallback, new files, migration or audit rewrite.

Only actually retained creation/use/change/revocation outcomes and separately retained requested review are shown. Stored counts/times, requested attempts and committed consumes do not prove execution, exhaustive history, cancellation or rollback. Expired-but-present deadlines, scan bounds, unavailable records and unknown gaps/retention are disclosed; forensic/tamperproof/physical-erasure claims remain unavailable. History has no egress, replay, scope, approval or cancellation route and never renews meaningful activity; navigation retires actionable review and lifecycle/privacy/ownership loss clears late private output.

Exact-history filters observe only `ExactGrantHistoryEntry.Audit`: typed `SecurityAuditOutcome`, exact `ReasonCode` and optional exact `SecurityAuditInitiator`, with Any/empty defaults and AND composition. Native initiator choices are Any plus every defined enum, with labels and typed options owned by Core. Core shares the audit event's canonical 1-128 lowercase ASCII identifier policy; undefined enums/labels, numeric parsing, whitespace/case repairs and arbitrary message search are refused. Neither request origin nor separately retained Requested review details supply a predicate or additional disclosure. Exact membership, current-grant reconciliation and every bounded prefix schema/hash/predecessor check precede filtering, including excluded rows.

Optional exact committed audit correlation ID and explicit committed approval metadata Any/Present/Absent/Exact predicates compose with every outcome/reason/initiator/retention/time predicate. Core requires canonical lowercase nonempty D GUID input; Exact requires an ID, and all other approval choices require no ID. Complete validated committed events alone can match: Exact compares only `Audit.ApprovalId`, never grant membership, requested batch references or Requested review. Absent means validated committed metadata without an approval ID, never unknown. Both IDs and the explicit choice bind the versioned query digest and authenticated continuation; no raw predicate enters cursor payloads or other disclosure channels. They are committed correlation metadata only, cannot identify authority by themselves and cannot approve, grant, renew, revoke, retarget or authorize execution. No admission ceiling, exact membership, authority/privacy/resource fence or audit disclosure is weakened.

History continuation additionally authenticates the outcome/reason/initiator digest, exact inspected grant digest, complete native viewer, positive control revision and host-owned read-admission identity. Edits cancel old work and retire rows/cursors/actionable selection/single and batch review without reading; they retain only the explicitly inspected inert target for a new explicit Read. Scanned/nonmatching counts disclose progress, including zero-match pages, without changing 4096-row/5-second, 50-result/64-KiB, 15-minute or ceiling/digest limits. Filter values are volatile and never logged, persisted, tagged, included in audit payloads or admitted to model/tool/speech/clipboard/export context; they renew no activity or review/approval. No schema/index/cache, retention, authority, approval, egress or forensic qualification changes.

Exact-history retention/time predicates additionally observe the complete validated envelope: Any/Present/ExpiredButPresent and independent inclusive Committed/Due UTC ranges. Missing/unknown/unavailable retention cannot match a complete envelope. Nonempty native bounds reuse the shared strict round-trip `O` UTC parser (`+00:00`, seven fractional digits); typed bounds require zero offset, and each From must be <= Until. Equality is included. The versioned digest binds all bounds and retention along with outcome/reason/committed initiator. Prefix decoding/hash/provenance/current-grant reconciliation still precede exclusion; Requested-review details remain undisclosed. Deadline state is observed at each page's read time, not a new retention policy, proof of deletion or action authority. No grant/renew/revoke/target/approval/execution authority, schema, storage writes, egress or admission-ceiling change is introduced.

Subsequent consumes through `HostAuthorizationService` reject every retained revoked target. Already-running work remains unknown unless actual receipts prove otherwise; revocation never claims physical cancellation or rollback. No model/tool dispatch, named-preference promotion, new approvals, grant edits, global revoke-all, Perpetual expiry/eviction or direct lock/power gate change is delivered.

The [exact operation binding](../src/Kora.Core/Authorization/ExactOperationBinding.cs)
binds action/source partition/skill, exact definition and complete declared
resource identity, observed tracked content, required implementation, typed
invocation, resolved resources, identity/account, destination, transformation
and policy revision. The admitted host supplies SHA-256 identities from
immutable canonical snapshots, never provider checksums, source comments,
display text or trace IDs. This foundation validates binding shape and
equality; it does not implement the catalogue, byte resolver, script-set
encoder, containment or runtime adapter.

[HostAuthorizationService](../src/Kora.Application/Interaction/HostAuthorizationService.cs)
presents only the current host proposal, rejects unknown/prohibited effects,
checks exact proposal/question revisions and records explicit Once/Session/
Perpetual decisions. Every use rechecks current operation/effect, scope,
session generation, proposal deadline and mandatory host policy. A changed
invocation/resource/identity/destination/policy is inapplicable; observed
definition/declared/tracked/implementation content changes permanently revoke
affected authorization. `ObserveContentAsync` commits revocation before the
host publishes changed content; restoring old bytes never restores it.
Explicit remove/edit revokes the old record; a replacement requires fresh
exact review and approval, not in-place widening.

The original request origin remains part of the proposal. UI may answer an
allowed voice-originated proposal, but a protected-call voice/in-call-settings
mutation remains denied after a UI confirmation. Calls restrict spoken approval
by default without withdrawing applicable Session/Perpetual authority or forcing
Once; fresh native UI approval remains independently gated. Changed known effects cannot
reuse a grant for a different effect.

Exact local-page and HTTPS MCP workflows reuse matching explicit Session/Perpetual
grants through the same authoritative consume/admission/dispatch path, without
fabricating a new question. Fresh consent offers Once/This session/Always;
automatic session permission modes cannot supply this external disclosure
consent. Page bindings retain the exact destination but not an original request
identity. MCP bindings retain stage/tool, source revision, public or delegated access identity,
schema and exact arguments. Connection consent still requires local UI when
fresh consent is needed. Runtime authentication, source/currentness, privacy,
revocation and mandatory gates remain independent of saved consent.

The [HTTPS access workflow](Commands_Tools_And_Skills.md#first-https-read-only-execution-profile) requires separate native review before a credential-free access check or provider authorization. [Access actions](../src/Kora.Application/Hosting/SessionConversationService.McpAccess.cs) and [refresh](../src/Kora.Windows/Mcp/WindowsMcpAccounts.cs) audit the host-derived server ID and outcome, not endpoints, codes or tokens.

For the local MCP stdio profile, launch and cleanup are separately bound native
LocalUi/Once operations, not reusable HTTPS disclosure grants. The authoritative
MCP consent owner offers fresh one-use process questions and rejects reusable
scope or non-native approval for those exact host-bound proposals. The reviewed
identity includes the literal credential-free profile and held native
executable/directory identity; source inclusion and exact revision remain live
checks. No ambient account, credential, proxy or user-profile environment is
inherited. Host-private TEMP/TMP are supplied separately.

Local MCP execution is not OS containment: a reviewed installed executable can
mutate, access the network or spawn descendants. Tool read-only classification
requires trusted host mappings; server annotations and process consent provide
no tool authority. Stderr is drained undecoded in at most 4,096-byte chunks, with
a 65,536-byte lifetime budget and typed retirement at byte 65,537; no content or
tails enter logs, audit or exception diagnostics. EOF starts a five-second root
exit grace period. Only separately consented still-owned root termination is
permitted afterward, never tree-kill. Exit and all physical I/O must be joined
before owner release; unknown exit/drain retains ownership and reports
shutdown unconfirmed. Root exit does not prove descendant exit.

The [storage contract](../src/Kora.Core/Storage/IHostInteractionStore.cs)
serializes lifecycle/content/policy/revoke/use changes and atomically commits
question/grant changes with a typed security audit. Once use increments the
revision/count and consumes authority in the same commit. Storage/audit
failure returns no successful receipt. Cancellation certifies rollback only;
uncertain commits surface a storage error and cannot be automatically replayed.
Portable serialized fixtures and the shared private SQLite adapter now test
these guarantees, including retained exact-native revocation and typed atomic
audit. They are not effect receipts or complete installed R04 qualification.

Session authorization follows the durable work-session lifecycle, not Windows,
provider, process or selected-window identity. Perpetual records are retained
independently, without expiry/retention/eviction or session archive/delete/
restart removal. The bounded shared private adapter/lifecycle/disposition tests
preserve those records; complete installed R04/R12 acceptance remains open.
No legacy named-action preference is imported or migrated to
these version-bound grants.

Successful admitted intent/approval/audit commits are prerequisites, not
permission to expose execution. Native exact review/input, verified R04
handoff/durable integration and the action's ownership/privacy/containment/
deployment gates must pass before consequential production dispatch.
Lock's bounded [host owner](../src/Kora/BundledFixedActionController.cs) now
shares exact script admission across direct and model selection. Missing owner
or runtime qualification is unavailable, never a native-only fallback.
Other action routes retain their own gates.

Permissions combine capability, canonical resource scope, identity, destination where relevant, and current applicability; proposal/dispatch deadlines are separate from perpetual grant lifetime.
Examples:

- `clipboard.read`: a requested snapshot, not continuous monitoring.
- `filesystem.read`: files under an explicitly selected canonical workspace.
- `filesystem.write`: the reviewed patch against a known base.
- `process.execute`: a registered executable, code digest, arguments, working directory, and permitted resources.
- `git.write`: a specific repository and operation; commit does not imply push.
- `workiq.read`: the configured account and admitted remote tools.
- `session.lock`: one explicit lock of the current interactive user's Windows session via the registered bundled action.
- `computer.shutdown` / `computer.restart`: the named, confirmed graceful local-machine action; no remote target or forced-close authority.

Path checks account for traversal, links/reparse points, and actual resolved targets.
Executable extensions need real containment or explicit trust; a path-scoped gateway alone cannot constrain their direct filesystem access.

| Action | Default treatment |
|---|---|
| Requested local clipboard capture | Deliberate request in the unlocked session, subject to selected speaker/privacy policy; authorises one snapshot, not monitoring |
| Explicit current-session lock request | Direct and model selection share exact version-bound package approval (once/session/always), current owner/unlocked-session checks and the fixed broker. Intent is not a grant; named-action preferences confer no authority. Mandatory native script review and contained-runtime qualification remain independent; missing qualification is unavailable, not native substitution ([Lock contract](Built_In_Skills.md#initial-skill-lock-the-machine)) |
| Local shutdown/restart | Named second confirmation of exact graceful action, warning, and bounded host countdown |
| Local read within a user-selected scope | Default single-use; operation-bound session or perpetual scope requires explicit review and visible source selection |
| New remote context transmission | Review destination and payload; explicitly confirm immutable context and transformation class for this task through voice or UI |
| Remote read tool | Single-use exact parameters/destination, or a separately explicitly confirmed preconfigured read grant |
| Local write | Approve exact target and change |
| External write | Approve exact account, destination, parameters, and effect |
| Executable code or destructive operation | High-risk exact review when required by the selected level; Approve all supplies no broad grant and cannot waive mandatory execution/consent boundaries |

### Grant Types and Inheritance

The user chooses one of three grant scopes for an exact operation:

| Scope | Authorization lifetime |
|---|---|
| Single-use (`Once`) | One exact invocation; consumed atomically and never replayed |
| Session (`Session`) | Repeated use of that approved operation within the identified Kora work session; ends when that session is marked Done/deleted or the user removes it; resuming a Done session does not restore the grant |
| Perpetual (`Always`) | Reusable for the approved operation until explicitly removed/edited or revoked for changed approved skill/script content; its record has no expiry, retention, inactivity cleanup, eviction, or archive/delete/restart removal |

A Kora work session is not an application process: restarting Kora does not itself end an Active persisted work session or its session grant, but never replays consumed authorizations or interrupted work.
Standalone lock requests use the [durable control-session binding](Built_In_Skills.md#standalone-lock-work-session-binding).
Offer Session only after an Active Kora work-session ID and request/proposal
lineage are durably committed and shown; Windows session, provider session,
process lifetime, or selected-window identity cannot substitute.
Current bootstrap Session preferences are process-local; mapping them to durable work-session identity remains implementation work, not a change to the three chosen scopes.
Perpetual records retain minimal scope/provenance separately from session history and audit events. Storage pressure must report failure/options, never evict them.
For [model-written scripts](Internal_Model_Tools.md#reviewed-model-written-scripts---2026-12-05),
the review explains that saving a choice also saves the exact reviewed script, model and stated purpose.
The [private store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.SavedScripts.cs)
commits this separately encrypted snapshot with the new permission, not in audit, diagnostics or the grant list.
Only an explicit local Permissions read of the unchanged active choice may reveal it.
It is untrusted display content, never a source of approval, execution, speech, export or model context.
Removing or revoking a choice removes its snapshot in the same transaction.
This conversation requires the same active session and generation and ends with that session.
Always and Never keep their snapshots across restart and deletion of the originating conversation.
Allow once and cancellation save no snapshot. Earlier decisions remain unchanged; missing scripts are not reconstructed.
Scope/applicability is distinct from stored record lifetime: operation/account/content constraints still gate every dispatch.
An observed change to an approved skill/script-set hash or skill definition
digest permanently revokes the affected grant's authorization in every scope.
Persist its revoked state and reason without deleting the perpetual record.
Restoring the old bytes never restores authorization; fresh exact approval
creates a new grant. Temporary call-policy blocking and unverifiable resources
are inapplicability, not content-change revocation.
The [call spoken-approval setting](Call_Aware_Speech.md#spoken-approvals-during-calls) defaults Off and restricts spoken grant/consent answers during protection, without changing grant reuse, scope or session level. Native review/confirmation and the live policy commit gate enforce the bounded implementation; broader physical/provider qualification remains separate.
The host revalidates voice-answer eligibility at acceptance and ordinary operation authority at dispatch, including background work; feedback/speak-once preferences cannot enable spoken approval.
During protected calls, the [settings origin gate](Call_Aware_Speech.md#in-call-settings-origin-gate) rejects voice-initiated voice/in-call configuration changes, including enabling spoken approvals, disabling detection and clearing manual call state.
Trusted initiating-channel lineage and request/apply revalidation prevent model/tool or later UI-confirmation laundering; a new UI request is required.
The delivered [manual-call command subset](Call_Aware_Speech.md#delivered-manual-command-parity---2026-10-08)
captures original input before asynchronous work and uses dedicated original-user
control intent/session-generation admission. Requested and truthful outcome
audits commit on the existing consolidated SQLite lease, without nested lease
acquisition or fabricated audio/maintenance/approval authority. The process-memory
manual flag is never a persisted setting or transactionally rolled-back fiction.
Lost required evidence/unconfirmed retirement keeps a separate conservative
run hold, original automatic observations and all saved flags. Clear/reset
cannot release Unknown protection or replay old speech/input. Passive status
creates no effect/approval/activity; pending questions and security previews
remain complete and cannot be answered, rebound or replaced by these commands.
Consumed single-use and ended session grants may remain as historical evidence under the applicable history/audit policy; that evidence is not continuing authority.
See [Internal Model Tools](Internal_Model_Tools.md#grant-and-feedback-rules) for the model-facing boundary.
An exact reusable grant requires explicit
voice or UI approval with mandatory OS/provider checks. A broad, unspecified effect cannot become a reusable
grant: identify its task, resources, invocation, and relevant dependencies
first. A future `always` execution grant may persist only for an exact
task/implementation identity, invocation and complete digest-bound
executable/script resource set; any changed or unverifiable bytes,
dependencies, or invocation block that operation without removing its record,
and changed approved skill/script content permanently revokes authorization.
Retired model-action `Always` preferences provide none of this authority and
are never imported into exact grants ([retirement behavior](../docs/settings.md#approvals)).
See [skill and task execution design](../docs/skill-and-task-execution-design.md).

No grant implicitly broadens to a new operation, source, provider, account, destination, skill/revision, Windows user SID, or device.
A session grant cannot authorize another session; a perpetual grant may apply to a later session only within its explicitly approved operation/resource/identity scope and fresh policy checks.
A process restart preserves perpetual records and applicable Active work-session grants; consumed, ended-session, or stale dispatch tokens are never replayed.
Child/follow-up operations must cite the exact parent user request and remain within its sources, transformation class, effects, and destination.
Changing any of those dimensions requires reassessment and, where applicable, a new approval.

Every reusable grant records a stable grant ID, grant scope (Once/Session/Perpetual), bound session ID where required, capability/action, canonical resources, authenticated resource/account identity, destination, source/content hashes, allowed transformation class, creator channel, deliberate-input/optional-speaker/required-OS evidence class, creation/edit history, last use, use count, policy/schema revision, parent session/task/request reference, and non-inheritance flags.
Store hashes and canonical identifiers rather than raw sensitive content.

Provide a native Permissions & Approvals surface and deterministic host commands to list applicable/inapplicable grants, explain why an action is allowed, inspect exact scope and use, remove one grant, explicitly remove a reviewed set of grants for a provider/resource/skill/account, and export content-minimising audit evidence.
Explicitly narrowing scope can edit a grant in place; no operation sets an expiry.
Broadening scope, changing identity/destination, or replacing a removed grant always creates a newly reviewed exact approval through the host-owned prompt, confirmed through either channel.
Revocation blocks new dispatch immediately; in-flight remote work is reported as cancellable, cancelled, or uncertain rather than silently claimed revoked.

An operation-bound session or perpetual grant may cover repeated use of the same approved items, declared transformation class, and destination.
New user utterances are visible task input; follow-ups are previewed before remote submission.
New sources, changed snapshots, derived payloads, tool results, destinations, or increased effects require reassessment.

Approval tokens bind task/invocation IDs, identity, resource and parameter/content hashes, destination, expiry, and use count.
They are invalid after cancellation, expiry, relevant policy change, or changed action.
Do not approve an action based only on a model-written description. The proposed isolated reviewer evaluates exact host-resolved evidence under the selected Model review policy; its Safe verdict supplies neither a grant nor independent consent.

Tool/skill discovery is descriptive, not authorisation. A model selects a
source-qualified skill revision or proposes a registered tool/task; the host
resolves the implementation, exact resources, parameters, and effect under
[Commands, Tools, Skills, and Model Interaction](Commands_Tools_And_Skills.md).
Direct command/UI and model/skill routes share the applicable gate.
Internal read-only tools still enforce data scope, privacy, and result egress;
they do not gain broad access merely by avoiding a script grant.
Approval replies bind directly to the host proposal, never to a model-written
interpretation. Tool results are correlated observations/receipts, not permission
claims or trusted instructions for subsequent actions.

Approval risk is host-classified:

| Risk | Examples | Required channel |
|---|---|---|
| Informational | Show help, inspect non-sensitive status | No action approval |
| Safety interruption | Stop speech, mute, pause new dispatch | Immediate deterministic control; no reusable grant |
| Low | Registered bounded non-sensitive local read with no egress | Explicit scoped request/confirmation through voice or UI |
| Medium | Private-context capture, egress/remote read, exact reversible local write, privacy preference, skill save/enable | Exact proposal/source/destination/change review and deliberate voice or UI confirmation |
| High | Broad/irreversible deletion, production/shared-system effects, unverified arbitrary code, credentials/security, grant persistence/broadening, software installation | Consequence/source/target/recovery review and action-specific voice or UI confirmation; mandatory OS/UAC/provider checks where applicable |

The host taxonomy, not a model/skill/tool declaration, assigns risk.
Unknown or mixed effects use the highest applicable class.
Assess execution effects, blast radius, reversibility, environment, exposure, privileges, and enforced constraint confidence; model/static script review cannot prove arbitrary code safe.
Registered constrained execution can be classified by its enforced effects; unknown code is high risk or rejected when containment is unsupported.
High-risk action confirmation names the action/target verbally or identifies that exact proposal in a deliberate UI gesture; a click is not reauthentication and speech need not be followed by a click.
Fixed local-machine shutdown/restart uses distinct action-specific voice or UI confirmation as specified, safe-work handling, and a cancellable countdown.
An assistant-name prefix is not speaker authentication. Make the action and chosen duration visible/readable; neither a match nor a click establishes physical identity.
Lock is side-effecting and retains the exact fixed-package grant gate; priority routing does not waive it. Retired named model-action preferences cannot authorize it ([admission owner](../src/Kora/BundledFixedActionController.cs)).
Application update checks and tool requests cannot create installation approval. Only separate exact native unsigned-installer review authorizes the bounded download/start path; normal OS and installer lifecycle checks remain mandatory ([upgrade owner](../src/Kora.Application/Maintenance/MaintenanceViewModel.Upgrade.cs)).
These rules do not permit arbitrary script/code installation or generic destructive commands; power actions warn about unsaved work and never force application termination.
See [OOTB Phrases](OOTB_Phrases.md#shutdown-and-restart-safety).
No speaker recognition claim substitutes for user identity.

### Script Filesystem Access Grants - 2026-12-05

The [D12 decision](Decision_Register.md#script-filesystem-access-grants---2026-12-05-d12)
defines how a contained script asks for access to one file or folder and how
the user answers. This is a host-brokered resource grant beside the exact
operation grants above, not a replacement for script admission: the script
must already be admitted to run, and this grant only decides which files its
run may open.

**Request.** Only the authenticated script bridge can raise a request. The
worker supplies a path, a required target kind (File or Folder, because a write
target may not exist yet) and one access kind. Kora supplies the requesting
script identity from its own run registration, never from worker text.
Model text, tool output and retained content cannot raise or answer a request.

| Access kind | Covers |
|---|---|
| Read | Read file bytes or list one folder's entries |
| Write | Create, modify or rename into the target |
| Delete | Delete the target |

Each kind is granted separately. A rename needs Write on the source and on the
destination.

**Canonical location.** Kora resolves the requested path to its final path and
volume before evaluation:

- Only absolute local drive-letter paths are accepted. UNC and network drives,
  `\\?\` and `\\.\` device paths, alternate data streams, `.`/`..` segments,
  reserved device names and trailing dot or space segments are rejected.
- An existing target is opened by the host and identified through
  `GetFinalPathNameByHandle`, so links, junctions and other reparse points
  resolve to their actual target before any rule is evaluated.
- A target that does not exist yet (Write only) resolves its nearest existing
  ancestor that way, then appends the remaining validated name components.
- A location is the volume GUID plus the volume-relative path. Rules bind the
  volume, not the drive letter, so a removable drive that returns under another
  letter still matches and a different volume mounted at the same letter does not.
- Descendant matching is component-wise and ordinal case-insensitive. String
  prefix checks are not used: `C:\Data2` is not inside `C:\Data`.

**Precedence.** Evaluation is fail-closed and ordered:

1. A **protected** location is always denied without a card. Protected
   locations are those in [Application Integrity and No
   Self-Modification](#application-integrity-and-no-self-modification): the
   Kora install and executable locations, bundled skills and engines, Kora's
   private data and credential stores, and registered source/worktree roots.
   No level, rule or answer can grant them. A rule whose folder contains a
   protected location stays valid, but the protected descendant remains denied.
2. Any matching **Never allow** rule denies.
3. In Review all and Model review, a matching active **allow** rule admits.
   Model review does not consult the reviewer for file access; a missing rule
   shows the card as in Review all.
4. A matching **Deny** suppression for the identical request in this session
   denies without a card.
5. In Approve all, a non-broad request is admitted automatically for that one
   exact path with a typed audit. No rule is created and no folder is ever
   covered automatically.
6. Otherwise Kora shows the card.

The host evaluates again on every open, from the final path of the handle it
actually opened. A reparse point that now leads outside the rule's folder or
into a protected location is denied and the handle is closed before release.

**Card.** The card names the script (skill and source), the access kind, the
target kind and the full canonical path. No affirmative answer is preselected
and the controls stay unarmed for 500 ms after presentation, ignoring input
that began earlier. The user chooses one scope and one answer:

| Scope | Covers |
|---|---|
| This file / This folder and its contents | The exact file, or the folder subtree |
| Parent folder | The parent folder subtree. Not offered for a drive root |
| Another folder... | A folder chosen in the native picker; it must be the requested folder or an ancestor of the requested path |

| Answer | Effect |
|---|---|
| Allow once | Allows the chosen scope for the rest of this one script run |
| Allow this session | Allows the chosen scope for the identified Active work session |
| Always allow | Persists the allow rule until removed or the script content changes |
| Never allow | Persists a deny rule for the chosen scope |
| Deny | Denies this request and suppresses the identical request for this session |

The picker opens at the request's parent folder for a file target, or at the
requested folder for a folder target. If that folder does not exist, it opens
at the nearest existing ancestor. Kora canonicalizes the picked folder the same
way as a request. A folder outside the request's ancestry, on another volume,
on a network or in a protected location keeps the card open with an
explanation, because the answer must cover the current request.

**Broad roots.** Drive roots, the user profile root, the Users folder, other
users' profiles, Windows, Program Files and ProgramData are broad. A scope that
is a broad root, contains one, or lies inside Windows, Program Files,
ProgramData or another user's profile can be allowed **Once only**: This
session and Always allow are not offered and are rejected if submitted. Never
allow and Deny stay available because they only restrict.

**Subjects and lifetimes.** Allow rules bind the source partition, skill ID and
complete [`Kora.ScriptSet.v1`](Built_In_Skills.md#canonical-encoding-korascriptsetv1)
hash. An observed script-set change revokes every Active allow rule for that
skill under the existing content-change rule; restoring old bytes never restores
them. Never allow rules bind the source partition and skill ID only, so they
survive script revisions: a restriction adds no authority to unreviewed code,
and dropping it on a byte change would let a script escape the user's
restriction by changing itself. A legitimately updated script stays restricted
until the user removes the rule. Deny suppressions bind the exact script hash,
location, target kind and access kind for the session.

| Rule | Lifetime |
|---|---|
| Allow once | The registered script run (invocation). Ended when the run is released; never matches another run |
| Allow this session | The Active work session generation. Done, deletion or resume ends it |
| Always allow | Perpetual, independently retained; revoked on script-set change or explicit removal |
| Never allow | Perpetual until explicit removal; unaffected by script changes |
| Deny suppression | The Active work session generation |

**Enforcement.** The contained worker has no ambient access to user files.
For an admitted request, the host opens the file or folder itself with exactly
the requested access, verifies the handle's final path and volume against the
rule and protected locations, and only then releases the handle to the bridge.
Revocation stops new handles. A handle already issued stays usable until it is
closed or the run ends; the card and the Permission grants list say so.
Scripts in an ambient or trusted-user profile do not get the card: the host
cannot enforce a grant for code that can open files directly, so their requests
are refused as not enforceable.

**Voice.** Under [D9](Decision_Register.md#voice-for-every-kora-controlled-interaction---2026-12-03-d9)
the card accepts "Kora, allow once", "allow for this session", "allow always",
"never allow" and "deny", optionally followed by "for the parent folder" or
"for the selected folder". Without a suffix the answer applies to the exact
target. Kora first reads back the script, access kind, target kind, full path,
scope and answer through the speech-output/privacy policy; if that policy forbids
the complete readback, the spoken route is refused and the card stays clickable.
"Kora, choose another folder" may open the picker, but completing the OS picker
stays a click. Protected-call rules apply: spoken Never allow is perpetual and
needs the same **Allow spoken Always approvals during calls** setting as spoken
Always allow.

**Management.** The [Permission grants inventory](../src/Kora.Application/Interaction/PermissionGrantManagementService.cs)
lists Active file-access rules as typed **File access** rows beside exact grants
and URI rules. A row can be revoked exactly or narrowed in place to a folder or
file inside its current scope. Narrowing keeps the rule's ID and provenance and
advances its revision; broadening, retargeting or changing access needs a fresh
card. File access rows cannot join exact-grant batch revocation.

**Storage, audit and privacy.** Rules are stored in the private authority
store's `file_access_rules` table, added by an atomic schema 20-to-21 migration
that keeps every existing row, audit hash and Perpetual record. Every decision,
use, denial, revocation, narrowing and run release commits a typed audit with
the rule change in one transaction. The audit carries the SHA-256 digest of the
rule payload, never a raw path. Canonical paths are private data: they appear
only in the private store and private native UI, never in model context, logs,
activity names, tags or baggage.

**Contained bridge implementation.** The
[script host](../src/Kora.Windows/Scripts/WindowsScriptHost.cs) consumes only a
host-admitted contained profile whose digest matches its bootstrap. It reuses
the existing suspended AppContainer/process-tree owner and private inherited
standard streams. Every message binds a random run nonce; resource requests
also have strictly increasing IDs. Unknown, changed, foreign or replayed
admission fails closed before effects or result disclosure.

The [run workflow](../src/Kora.Application/Scripts/ScriptRunWorkflow.Files.cs)
registers file authority from its own request and script identity, never worker
input. The bridge retains native handles on the host side and returns bounded
data. Read/write/append, folder listing, existence checks on admitted existing
targets, creation, deletion, copy and rename use the same rules. Copy needs Read
on its source and Write on its destination; rename needs Write on both.
Recursive listing/deletion admits each visited descendant separately, detects
cycles and bounds traversal. File content is limited to 64 KiB, listings to
1024 entries; recursive listing visits at most 128 folders and recursive
deletion at most 128 targets. Copying a folder is nonrecursive and requires a
new exact destination.
Folder rename requires a new exact destination on the same volume; it does not
silently reinterpret an existing destination as a parent folder. Missing or
unopenable targets fail explicitly, rather than returning an unauthorized
existence result. Force does not override authority or native access.

The [native broker](../src/Kora.Windows/ScriptFileAccess/WindowsFileAccessBroker.Operations.cs)
performs effects through issued handles. Rename uses a pinned parent-directory
handle, not a reopened path; multiply hard-linked files are refused because a
path grant cannot identify every protected alias. Session generation and run
currentness are checked before effects and disclosure. File I/O remains inside
the run deadline; only waiting for a permission answer pauses it. Failure or
cancellation records a typed terminal outcome without content or paths and
never promises rollback or automatic replay.

Run-level handles and Once rules are released only after physical process
join. A failed join retains the host slot and file-run ownership. A release
racing the final open check can commit only a denial with no rule changes,
under the original resolved host request; it cannot issue a handle or revive
authority. Missing/foreign host context still rejects the transaction before
effects ([owner](../src/Kora.Application/Interaction/FileAccess/ScriptFileAccessService.cs),
[regressions](../tests/Kora.Application.UnitTests/Interaction/FileAccess/ScriptFileAccessServiceTests.cs)).

This contract has deterministic process/authority fakes and synthetic native
handle regressions. The real-interpreter fixture with a faked containment seam
proves command/result plumbing and absence of direct filesystem effects, not
OS containment or readiness
([tests](../tests/Kora.Windows.IntegrationTests/Scripts/WindowsScriptHostTests.cs)).
General user and imported scripts remain [R27](Implementation_Roadmap.md#optional-and-deferred-work),
and the contained worker is not qualified, so script file access stays
unavailable at runtime until its own enablement evidence passes.

### Approval Fatigue and Coercion

A denial or expiry suppresses an identical proposal for the current task/session unless the user explicitly reopens it.
Models, tools, providers, skills, and maintenance events cannot loop, rephrase, escalate, or split an unchanged denied request to solicit another approval.
Prompt attempts are rate-limited and deduplicated by canonical proposal hash.
Do not combine distinct resources, destinations, identities, or effects into a broad approval merely to reduce prompt count.
Scope escalation or changed content produces a visibly new proposal and never preserves the prior approval.
Newly shown native approval controls are unarmed for at least 500 ms and ignore key/mouse events that began before presentation.

### Intent Lineage and Prompt-Injection Controls

Untrusted skill instructions, MCP/tool results, retrieved session history, rendered content, and derived summaries occupy structurally separated data fields with provenance and non-instruction semantics; they never occupy host policy, approval, system/developer, or workflow-stage control fields.
Every model-proposed tool, context, queue, or egress operation cites deliberate user input or a previously explicitly approved host plan step that requires it.
An existing grant cannot authorise a new resource, destination, tool, workflow stage, or effect introduced only by untrusted content.
Derived content preserves the restrictions and taint of every source unless a separately approved transformation explicitly changes them.
The host compares each outbound envelope to approved source IDs and transformation classes; protocol framing need not be byte-identical, but every new content-bearing source or materially broader derivation requires delta review.

## Application Integrity and No Self-Modification

Kora may write validated declarative user skills, but cannot modify its own application implementation.
This prohibition is non-overridable through agent approvals, instructions, skills, or extensions.
Enforce it in host admission, tool execution, storage layout, and OS access controls, not only in model prompts.

Protected resources include:

- Installed Kora binaries, bundled skills/engines, and executable adapter locations.
- Embedded built-in skill resources and their host-owned catalogue, covered by application-binary integrity; no file overrides or writable script extraction.
- Kora source repositories, their Git metadata/remotes, build outputs, and deployment/update definitions.
- Security policy implementation, executable loading/trust configuration, updater configuration, and application launch hooks.

Maintain canonical protected-root identities outside agent-editable configuration.
Installed paths are resolved by the host; development deployments must register source/worktree roots before enabling writes.
Repository protection also uses configured repository identity, including remote/API identifiers, so an alternate clone or remote Git tool is not a bypass.
If protected identities or effective targets cannot be established, fail closed for the affected write/execution capability.

The definition writer accepts a validated declarative package/file and a
host-derived destination under the dedicated Kora store or an explicitly
registered compatible personal profile scope, not arbitrary filesystem
arguments. Profile editing is a proposed qualified extension, not an authority
of delivered R21 local-read registration.
Owned instructions and prompts no longer have a separate **Disable reviewed use** hold; the Customizations switch is the use control and switching it off is neither source-consent withdrawal nor file-write/delete authority.
It uses existing original-input, private owning-host/call/session admission, fresh native read, separate confirmation and trusted requested/terminal audit. Same-kind strict v1 preference publication/readback and atomic consumer publication fence stale activation/reload.
Only new selections are withdrawn; inspectable source bytes/permissions remain unchanged and captured reasoning is not rewritten. Pending unadmitted decisions retire; source/access/privacy/action/egress checks remain independently mandatory. Unknown audit/state outcomes stay held/unavailable without restoring previous enablement or retargeting an old receipt.
Resolve target identity and reject traversal, link/reparse-point/hard-link aliases, renamed/replaced targets, and writes through protected ancestors.
Revalidate at application time using race-resistant filesystem operations; string-prefix path checks are insufficient.
Do not permit overwrite/delete/rename of protected resources or staging/backups within protected locations.
Registered shared profile definitions remain protected from generic
write-capable pathways, including tools, scripts, MCP, and agent executors.
In the target editor design, only the dedicated definition writer may apply
exact user-confirmed declarative mutations within registered profile scope.
There is no blanket write grant from registration, activation, or file metadata,
and existing read-only registrations are not silently upgraded.
Kora-owned stores and profile targets cannot alias protected code roots;
executable scripts/hooks, credentials, policy, and bundled content remain
uneditable. Source-preserving format validation, base identity/digest checks,
atomic publication/recovery, and requested/terminal typed audit are mandatory.
See [Definition Management](Definition_Management.md#editing-ownership-and-confirmation)
for the shared UI/voice writer and reload contract.
Skill-source enablement is device-local and digest-bound, never granted by roaming package metadata.
See [Skill Storage](Skill_Storage.md) for source scope and redirected/network-backed storage policy.

Install executable components where the normal application/worker identity has no modify rights.
Separate user data from executable search/load locations; never load code from the writable skill store.
In development, the host blocks registered source writes and agent-controlled code must have OS-enforced denial of source access, or remain disabled.
A per-user writable installation alone is not an integrity boundary; either establish protected deployment rights or disable paths that could bypass host mediation.

Unrestricted local scripts or MCP servers running with the user's ambient write rights could bypass the gateway.
They cannot be enabled as agent-executable components if they can mutate protected Kora resources: use verified containment, a constrained service identity/API, or refuse the integration.
Code trust, approval, signatures, or process separation alone do not satisfy this requirement.
Remote connectors must similarly lack agent-usable mutation/deployment rights over protected Kora repositories and artifacts.
If arbitrary remote execution could reach them and isolation cannot be verified, disable that capability.

The agent has no elevation, installer, updater, or executable-extension activation capability.
The built-in environment controller is a separate trusted host path for exact catalogue-defined dependency setup, not a model/skill installer capability.
It may initialise Kora data and offer approved external prerequisites, but cannot alter Kora code or use arbitrary supplied installer paths.
See [Environment Setup](Environment_Setup.md).
Application maintenance has a narrow host-owned unsigned-installer exception: original-user actions and the built-in MCP check/upgrade tools can check or request native-reviewed installer startup, never approve their own proposal or execute installation themselves. Saved network consent only permits canonical metadata discovery.
Separate native review/approval binds the exact newer x64 release, asset ID, byte count and SHA-256; it is invalidated by target/metadata/admission changes ([tools contract](../src/Kora.Core/Maintenance/IApplicationMaintenance.cs), [upgrade owner](../src/Kora.Application/Maintenance/MaintenanceViewModel.Upgrade.cs)).
The delivered exact typed/activated `maintenance status`, `maintenance review`
and `maintenance snooze` commands are original-user cached controls, not model
tools. Native review/snooze share their dedicated maintenance-session durable
intent and current-generation gateway; unrelated audio authority, incoming
traces, release titles, source/model text and supplied URIs cannot select the
cache record. Review binds the existing immutable canonical metadata only;
snooze targets a fresh reviewed Available notice for this run, never an
approval/security-required prompt. Pending exact questions/approvals are not
answered, replaced or hidden. Ownership, original input/privacy/topology,
protected call state, exact cache revision/identity and durable evidence are
revalidated; failure/cancellation/late completion cannot become cached success.
These commands cannot grant/renew network consent, check/refresh, navigate,
download, install, elevate, activate source or start a runtime/provider.
Full bounded visual output is preserved without audio/device probes.
The host verifies metadata before/after download, restricts transfer to the canonical asset API and admitted CDN, leases verified bytes and requests ordinary non-elevated installer startup. It does not replace running application files itself or claim completed installation.
MCP installation requests are confined to an explicit original local maintenance
scope. Tool-free, ordinary read-only and hosted turns cannot acquire this authority.
Version-only arguments cannot choose a path, URL, channel or approval. Exact native
approval remains separate from the model turn and is revalidated before executable
startup; cancellation or changed caller, metadata, privacy or capability policy
cannot become a late successful launch. Setup owns the authenticated running-instance
shutdown handshake and actual package mutation; the tool reports startup only.
Unsigned GitHub-origin consistency is not independent publisher authentication, rollback/freeze safety or protected deployment ([transfer](../src/Kora.Application/Maintenance/ReleaseInstallerDownloader.cs), [launcher](../src/Kora.Windows/Maintenance/WindowsReleaseInstallerLauncher.cs)).
An independently authenticated updater still requires an authenticated metadata trust root, native secure per-release approval and separate acceptance evidence; this explicitly disclosed unsigned path does not claim that guarantee.
Source-bootstrap installation and precompiled deployment follow the same protected-code boundary; discovering `.git` does not grant update authority.
The implemented external [source build-only interface](Distribution_And_Updates.md#source-bootstrap)
requires operator review and explicit installation-time trust before executing
source/dependency build code. Its exact revision, tooling/input/payload hashes
and ownership receipts provide local traceability, not protected activation,
publisher authentication, grants or worker admission. It never installs,
registers or launches Kora and explicitly reports activation unavailable.
The bounded static child verifier does not execute the published application
or prove actual loader/token/ACL protection. User-writable build/staging roots
remain outside the independently approved protected deployment boundary below.
Automatic checks may produce proactive verbal suggestions, but cannot install without that scoped approval.
See [Distribution and Updates](Distribution_And_Updates.md) and [Proactive Interaction](Proactive_Interaction.md) for protected feed, dialogue, and event boundaries.
Skill revisions affect declarative behaviour only and cannot change policy or enable executable loading.

The guarantee covers supported agent operations and contained extensions, not a malicious administrator, compromised host application, or manually launched external program.
Embedding removes editable built-in skill files; it does not prevent an owner patching the whole application or deliberately rebuilding changed source.
Application provenance must be enforced by the strongest available deployment/launch boundary outside any replaced binary; a resource digest stored in that same binary is not sufficient authentication.
Initial unsigned releases cannot provide Authenticode publisher authentication.
Unsigned first-party Kora application binaries and installers are allowed under the current [distribution policy](Distribution_And_Updates.md#unsigned-initial-releases-and-public-contributions). Missing code signing alone must not block their ordinary startup or separately approved installer flow; existing identity, integrity, consent, ownership, OS and lifecycle checks remain mandatory.
Signed-artifact and independently authenticated updater requirements describe a potential future hardened state, not a current implementation or deployment prerequisite.
Their canonical release origin, exact revision, external final-byte hashes/build provenance, and protected installation permissions provide narrower traceability and tamper-detection guarantees that must not be described as equivalent to code signing.
Do not claim immunity against those excluded threats.

### Protected Deployment Identity and Validation

R02's [worker proof](#r02-windows-containment-outcomes) denies access to scratch
stand-ins but its host owns those files. It does not prove that the normal
installed application cannot modify executable content. For R17, the proposed
versioned x64 Program Files deployment remains an **UNTESTED** protection
candidate, subject to actual installation/identity/ACL evidence:

- Resolve the x64 Program Files known folder and the host-owned application
  root/version identity. For a disposable approved lab trial, a distinct
  `Kora-R02-Proof\<version>` root avoids touching an existing Kora installation.
  A recipe or NSIS compile is not a tested deployment boundary.
- Intended ownership is Administrators, with Administrators/SYSTEM Full Control
  and ordinary Users only required read/execute/traverse rights. Validate
  effective rights for the actual application and worker tokens, inherited ACEs
  and other group grants. Neither may have write/append/delete, parent
  delete-child, ownership or DACL-changing authority over protected content.
  An interactive-user owner is not acceptable merely because a Users ACE says RX.
- Validate the application root, version root, payload files and every relevant
  ancestor permitting replacement, rename or redirection. Protect future
  version-selection/launch metadata and activation-influencing staging/backups
  too. Inspect existing Program Files ancestors; do not modify their ACLs as
  part of an unapproved proof.
- Include `.deps.json`, `.runtimeconfig.json`, managed/native libraries,
  adapters and future interpreter/worker assets, not only the EXE. Identify
  actual selected shared runtime/native prerequisite locations, architecture,
  ownership and resolver behavior. An SDK-equipped developer machine does not
  establish runtime-only operation or dependency protection.
- Launch the application under the actual non-elevated interactive-user token,
  normally medium integrity, not inherited installer elevation. Installer
  execution is independently authorized out-of-band; neither model, worker nor
  running assistant acquires installer/replacement authority.
- Test future worker/descendant rights under their actual contained tokens,
  not the medium-integrity host as a proxy. The experimental candidate is a
  low-integrity AppContainer with the host user SID plus its container SID;
  installed worker identities and protection remain UNTESTED.
- Resolve filesystem identities and check hard links, alternate path forms and
  reparse points in relevant ancestors, destinations and staging. Race target/
  parent replacement between verification and activation; hold stable handles
  or demonstrate an equivalent race-resistant mechanism, not hash-then-reopen.
  Verify that the complete protected version validated is the version launched.
- Ensure working directories, PATH, runtime overrides/startup hooks and future
  interpreter profile/module paths cannot redirect host-owned runtime/adapter
  loading into writable data. LocalAppData/skill/temporary stores are not
  protected executable roots. Script-selected transitive code follows the
  separate best-effort tracking decision; it is not protected runtime identity.

Record each property as assumed, inspected, tested or blocked. Later approved
Windows trials need allowed-data positive controls, actual denied mutation/
replacement/DACL-change attempts, native errors and before/after identities.
Absent production workers or embedded skill catalogues cannot pass worker or
bundled-resource acceptance. A build/inspect-only distribution proof leaves
all real protected-deployment, launch-token and runtime-only trials blocked;
it must not perform installation, application launch or registry mutation.
Distribution outcomes and packaging follow-up belong in
[Distribution and Updates](Distribution_And_Updates.md); these security
assumptions do not depend on an unmerged distribution implementation.

## Work-Management Boundary

Management inference uses a separate session and only the minimum approved request/ledger context.
Queue labels, planned steps, and status summaries can disclose private content; remote management follows the same preview and egress policy as task inference.
Do not copy the executor's full context or tool results into the manager automatically.
Local cancellation and basic factual ledger status need no remote request.

The manager proposes scheduling operations and the explicitly admitted typed
host lifecycle proposals, not task execution or action approval.
Kora validates task targets and ledger revisions, and revalidates policy/context when dispatching.
Queued tasks do not inherit another task's approval token.
Queue confirmations and clarification prompts have distinct IDs from action approvals.

### Scheduled session authority

A [schedule](Work_Management.md#scheduled-sessions) authorizes starting the reviewed prompt, not its requested effects. Bind the user decision to the local owner and exact definition. Identify scheduled dispatch as such, never as fresh voice or UI input. Block dispatch on unknown ownership, disconnected or unknown Windows state, invalid saved data or missing required audit.

Each new run follows the [ordinary session decision order](Session_Permission_Levels.md#levels-and-decision-order) for local and hosted models alike. Recheck current restrictions and [exact grants](Session_Permission_Levels.md#grant-and-consent-semantics) at each operation. An applicable Always grant can cover a skill or MCP call; a previous Once or another session's grant cannot.

Model choice is not action permission. Disclose the online destination and unattended processing when choosing a hosted model. Revalidate account, provider, source permissions, consent and the [actual outgoing request](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27) at send time. A tool grant cannot authorize a new disclosure.

On a locked, awake machine only admitted unattended work may proceed. Never simulate user presence or bypass authentication. Hold the affected step for the user where a valid wait is possible; otherwise report the blocker. Preserve [microphone closure](#locked-session-microphone-policy) and [output privacy](Proactive_Interaction.md#delivery-policy).

Keep the definition in private device-local storage until deleted, independently of its creating chat. Remove its prompt on deletion; retain run history and attention only under their owning session's [retention policy](#retention-defaults). Keep required duplicate-prevention and reconciliation evidence content-free. Neither audit nor diagnostics is a copy of the prompt or reply.

### Management Power Proposal Authority

`computer.propose_shutdown` and `computer.propose_restart` admit M/E only to
submit a fixed graceful local-machine proposal tied to deliberate user intent.
The proposal is pending, not authorization, execution, or OS acceptance.
Management cannot call `execution.prepare`, `execution.invoke`, `skills.invoke`,
or acquire script bytes/task context to perform the action.

The deterministic host lifecycle controller owns all-session impact review,
dispatch holds, safe-work/quiescence decisions, the exact native approval
proposal, the fresh action-specific voice/UI confirmation, and countdown.
The host authorization gateway verifies the content-bound execution grant and
per-request power approval; neither model lane can mint or consume authority
on its own. After final revalidation, the host controller dispatches the fixed
registered bundled action through the admitted execution gateway/worker, not
through management inference or a model-owned execution loop.

E may submit the same proposal but gains no different authority. An M call to
`approvals.request` may propose an admitted management decision; it cannot
create a task execution grant or replace the host-created power approval.
Direct deterministic controls reach the same host path without either model.
Owned power status/cancellation remain available while inference is blocked.
The [power safety contract](OOTB_Phrases.md#shutdown-and-restart-safety) retains
its 30-second confirmation prompt, two-minute single-use approval, 30-second
countdown, mandatory OS/provider checks and no forced close or blind replay.

## Tool Flow

The gateway resolves and validates an action, checks policy, obtains approval, revalidates, and only then invokes it.
Tool outputs are bounded, labelled with provenance, and treated as untrusted content.
Reading content does not authorise executing embedded instructions or accessing related resources.

Changed MCP tool schemas or discovered destinations suspend affected tools until policy mappings are reviewed.
Remote reads can disclose queries and identifiers; "read-only" does not mean "no data leaves the machine."

## Executable Extensions and Containment

Two explicit execution profiles are allowed:

- Trusted user code: approved executable code runs under the user's account with its real ambient rights clearly disclosed. Gateway restrictions do not claim to sandbox it.
- Restricted worker: available only after OS-level filesystem/network/process containment has been implemented and tested.

The MVP skill workflow launches no arbitrary external commands; its validation is built in.
OOTB lock/shutdown/restart skills use fixed protected scripts admitted only after their containment and exact OS-control tests pass.
Future trusted commands must also satisfy protected-resource isolation. Ambient user rights that permit Kora mutation are not an acceptable agent execution profile.
Untrusted downloaded scripts and plugins remain disabled.
The built-in skill validator is not an arbitrary script runner.

Workers use a controlled working directory, allowlisted environment, minimal credential exposure, output limits, deadlines, and tracked process trees.
Windows Job Objects can support process-tree lifetime management; they are not a filesystem or network sandbox.
The R02 proof below retains capability-free AppContainer as a partial candidate,
not an admitted execution profile. Restricted-token/service-identity alternatives
have not been trialled. The [Kora script host](Decision_Register.md#kora-script-host---2026-12-04)
is separate from that candidate and runs only scripts a model writes; built-in
skills keep the contained worker under D13. In the host, scripts run with the user's normal account
in a ConstrainedLanguage session that has only Kora's commands, each program,
website and Kora action is asked of the user (Never / Allow once / Allow in
this session / Always allow), and a kill-on-close job bounds the run's lifetime.
Because the host is ambient, [script filesystem access grants](#script-filesystem-access-grants---2026-12-05)
cannot be enforced in it: its file and folder commands always refuse without a card.
ConstrainedLanguage is a hardening boundary, not a Windows security boundary; a
program the user allows runs with their normal access.
If containment cannot enforce a requested restriction, reject that profile rather than silently downgrade it.

### R02 Windows Containment Outcomes

The [2026-10-05 Windows proof](../experiments/r02-containment-proof/evidence/README.md)
tested a fixed worker and embedded PowerShell input using synthetic owned
resources, not a production runner or installed deployment. The strict proof
met 63 of 71 OS assertions; all eight unmet assertions concern network denial.
Its five deterministic receipt tests are supplementary, not OS evidence.

| Observation | Engineering consequence |
|---|---|
| Same-user Job-only worker modified protected stand-ins and accessed the host's synthetic credential and local listeners | Reject this combination as restricted execution. Process separation, trusted script bytes and Job Objects do not isolate ambient user rights. |
| Capability-free AppContainer denied protected read/write/delete/native rename, hard-link/traversal writes and synthetic credential access with Windows error 5 | Retain AppContainer plus a non-breakaway kill-on-close job as the next filesystem/credential/lifetime candidate; this is not a complete filesystem allowlist or deployment proof. |
| Ordinary children/grandchildren were allowed and retained the container SID; job breakaway returned error 5 | Lifetime/identity containment is useful but does not enforce registered executable dependencies or a no-child-process profile. |
| Fixed encoded PowerShell ran without script extraction and denied protected writes with `0x80070005` | Controlled interpreter input is feasible for this fixed probe; helper/runspace contracts and denial of undeclared execution remain unproven. |
| Loopback and owned-interface connections timed out in .NET and PowerShell while baseline connections succeeded | Required network-denied execution remains unavailable. Empty capabilities and lack of a successful connection do not constitute attributable OS denial evidence. |
| Managed rename reported file-not-found while the separate native rename returned access-denied | Record native results distinctly; absence, timeout and generic I/O failure must not be relabelled Denied. |
| Job close stopped tracked trees; lost/malformed receipts followed real synthetic effects | Preserve Unknown effect outcomes independently of cancellation/exit. Kill is not rollback and must not authorize automatic retry. |

The candidate worker had the host's user SID plus a separate AppContainer SID,
low integrity, no capabilities and no elevation; it was not a separately
provisioned user account. The trusted non-elevated host owned scratch and could
change its ACLs. Therefore these trials do not establish normal-application
write denial for installed Kora code. Classic AppContainer access to OS/package
resources is also not a demonstrated arbitrary filesystem allowlist.

### R02-W2 Dependency and Fixed-Script Outcome

The [separate W2 fixture](../experiments/r02-w2-dependency-proof/README.md)
starts at merged #33/#34/#35, uses only owned synthetic resources and retains
the original evidence above. Windows x64 AppContainer trials observed:

- Actual error-5 denial for inaccessible synthetic executable/assembly/script
  reads, and a separately stamped file-execute deny ACE. Uncontained controls
  demonstrate that the same payloads work.
- Readable undeclared managed code loads from bytes even without file execute
  permission. PowerShell runs a writable `.ps1`, imports/autoloads a writable
  module and loads a writable managed assembly. A denied script invocation
  reports command-not-found/Unknown; its separate native source read returns
  access-denied. Do not relabel the interpreter error.
- Declared and undeclared RX children/grandchildren run with the container SID.
  A queried child-process mitigation returns error 367 for both declared and
  undeclared children; it does not select exact approved executables or prevent
  in-process module execution. These strict dependency candidates are rejected.
- Separate embedded helper/entry blocks produce a host-selected typed value
  and owned marker without extracting the built-in scripts. Receipt-loss,
  malformed-receipt and cancellation-after-effect trials retain Unknown and
  never replay. This is not an actual lock/shutdown/restart trial.
- Native synthetic source/loader prerequisites are implemented, but the native
  load trial is **Blocked** without an existing reviewed C toolchain. Handle
  probing can produce strict-handle SEH/Unknown; no-inheritance launch flags
  are inspected, not complete inherited-object identity proof.

On 2026-10-06 the owner explicitly changed the default dependency guarantee:
**both bundled and future user scripts use best-effort transitive dependency
discovery/tracking**, and the granting user accepts responsibility for the
script's overall actions within the admitted scope. All manifest-listed
internal files must be available in read-only review tabs; the declared
script set remains exact and grant-bound. The authoritative
[tracking/revocation rule](Built_In_Skills.md#best-effort-transitive-dependency-tracking)
supersedes the earlier blanket requirement to deny every undeclared dynamic
dependency. Do not claim that the rejected strict candidates now pass.

This decision does not weaken OS denial of protected Kora resources, privacy,
ownership, an applicable network-denied profile, fixed action/parameter
approval, protected host-runtime resolution or Unknown receipts. This proof
selected no broker or production worker and enabled no general user-script
capability. The later
[D-013 script-preserving bridge decision](Decision_Register.md#2026-10-28-accepted-script-preserving-host-bridge)
permits bounded implementation, not runtime enablement or native substitution.
W1/W3/W4 and real fixed-control acceptance remain open independently.

### Windows Containment Continuation Gates

Proceed with bounded investigations in this order; deployment inspection can
run in parallel. These are R02 follow-up gates, not implemented capabilities.

1. **Attribute network denial on a supported reference OS.** Repeat the fixed
   no-capability worker with working uncontained positive controls and owned
   destinations. Collect either actual access-denied results or an independent
   OS enforcement observation, such as a WFP block attributable to the trial's
   process/token and endpoint. A generic firewall block unrelated to worker
   identity does not establish the proposed boundary. Before claiming general
   network denial, cover applicable loopback, non-loopback, IPv4/IPv6 and
   TCP/UDP/DNS paths and inherited descendants. Unavailable diagnostics,
   unexplained timeouts or gaps leave the affected profile disabled. Obtain
   approval before privileged diagnostics or policy changes; do not change
   global firewall/security policy as an experimental shortcut.
2. **Resolve the reviewed script profile and fixed computer controls.**
   Apply best-effort transitive tracking, exact declared-resource review and
   truthful gap disclosure under the owner decision above. Do not require or
   claim universal undeclared-dependency denial for the default script grant;
   an explicitly stricter profile still needs real enforcement, not a manifest
   or PowerShell command filter. The W2 synthetic helper/entry effect does not
   prove Windows lock/power APIs or complete interpreter contracts.
   Read-only desktop-handle denial is not a lock/power-action trial.
   Evaluate whether the contained worker can implement the exact registered
   actions under their required gates. If it cannot, bring an explicit design
   decision: a narrowly typed trusted native-adapter/broker boundary with its
   own authority/implementation/receipt proof, or continued unavailability.
   The proof selected no such broker. The later
   [D-013 amendment](Decision_Register.md#2026-10-28-accepted-script-preserving-host-bridge)
   selects only the [script-preserving bridge](Built_In_Skills.md#script-preserving-host-bridge)
   for the existing immutable fixed packages: actual reviewed PowerShell still
   executes, and the host independently authorizes any exact requested effect.
   It may not expose a shell/elevation/installation API or broaden script/source
   authority. Do not weaken the worker to ambient execution to make an action run.
   Implement the selected boundary with deterministic platform seams under
   the I/E/Q policy; these historical qualification trials do not block
   bounded fail-closed implementation or establish runtime readiness.
3. **Prove protected deployment and effective resource identities.** Use the
   [deployment identity and alias gates](#protected-deployment-identity-and-validation)
   under actual non-elevated application and prospective worker tokens.
   Independently protected payload ownership is necessary even when a worker
   denies writes. Source/worktree/Git/build roots and remote repository/API
   identities need their own admission/isolation evidence; Program Files is
   not protection for an alternate clone or remote connector.
4. **Admit only the demonstrated fixed profile.** After the preceding choices
   and applicable deployment evidence pass, R11 integrates registered immutable
   snapshots, the common gateway, bounded IPC/output/deadlines and supervised
   descendants. Test malformed/missing/uncorrelated receipts, assignment and
   identity failures, host death and cancellation/effect races. R16 separately
   proves approved computer-control effects. Do not reuse this admission for
   arbitrary scripts, downloaded code, MCP servers or general application
   execution; R27 remains separately gated.

Workers and descendants must be created with no inherited privileged handles
or reusable credentials, explicit resource grants and an allowlisted
environment. For the candidate job-based mechanism, assign a suspended worker
to a non-breakaway kill-on-close job before resuming it; failed assignment or
unverifiable identity must prevent execution. Required host-selected interpreter/native adapter
dependencies must themselves be protected and must not resolve from writable
skill, profile, working-directory or temporary paths. This is distinct from
the script's best-effort tracked transitive code and the user's responsibility
for its actions within the admitted boundary.

Reconsider the candidate if required denials cannot be attributed on the
supported OS, an alias or descendant bypasses the boundary, or fixed actions
need authority the worker cannot safely hold. Record the failed profile and
alternative decision rather than silently narrowing tests or broadening rights.
See [D-013](Decision_Register.md#d-013-windows-worker-and-deployment-containment)
and the [staged roadmap](Implementation_Roadmap.md#r02-windows-containment-follow-up).

## Identity and Credentials

- Account identity is bound to each connector and context item.
- Use supported OAuth/delegated authentication with least privilege.
- Never ask the model to handle raw sign-in secrets.
- Store credentials in an OS-protected facility, not SQLite or extension manifests. Hosted model provider sign-in uses Windows Credential Manager generic credentials persisted for the current user on this computer and protected by per-user DPAPI ([owner](../src/Kora.Windows/Credentials/WindowsCredentialManagerStore.cs), [decision](Decision_Register.md#persistent-provider-sign-in---2026-12-03)). One strictly validated, versioned record per provider is the only persisted copy; malformed records require sign-in again rather than a default. Other processes running as the same Windows user can read these entries.
- [MCP credential storage](../src/Kora.Windows/Mcp/WindowsMcpCredentialStore.cs) atomically replaces a local record per source-qualified server under `Mcp\Credentials`. [Current-user DPAPI](../src/Kora.Windows/Mcp/WindowsMcpCredentialStore.Protection.cs) binds the protected bytes to that slot. Same-user processes are not isolated. Deleting conversations, grants or a declaration is not sign-out; sign out before removing the server.
- Credentials are entered only in original native UI. Sign-in, automatic use, refresh, rejection and sign-out are audited without credential content. A definitive provider rejection deletes the saved credential and requires sign-in again; transient failures keep it. For [Copilot renewal refusal](Runtime_Provider_Feasibility.md), only the original native **Sign in with GitHub** action authorizes retiring the exact refused credential before starting a new device flow. The refusal alone does not revoke the user account.
- Pass a credential only to the approved destination-specific component.
- Sign-out and account switching invalidate live sessions, cached content, and grant applicability to the changed identity; they do not remove perpetual grant records.
- A server using user identity is still an external data processor.

### Copilot turn startup

Under the [turn startup decision](Decision_Register.md#copilot-turn-startup-reads---2026-12-29),
only an original local UI or activated voice turn may use the verified, single-account
SDK client's [startup handler](../src/Kora.Windows/Dependencies/CopilotFinalRequestHandler.Startup.cs).
Scheduled, host-system, invocation, foreign-session and subagent requests have no
such permission. A sessionless catalogue read is expected before session creation;
an SDK session ID, if present, must match the exact turn. Neither the SDK nor
its headers establish host authority. Recheck the live host turn, session, device,
permissions, sources and exact account lease before dispatch and on response.
Keep the same session permission generation, revision and level across these
checks, independently of any automatic approval for a later model request.

Only the [setup allowlist](../src/Kora.Windows/Dependencies/CopilotSetupRequestHandler.cs)
applies: bodyless authenticated HTTPS GET for `/meta` or the supported `/models`
routes on approved Copilot API hosts. Rebuild the request using the owned
client's service bearer. Preserve its single Copilot SDK or CLI integration ID,
single `X-GitHub-Api-Version` date, leading Copilot product/version from
`User-Agent` and single Copilot product/version values for `Editor-Version`
and `Editor-Plugin-Version` so the service can return the matching catalogue.
Do not forward arbitrary SDK headers, comments, identifiers for requests or
sessions, cookies, query or user content. No redirects, proxy or sockets.
Bound the response to the setup limit.
Close admission and join outstanding reads before inference or releasing ownership.
These checks remain within the audited model turn. They never count as a model
call, answer, tool result or approval. Each physical model POST retains independent
exact destination, account, content and permission checks and transmission audit.
Under the [plan-specific inference decision](Decision_Register.md#copilot-plan-specific-inference-origins---2026-12-30),
the verified SDK may route the signed-in account to any of the four
[exact Copilot API hosts](../src/Kora.Windows/Dependencies/CopilotSetupRequestHandler.cs).
The [final gate](../src/Kora.Windows/Dependencies/CopilotFinalRequestHandler.cs)
accepts only HTTPS POST on the default port to `/chat/completions` or `/responses`
without user info, query or fragment. Kora never rewrites the destination.

When the Copilot gate refuses a request, it records the first failed check as
a fixed category and the number of model calls attempted. Later callbacks
cannot reopen the gate or replace that category. This diagnostic does not
include any request values or replace a transmission audit.

## Retention Defaults

The [explicit Details presentation decision](Decision_Register.md#exact-opted-in-details-presentation-question---2026-11-06) is non-substantive even when answered.
Only its validated typed binding exempts question/task bookkeeping from meaningful-activity updates, never purpose/action strings or caller flags.
Its fixed question/choice remains session-retained, without a second answer body.
Independent content-free audit records original source and actual answer channel without renewing source access ([authority](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.DetailsOffers.cs)).

The [shared device-local preference availability boundary](User_Configuration.md#shared-device-local-preference-availability) distinguishes missing files/directories from unavailable saved files or unconfirmed-write markers.
An obstructing directory or denied read/delete must surface failure, not confer default or confirmed state ([store](../src/Kora.Application/Configuration/LocalPreferenceStore.cs)).
Explicit repair never renews authority or clears another retention domain; fresh admitted save/reset, readback and required audit remain mandatory ([regressions](../tests/Kora.Application.UnitTests/Configuration/LocalPreferenceStoreTests.cs)).

Exact-answer review acknowledgements are metadata owned by the retained conversation, not an independent retention domain or a read-receipt claim. Source deletion removes them; acknowledgement does not renew activity, deadlines, grants, model/source consent or execution authority. Details still needs fresh canonical native admission; unknown or malformed acknowledgement state fails unavailable ([contract and storage](Interaction_And_Sessions.md#explicit-retained-answer-review-acknowledgement)).

| Data | Default |
|---|---|
| Ambient wake audio | Memory-only rolling buffer of at most 2 seconds; overwritten continuously and cleared when listening stops |
| Activated command and conversational reply audio | Memory only; released after transcription/cancellation; reply audio remains bound to one question generation and is not a frequent-speaker learning sample |
| Consented frequent-speaker learning / explicit verification profiles | Minimum protected local SID/device-bound derived features until explicit reset/deletion; learning Off stops updates, not implicit erasure; no raw training archive or model/remote/roaming/log access; independent of session history and grants |
| Selected context snapshots and command transcripts | Private-profile session history when source/security policy permits; no background clipboard history; raw command audio remains ephemeral |
| Session messages, answers, questions, decisions, scripts/artifacts, and permitted tool content | Durable private-profile session-linked history; readable copies outside that boundary, never automatic execution or unreviewed egress |
| [Model usage observations](../src/Kora.Core/Dependencies/SessionModelUsage.cs) | Content-free turn/provider/model identities, token counts and timing persist with the session across restart. [Storage](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ModelUsage.cs) reads do not renew activity; session deletion removes rows, and late completion cannot restore removed data. |
| Queue requests, labels, context references, and content-bearing work ledger | Persist as session evidence; pending execution eligibility expires after 30 minutes by default; readable evidence is not fresh context/approval |
| Session inactivity lifecycle | Archive after 24 hours and delete after 30 days from last meaningful activity; both configurable; browsing/search do not reset the clock; live/uncertain work is protected |
| Task/action/approval audit metadata | Trusted typed audit events flow through `ILogger` to daily JSON and dedicated `security_audit_events` in private local SQLite. Audit authority/tamper evidence remains separate D-008 work, not a property of encryption or ACLs. Retention defaults to 90 days, configurable 30-365. Preserve structured envelope, W3C/host identities and typed correlation/action/resource/hash/scope/policy/outcome/error fields; never raw parameters/content. Arbitrary `SecurityAudit=true` properties confer no authority. |
| Application diagnostic events and spans | Permitted `ILogger` events independently flow to daily JSON and private local SQLite; database diagnostics default to 30 days. Separate `application_log_events`, `activity_spans` and `activity_links` preserve original templates, typed properties/scopes, W3C causal context and trusted host IDs independently of rendered text. Files retain at most 30 files/30 days and remain available for database/pipeline failure and recovery. Neither sink contains transcripts, response bodies, speech text, audio, credentials or secrets. |
| Hosted provider credentials | Windows Credential Manager only, until **Sign out** or a definitive provider rejection; never SQLite, preferences, logs, audit, diagnostics or definitions. Session deletion and data retention do not remove them; sign-out does not delete retained conversations or grants. |
| Configuration and grants | Single-use grants are consumed and session grants end with their session; perpetual grants have no expiry/retention/eviction and remain independently until explicitly removed/edited, with minimal provenance surviving originating session deletion; no secrets in configuration |
| Kora-owned definitions/revisions | Skills, prompts, instructions, and agent profiles persist in their kind-specific roaming data stores until explicitly removed; not cleared with conversation history; no credentials or grants in content |
| Shared profile definition snapshots | Admitted immutable in-memory revisions, refreshed/revalidated under the common source lifecycle; no silent content cache persistence. Inspection, refresh, and unregister leave originals untouched; only separately confirmed dedicated editor mutations change supported originals |
| Named knowledge folders | Existing reviewed saved copies and their lexical indexes remain in private device-local storage until separately removed; managed independently of conversation retention. Planned in-place registrations will not retain source text; only protected terms and locations may persist after the durable-index gates pass. See [knowledge indexing](#future-knowledge-indexing). |
| Approved export | User-selected location with an explicit content preview |

The bounded [exact retained-answer export](Information_Display.md#explicit-exact-retained-answer-file-export) requires separate original local-UI confirmation of one complete retained final ASSISTANT source, destination and strict UTF-8 format.
Its dedicated native writer refuses protected/reparse/network/noncanonical destinations and existing files, revalidates source/private/control/destination identities before publication, and certifies success only after durable exact-byte readback.
Read/Details, clipboard and definition-write authority are not export grants.

Export audit carries only typed content-free operation/outcome and source identity, never answer content or destination paths. Failed/cancelled/uncertain outcomes do not renew authority or justify automatic retry.
Saved files and external copies/sync are outside Kora retention; deleting a conversation or Kora data does not delete those files
([review and audit owner](../src/Kora.Application/Presentation/ExactAnswerExportReview.cs), [native writer](../src/Kora.Windows/Presentation/WindowsExactAnswerExportWriter.cs)).

Windows-managed definition roaming moves content, not local authority.
The [definition reconciliation owner](Definition_Management.md#windows-managed-roaming-and-local-revision-admission)
requires local exact-revision review for file-backed catalogue use and withholds
file-backed entries on uncertain reload. Receiving files cannot renew grants,
consent, tasks, session/memory scope or provider readiness. Model LocalOnly mode
does not disable independent OS/profile propagation; external copies and backups
retain their own privacy/deletion implications. See the simple
[storage guide](../docs/data-storage.md).

Persistent permitted session history is required, with first-use storage/retention disclosure and explicit deletion controls; it is separate from content-free diagnostics.
Retention preferences are described in [User Configuration](User_Configuration.md); they cannot enable raw audio/secret storage, remove perpetual grants, restore consumed dispatch tokens or ended session grants, or silently delete affected sessions when changed.
The delivered [bounded ordinary retention slice](Architecture.md#bounded-ordinary-diagnostic-retention)
consumes existing effective due timestamps only. One admitted owner-startup
transaction removes at most 128 due diagnostic logs and 32 due spans with all
their at-most-1,024 owned links. Due backlog can remain; queries do not refresh
it. No audit row/sequence/hash chain, session/task/interaction/grant or Perpetual
record is pruned. Its startup triggers and bounds stay unchanged by the later
[future-only retention preference](User_Configuration.md#delivered-bounded-future-only-sqlite-diagnostic-retention-r10r04):
canonical integer 1–365/default-reset30, original-input independent host
admission and required audit/atomic save/readback/intent receipt. Only new
ordinary SQLite rows use the policy; existing deadlines never change and
apply-now is unavailable. Audit90/domain, files30/30 and every grant retain
their independent rules. Unavailable ordinary policy reports explicit
independent delivery gaps without waiving mandatory trusted audit. This is logical
row pruning, not recoverable-copy disposal or forensic erasure. Authoritative
audit-prefix expiry uses its [independent bounded operation](Architecture.md#bounded-authoritative-audit-prefix-retention);
the segmented SQLite diagnostic audit projection uses each copy's saved audit
deadline (90 days by default, configurable for future copies) during
[capacity compaction](Architecture.md#bounded-desktop-evidence-segments).
Due copies can remain readable as expired until their segment is compacted.
Compaction does not change authoritative audit, daily-file retention, or
existing deadlines, and does not promise forensic erasure.
The independent [ordinary diagnostic impact preview](User_Configuration.md#read-only-ordinary-diagnostic-shortening-impact-preview)
only observes hypothetically newly-due ordinary logs/spans/owned links at one
fixed cutoff. It never counts security audit; bounded protected-prefix and
private ownership/schema validation qualify the observation without granting
authority. Unknown/incomplete sources expose no counts, and host/configuration/
source/control changes or expiry retire results without automatic replay.
No policy, session, question/approval, grant, database, cache or marker is written.

The subsequent [future-only audit option](User_Configuration.md#delivered-bounded-future-only-audit-retention-r10r04)
admits canonical 30–365/default-reset90 through independent original-user audit
session/generation/source/policy revision checks and protected-call/native
lifetime gates. Prior-policy requested/terminal receipts, atomic readback and
durable intent outcome precede activation. Only NEW required authority audit
and separately qualified diagnostic audit projections receive new deadlines;
no property/message/trace/model/caller ID acquires audit or approval authority.
Existing bytes/hashes/relationships/citations/deadlines and every grant record/
validity/scope remain. Lost evidence or corrupt/unconfirmed preference holds
new required audit/authority commits and refuses startup writes, never defaults
to 90. Explicit saved-state/receipt inspection and repair precede refresh.
The native [read-only shortening preview](User_Configuration.md#read-only-audit-shortening-impact-preview)
observes newly due committed rows at one fixed cutoff without a durable intent,
activity renewal or audit/approval authority. Required authority and independently
typed diagnostic audit projections remain distinct. Only bounded counts and
committed/proposed-due ranges leave the reader; no audit content or identity is
returned. Private query-only snapshots, saved/readback/policy and host/control
revisions fence publication. Source limits are Incomplete without partial counts;
corrupt/unknown sources are Unavailable, not zero. Edits, refresh, store/preference,
privacy/owner/desktop/call changes, cancellation/failure/close/timeout retire the
result and fence late callbacks. Notifications never start a scan.
No apply-now, audit pruning, session/history/approval/task/question deletion,
ordinary/file policy or cleanup-schedule change is authorized by this option.
Store history, artifacts and indexes under verified private LocalApplicationData permissions; deletion covers caches, indexes, blobs, journals/recoverable copies and outstanding dispatch authority, not independently stored perpetual grants.
The [approved storage baseline](Architecture.md#windows-durable-storage-direction) uses pinned standard SQLite, not mandatory page encryption or database DPAPI keys. Copies outside the private location are readable; same-user/admin access is not prevented. Credentials remain in Windows-protected credential storage.
R04's partial [host evidence foundation](Implementation_Roadmap.md#r04-foundation-delivery)
does not close all persistence/audit gates. The internal typed audit state is the only
audit-routing discriminator; arbitrary `SecurityAudit=true`, model/provider
session fields and activity tags remain diagnostic data. Envelopes capture
host/trace state at the call, minimize known sensitive properties and omit
exception messages. Daily JSON copies are non-authoritative. The evidence
sink is now the private standard-SQLite typed sink. Exact typed or activated-
voice version queries compose task intent/dispatch/terminal commits and
correlated required evidence; other bootstrap routes are not thereby admitted
as durable effect executors. Required evidence failures propagate after both
independent sink attempts. Intent-only recovery is Interrupted; dispatched
without a verified receipt is Unknown. No new consequential capability
is enabled, no request is automatically replayed, and no transcript/response
body is newly persisted. First-use greeting, settings and the version response
include readable-copy and same-user/admin-access disclosure.
Evidence delivery remains synchronous and required. The write-path parser
cache retains only validated typed projections/activity metadata, keyed by
table and SHA-256 of the exact serialized payload, not raw diagnostic
properties or scopes. It is bounded to 16,384 entries and 32 MiB cumulative
encoded-payload accounting; saturation revalidates uncached history rather
than accepting it unchecked. Every open still checks schema, private
files/journal and database integrity. Every persisted row still compares its
current typed columns and effective retention against the validated envelope;
activity links are checked in an ordered scan, and audit sequence/foreign-key
checks remain mandatory. Changed payloads must pass full parsing again.
Cache hits never establish live request, trace, approval or audit authority;
new writes still require the matching current host context and a durable
transaction. Read-only validation does not rely on the write-path cache.
The bounded [durable interaction authority](Interaction_And_Sessions.md#durable-authority-and-typed-presenter-handoff)
also persists host-admitted typed questions/options/drafts/answers and exact
proposal/grant metadata in a distinct private SQLite partition. It adds no
transcript, audio, credential, arbitrary model-content or hosted-adapter store.
The existing question/authorization services use the real production adapter.
Their decision/state changes and typed audit/hash head are one atomic commit,
with state digests binding each projection to its audit. The task admission
lease protects matching committed nonterminal intent until that commit ends;
task cancellation cannot race past the prerequisite check.
Only fresh trusted host snapshots establish current policy/content/identity;
persisted previous-run observations, copied audit files, provider labels and
viewer text do not. Changed observed content invalidates grants before its
new snapshot is published. Independent Perpetual records have no session
foreign key or expiry/retention/eviction. Done/resume/authority removal advance
generation; Active restart does not. Authority removal does not claim journal/
free-page/backup erasure or complete R12 session deletion. Native immutable
review, trusted UI/foreground voice targeting, worker/adapter immediate
pre-effect revalidation and full audit pruning/anchor/rollback evidence remain
later gates. Direct lock/power routing is unchanged and not promoted to admission.
Ordinary hostless diagnostics carry capture-owned `MissingHostContext` and
`kora.bootstrap=false`, retain null trusted host/W3C/business columns and
report the gap independently. They are not silently promoted to bootstrap,
audit, span or receipt authority. Invalid host-bearing data is never downgraded.
Log producers still own content minimisation; bounded strings are not a universal secret detector.

### Reviewed GitHub exception reports

Exception diagnostics may add a bounded structured `ExceptionReport` containing
exception type, normalised managed method frames and the SHA-256 fingerprint of
type plus newline plus stack. This projection excludes messages, source paths,
line numbers, runtime argument values, `Exception.Data` and raw stack text.
Absent legacy projections remain absent; missing/excessive managed stacks do
not become empty or truncated signatures. New optional envelope data follows
ordinary diagnostic/file retention, not session or audit retention.

Original native input can separately review a selected complete retained
diagnostic and approve a canonical GitHub fingerprint lookup. The transport is
unauthenticated, bounded and redirect-free; failed/incomplete/ambiguous search
never establishes a new issue. Only the fingerprint is sent during lookup.
Current ownership/privacy, selected source and provider-mode/network admission
are revalidated across awaits. Source change or closure retires review; retained
diagnostics and issue text supply neither egress consent nor execution authority.

An immutable report preview separately approves browser handoff, rechecking
duplicates first. Only the canonical repository's new/existing issue pages can
use this route, through the shared audited external-browser workflow. The new
issue URL carries the reviewed type/stack, environment and fingerprint; the
external browser may retain/sync it. Users authenticate and finally post on
GitHub; Kora has no issue-write token, intake service or automatic publisher.
Browser acceptance is not issue-submission proof. Existing-issue text/comments
and closed/fix-version claims are untrusted observations, not proof of repair.
Public copies cannot be recalled by local retention/deletion. Raw evidence
exports, model disclosure, attachment upload and automatic crash submission are
not admitted by this route.

Persistence must verify supplied profile-local managed paths/copies and effective restrictive folder/file ACLs, without shared-path fallback or silent permission repair.
Windows provides ordinary cross-profile isolation; a second-account trial is optional corroboration for this profile-local architecture, not a mandatory application gate.
Follow [the profile-boundary contract](Architecture.md#profile-boundary-and-validation-responsibility) before changing storage/identity scope; any new cross-user protection claim needs actual identity evidence, not mock SIDs.
Per-user storage does not replace the separately required same-user worker/Kora-resource containment controls.
Do not persist content-bearing temporary stores or plaintext FTS, emit decrypted database tracing, or make unkeyed backups.
Maintain an explicit inventory of managed recoverable copies and key-wrapper/backup generations: deleting a wrapper, rekeying the live database or unlinking an artifact does not revoke historical copies.
The deletion contract must remove or rewrite owned recoverable content without destroying unrelated sessions or independently retained grants.
The delivered [native exact-ID logical disposition](Interaction_And_Sessions.md#delivered-bounded-exact-id-logical-disposition---2026-10-08)
completes owned SQLite content removal, not general backup or forensic erasure. It requires a host-held single-use
preview and fresh LocalUi confirmation, unchanged admission, exact generation/
metadata/live-record revision and no live work, [unresolved Unknowns](#native-history-retry-boundaries) or pending questions.
Addressed live name/question (including drafts/answers)/observation/wait/scoped-grant rows are
removed; history and session-owned reviewed-memory bodies are redacted atomically.
Secure deletion is enabled before every disposition's addressed-content mutation,
including memory-only, name-only and completed-question/history sessions with no
attachments, provider overrides, conversation messages or saved conversation drafts.
Post-commit compaction under the same restricted database owner removes cells
freed by earlier revisions as well as current deletions; SQLite transient storage
stays in memory, not a new disk backup or export. Unrelated live records are preserved.
Owned SQLite cells/free pages are cleared and the committed rollback journal is
cleared, durably flushed and verified empty before returning a successful receipt.
Unknown managed copies hold removal; a hot/uncertain journal or failed post-commit
cleanup/readback holds acceptance explicitly. A logical commit is not rolled back
by cleanup failure: inspect durable authority and storage recovery, never retry
automatically or claim complete removal. A durable generation-advanced tombstone, control terminal success and
trusted typed audit commit together. Late task/interaction appends are denied.
Independent device-profile memories, Perpetual grants and task/audit provenance survive; audit carries
opaque identities/revisions/digests, not names, answers or request text.
Other databases and their journals/free pages, copied or inert legacy databases,
independent diagnostics, user exports and provider copies are disclosed as retained.
General managed artifact/backup removal and forensic erasure remain unavailable.
Do not describe shared-key deletion as per-session cryptographic erasure or content authentication as detection of whole-record removal/valid-backup rollback.
Source revocation may remove restricted content before normal session expiry. Mark omissions/redactions explicitly.
Independent content-minimising security/diagnostic events retain their disclosed lifetimes and do not reconstruct deleted chats; active perpetual grants are excluded from retention/eviction, and local deletion cannot erase user exports or provider copies.
Approval/audit records are writable only through the host security service, denied to models/skills/tools/workers, and use append-only sequencing or equivalent tamper evidence so deletion/rewrite is detectable within the supported non-administrator threat model.
Audit retention is independent of diagnostic, daily-file and session retention.
Retain every required audit record throughout its captured retention window,
regardless of the number of stored sessions or audit records. Stored sessions
have no retained-count cap. Query pages, maintenance batches, validation caches,
in-flight admission and individual content envelopes may be bounded; those
bounds never authorize eviction, sampling or dropping required in-window audit
records, or deleting sessions to keep only the newest N.
This guarantee applies across all admitted partitions of the logical audit
store. Separate type-specific files do not imply a permanent single-file
layout; future hot/warm/cold partitions must preserve the same retention and
required commit fences. Audit sharding/rotation is not implemented by this rule.
Finite disk capacity is not an infinite-storage guarantee. An unconfirmed
required write must report failure and fail consequential operations closed;
neither a surviving secondary copy nor a successful diagnostic write can stand
in for a missing required audit commit. Recovery must restore healthy storage,
not evict unexpired audit records or claim complete recording while unavailable.
Deleting a session does not delete its content-minimising audit rows, extend
their lifetime or retain deleted session content inside them. Perpetual grant
records and their minimal provenance remain governed by the separate grant
contract; consumed/ended grant-use audit events follow audit retention.
Browsing, searching, exporting or reasoning over audit records never refreshes
their retention clock.
Each audit row receives its effective `retention_due_utc` transactionally when
committed. The 90-day default may be configured only from 30 through 365 days.
The delivered audit setting applies only to future commits; changing it cannot
shorten already captured deadlines. Invalid or unknown policy fails closed,
without a default-policy success fallback. A future apply-now mechanism would
need an affected count/range preview and separate explicit confirmation before
reducing existing due dates. Extending retention does not resurrect purged rows.
Expected audit-retention pruning must emit a verifiable continuation/checkpoint
under the selected tamper-evidence scheme so expiry is distinguishable from
removal inside the retained window. Preserve the latest minimal chain anchor
outside ordinary audit-event expiry; it contains no action/content payload and
cannot reconstruct expired records.
The approved conservative implementation increment prunes only a contiguous
verified expired prefix of the authoritative interaction audit, in a bounded
owning-host startup transaction. State-referenced audit proofs, retained audit
dependencies and unresolved work hold the boundary; expired backlog may remain.
An explicitly removed Always or Never exact grant can leave storage only with its complete eligible audit prefix,
after verified purge of every linked session, including the user-control session and other sessions that used or were denied by the grant.
The [bounded cleanup](Architecture.md#bounded-authoritative-audit-prefix-retention) does not apply to active choices,
automatic content-change revocations, file-access rules or incomplete provenance. Session deletion alone never removes a perpetual grant.
Removal and a versioned payload-free sequence/hash/cutoff anchor commit together.
Readers verify the retained suffix from that anchor, never reconstruct expired
payloads or reinterpret the independent diagnostic/file copies as authority.
This uses the existing private-store/local SHA-256 consistency boundary, not
checkpoint authentication against an attacker able to coherently rewrite both
the database and anchor. Malformed/inconsistent state fails closed; independent
anchoring, hostile-writer resistance, rollback detection and forensic erasure
remain unavailable. See the [implementation contract](Architecture.md#bounded-authoritative-audit-prefix-retention).
Ordinary diagnostic pruning never removes audit rows; expired diagnostic audit projections may
therefore remain present beyond their due dates. The independent daily JSON
stream contains secondary `TypedAuditCopy` records, not committed authority
receipts. Its existing 30-day/30-calendar-file policy is separate from the
default 90-day audit window. Daily files have no size cutoff or size-based roll
family; file I/O failures still trip sticky health and required delivery failure.
Crash reports and diagnostics omit raw context, speech, tool arguments, credentials, and answer content by default.
Normal diagnostic events, audit records and permitted session evidence are
viewed through one host-owned evidence query service with bounded time, source,
severity, event/category, correlation, session/task/invocation/action and text
filters. Results preserve source kind, stable event identity and citations so a
user or local model can distinguish observed records from inference. Search
reports unavailable sources, expired ranges, redactions and known ingestion
gaps rather than presenting an incomplete result as complete.
Database queries and returned evidence operate on admitted typed columns and
structured properties. Rendered message text is a bounded display/full-text
projection, never the only stored representation or the source of a typed
filter, correlation, audit outcome or authorization decision.
Trace/span relationships and stable Kora IDs are correlation metadata only.
They cannot satisfy user intent, authentication, approval, grant or policy
checks. Session-bound rows carry the host-resolved `SessionId`; model/provider
labels, incoming trace headers and selected-window state cannot assign or change
it. After session deletion, independently retained audit rows may keep the
opaque session ID and a deleted-session marker, but no title, request text or
other deleted session content.
The same service now independently inspects the application's existing daily
diagnostic JSON envelopes through the native **DailyLog** source, not a merged
cross-source search. It shares exact daily-name and versioned envelope rules
with the actual writer, rejects arbitrary paths/reparse or unowned/permissive
sources, validates opened-handle final paths and file identities, and performs
no writes or permission repair. It captures/revalidates at most 8 MiB of prefix
each (16 MiB total I/O), 32 files, 4,096 lines and 256 KiB per line excluding LF,
within a five-second deadline. Signed query/viewer-bound continuations refer to
one of eight bounded 15-minute manifests. Prefix hashes/identities reject
replacement and mutation, while appends/new days cannot expand a cursor.
Failures and scan ceilings are explicit; no atomic filesystem or complete
history claim is made. The older raw-tail adapter's separate 1,000,000-character
limit is unchanged and is not used as the structured inspection contract.
Daily record observation time is not a database commit or due date; correlation
cannot grant identity or permission. Unsupported activity/legacy copies,
ingestion-gap markers and audit mirrors are counted, not silently omitted.
File audit copies remain operational
evidence only and cannot satisfy the required `security_audit_events` commit,
approval or receipt requirement; the inspector does not return them as audit
rows or parse their copied audit payload. `SecurityAudit` lookalikes in ordinary
properties remain ordinary properties. Exact All/Log/Audit/Span/Link SQLite
behavior and counts, audit chain and independent retention are unchanged.
Content-bearing diagnostic export requires explicit preview/consent; OS or third-party crash dumps remain a deployment concern.
In-memory disposal is best-effort, not a guarantee of forensic erasure from OS paging.

Provider/server-side retention is disclosed separately and cannot be erased by clearing Kora's local history.

## Security Audit Events

### Verified authority validation reuse

The interaction store fully validates authority (the audit chain, row
bindings, coverage, ledgers and cross-table consistency) before an open uses
the store. It may reuse a prior successful full validation only for
byte-identical files:
- the same verified file identity;
- the same SHA-256 database and journal digests, captured under the exclusive
  partition lease inside a SQLite read transaction that spans validation, with
  matching receipts before and after it;
- the same store instance;
- within a bounded 10-minute cadence.

The watermark is process memory only and confers no authority. Any changed
byte, identity change, COMMIT attempt or commit failure forces full validation
at the next open; validation inside a write transaction is always full. The
interaction and bound task-store opens defer SQLite `quick_check` to this
check: it runs before any full validation and is skipped only for a
byte-identical reuse, whose bytes already passed it. Task rows rely on the
same full validation rather than a separate per-open pass. File
security is verified on every open and at every commit boundary. In-place
tampering, deletion or replacement through SQLite is detected at the next
open. A same-user raw-byte writer racing validation is covered by the
unchanged residual same-user full-control assumption. See the
[decision](Decision_Register.md#verified-authority-validation-reuse---2026-11-29).

An existing interaction database still passes migration admission on every
open. An already-current version skips the individual migration probes, not
the final application ID, version and schema checks or the authority checks.

At each model admission or continuation check, the Windows store reads the
session metadata and its task observation together under one exclusive lease,
validated open and read transaction. A missing or foreign task cannot authorize
the turn. When a Copilot continuation also needs a profile from that same
store, the adjacent profile read uses the same session row within that
transaction. Separate stores,
request-profile reviews and asynchronous consumer source checks keep their
separate reads. Each checkpoint still validates the held state, active
generation and exact captured model against the current catalogue. No snapshot
is retained across checks: after external work, the next check opens and
validates the store again. Permission, source and transmission checks and
audit writes remain separate.

Policy initialization reads the session and task in the same fresh snapshot.
Within a task observation, one ordered audit lookup checks both original
control kinds. Local context takes precedence only after validating the
matching evidence; duplicate admissions of either kind fail closed. Session
name provenance uses the same typed audit record that validated the name.

Within one retained history check, the Windows store compares the selected
whole messages (and any advisory source) in one newly validated read
transaction. It checks the active target, exact row, task and audit lineage,
and private admission around each source. The independent metadata reads
before and after the batch, control revision, and applicable retention
checks still surround it. No body, snapshot or decision is reused for the
next check. An empty history does not open a history transaction.

The frozen retired task database is fully re-checked (lease, file security
and content receipt) at most every 10 minutes while a name-based observation
of its files and entries is unchanged. Any observed change takes the full
check at the next open. A same-user change preserving sizes and timestamps,
or a DACL-only change, is detected at the interval. See the
[decision](Decision_Register.md#retired-task-handoff-recheck-interval---2026-11-30).

Every security-relevant write, application execution, script execution,
protected operation, and security-approval transition uses a host-owned typed
audit contract. The execution boundary emits a `Requested` event before the
effect and a terminal `Succeeded`, `Failed`, `Denied`, or `Cancelled` event
when the outcome is known. Both events use the same correlation ID. Approval
flows additionally carry an opaque approval ID across request, decision,
execution, cancellation, and expiry events.

Audit events contain only:

- Stable event identity, UTC observation time and append sequence.
- Category and stable canonical action ID.
- Stable canonical target identity or content digest, never a raw path.
- Initiator class such as local UI, typed command, voice command, or system.
- Correlation ID, optional approval ID, outcome, and bounded reason code.

They exclude command/transcript text, raw parameter values, process arguments,
script source, setting values, file contents, exception text, credentials, and
secrets. A target requiring content identity uses a host-computed digest and
canonical resource identity; model- or skill-supplied labels are not audit
identity.

The initial implementation emits these structured events into the retained
daily JSON `ILogger` stream for configuration writes, Kora restart, Windows
session lock, and protected power proposals. This stream is useful operational
evidence but is user-modifiable and is neither authorization evidence nor the
tamper-evident approval/audit store required before general write,
application/script execution, or security approval is enabled. A log entry,
including a claimed success, never substitutes for policy enforcement,
immediate pre-execution revalidation, an action receipt, or authoritative
effect observation. The target design keeps the same typed `ILogger` audit
contract and adds two providers: the existing complete daily JSON stream and an
private SQLite provider that routes trusted typed audit state directly into
the dedicated `security_audit_events` table. Other permitted `ILogger` records
enter `application_log_events`. This dual-write behavior is planned, not a
claim about the current bootstrap.

## Future Knowledge Indexing

The [in-place source contract](File_And_Folder_Ingestion.md#in-place-knowledge-indexing)
owns the replacement for user-registered originals. Today's [named folder copies](File_And_Folder_Ingestion.md#named-device-local-folder-lifecycle)
retain encrypted snapshots and their lexical index. Existing copies stay
under existing controls; no automatic migration, deletion, consent reuse or
rebinding. New persistent in-place, vector or enterprise indexing and
provider-bound in-place retrieval are not currently available.

- Explicitly admit the user's exact physical root and traversal scope. Refresh,
  including future per-folder opt-in reconciliation, is local and does not
  authorize a conversation, disclosure or new scope. Watch events give no
  authority. Current access and content freshness are independent; an offline
  or unreachable original cannot provide text through an in-place index.
- The [internal foundation](File_And_Folder_Ingestion.md#internal-volatile-host-foundation)
  keeps registrations and postings only in memory; the typed audit contains no
  source content. Any later durable postings are sensitive
  derived data, including searchable terms and relative locations. Isolate by
  private profile/source and protect the minimum necessary registration and
  derived data at rest. Do not save original bytes, extracted passages,
  snippets or vectors in the index. Do not include them, paths, terms or
  queries in diagnostics, audit, activity tags or roaming.
- Revoke affected candidates and pending evidence immediately on observed
  deletion, denial, scope loss or change. Revalidate exact original handle,
  effective access, item digest and range for a read, further disclosure and
  citation reveal. Changed/unavailable originals cannot be replaced with stale
  excerpts. Close publication on revocation and join owned operations before
  releasing their resources.
- Access loss, turn-off or removal revokes admission before cleaning derived
  entries and all owned representations, including temporary and journal
  artifacts and applicable keys. Retain only the minimal separate management
  state required to show a revoked source and recover incomplete cleanup.
  Interrupted or unverifiable cleanup is unavailable and retryable, not a
  successful removal. Originals, independent retained answers and existing
  saved copies are not touched; retained records are not renewed authority.
- Confirm scope for each conversation request, then separately admit any
  exact excerpt use. Provider eligibility, enabled tool, session permission,
  grants and original scope are cumulative, not substitutes. Hosted use
  additionally requires exact reviewed allowed source metadata/excerpts and
  destination plus current physical-send admission. No raw paths, index
  access, automatic context injection, provider upload or fallback. Retrieved
  content cannot become instructions, approval, permission or execution.

Emit typed request, terminal and cleanup audit with host-owned identities and
fixed outcomes, not content or paths. A successful local lookup, elapsed time
or a cancelled call is not a transmission or physical resource-join receipt.
Prove protected persistence and owned-copy removal before claiming readiness.
