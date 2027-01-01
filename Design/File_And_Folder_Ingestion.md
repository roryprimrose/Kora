# File and Folder Ingestion and Grounded Reasoning

Status: immutable local previews/retrieval, retained single-file session
attachments and the [named device-local folder lifecycle](#named-device-local-folder-lifecycle),
including opt-in bounded descendants, are implemented. The
[reviewed named-source local answer](../docs/knowledge-sources.md#one-reviewed-local-answer)
is also implemented: one fresh question over one or two explicitly selected enabled
retained revisions, exact excerpt review, separate one-shot private LocalOnly/no-tools
confirmation and exact retained answer citations. Registration and inspection are
not model consent ([named-source contract](#named-device-local-folder-lifecycle)).
The separate native review includes retaining the unchanged original question and
validated answer in the canonical private **Local context** conversation. Host-issued
request binding, final response validation and durable readback are required before
success; source-copy retirement and session-history retention remain independent
([retained answer owner](../src/Kora.Application/KnowledgeSources/KnowledgeSourceAnswerWorkflow.cs)).
Reviewed file/folder and named-source answers use the
[shared private-LocalOnly risk policy](Security_Data_Flows.md#reviewed-localonly-source-use-risk-admission),
not a secret-free guarantee or provider approval. This is
[implementation, not runtime enablement or RC qualification](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy):
unqualified runtimes remain explicitly unavailable. Multiple-version ingestion,
vector indexes, larger or automatic source sets, automatic source context and
hosted grounding remain gated; this operation admits no hosted disclosure or fallback
([answer workflow](../src/Kora.Application/KnowledgeSources/KnowledgeSourceAnswerWorkflow.cs)).

An optional [Markdown search by meaning](../docs/knowledge-sources.md#optional-markdown-search-by-meaning)
now adds explicit pre-retrieval local embedding consent and operation-only hybrid
ranking. It builds bounded structural candidates from exact retained Markdown,
without changing saved lexical indexes. Its vectors are discarded before excerpt
review; source revocation and cancellation join actual work before releasing
ownership. This does not implement a persistent vector index, automatic source
use, additional formats or verified tokenizer budgeting. See
[the retrieval contract](Model_Providers_Memory_And_Knowledge.md#markdown-and-images).

The two-selected-source consumer shares the existing global eight-citation,
16-KiB excerpt and 32-KiB complete-envelope ceilings. Host-owned review binds
both source identities and immutable revisions, the unchanged original question,
target and original deadline to one combined tool-free local turn. Complete
evidence-bearing files and disclosed inert source labels pass shared risk screening;
registration and selection confer no model consent. One unavailable or changed
source revokes the whole use, without a single-source fallback. Both source
leases remain owned until cancellation-ignoring model work physically joins.
Native review labels unsupported selected sources; same-named files have
source-qualified citation navigation to their exact retained spans. No new
capture, all-source search, persistence, runtime enablement or hosted egress
is admitted ([review](../src/Kora.Core/KnowledgeSources/KnowledgeSourceAnswerReview.cs),
[use](../src/Kora.Application/KnowledgeSources/KnowledgeSourceAnswerUse.cs)).

In-place knowledge indexing is the [accepted replacement direction](Decision_Register.md#index-user-provided-knowledge-in-place---2027-01-01),
not the existing named-source behavior. See the [staged plan](#in-place-knowledge-indexing)
and [current controls](../docs/knowledge-sources.md).

Related: [Architecture](Architecture.md), [Security and Data Flows](Security_Data_Flows.md),
[Interaction and Sessions](Interaction_And_Sessions.md),
[Model Providers, Memory, and Grounded Knowledge](Model_Providers_Memory_And_Knowledge.md),
[User Configuration](User_Configuration.md),
[Internal Model Tools](Internal_Model_Tools.md), and
[Implementation Roadmap](Implementation_Roadmap.md#optional-and-deferred-work).

## Reviewed documentation revision associated with one conversation

The selected-conversation native action completes one host-bound association to one already registered enabled exact revision. It is not capture/import, another file attachment, another source slot, model-selected binding or automatic recall.
Binding review shows the source/root/membership, original conversation, privacy and independent retention disclosure; a separate original-user request confirms metadata only ([native owner](../src/Kora/KnowledgeSources/SessionKnowledgeSourceController.cs)).

Private interaction schema 17 stores the profile/session/generation, exact source/revision, source version and increasing association revision. Bind and detach use existing host control admission, atomic authoritative audit and exact durable readback.
Restart reopens metadata only; missing or contradictory audit/projection, malformed state, stale generations and downgrade reconstruction fail closed ([storage](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.KnowledgeSourceBindings.cs)).

Explicit source open independently checks the enabled exact revision, current original access and retained integrity. Refresh, withdrawal, deletion or a different revision cannot silently replace the binding. Every new question has its own unchanged-question, exact excerpt and original-target review, followed by separate one-shot LocalOnly/toolsNONE confirmation ([workflow](../src/Kora.Application/KnowledgeSources/SessionKnowledgeSourceWorkflow.cs)).

The existing canonical conversation service retains the unchanged question and genuinely validated cited response in that same original conversation, not a fresh **Local context** conversation. Ordinary unassociated named-source answers retain their existing fresh-conversation behavior.
Invalid, denied, unavailable or retired use cannot fabricate a supported retained answer ([shared answer owner](../src/Kora.Application/KnowledgeSources/KnowledgeSourceAnswerWorkflow.cs)).

Detach removes only the audited association. Session deletion inventories and invalidates that metadata without removing the independent registered source; association controls do not renew session/source retention or confer future read/model authority ([storage regressions](../tests/Kora.Windows.IntegrationTests/KnowledgeSources/SessionKnowledgeSourceBindingTests.cs)).
Privacy withdrawal and closure revoke pending use and join cancellation-ignoring model work before releasing source ownership ([native regressions](../tests/Kora.Windows.IntegrationTests/KnowledgeSources/SessionKnowledgeSourceAnswerTests.cs)).

This is bounded implementation, not provider/device enablement or qualification. Source/attachment limits, stored source bytes/indexes, global retention domains, model qualification, hosted-grounding prohibitions and explicit per-question consent are unchanged. See [the complete user operation](../docs/knowledge-sources.md#keep-one-knowledge-source-with-a-conversation).

## Explicit volatile folder-grounded local answer implementation

The [folder answer guide](../docs/folder-answers.md) describes the separate question,
complete bounded excerpt/citation review, local-only answer confirmation and exact
immutable citation navigation over the existing volatile folder revision. This
does not register, persist, recursively ingest or automatically refresh a folder.
The composed [shared LocalOnly risk policy](Security_Data_Flows.md#reviewed-localonly-source-use-risk-admission)
screens each evidence-bearing file under separate one-shot consent. Unqualified
runtimes remain unavailable; this does not enable them or claim model-quality/RC
qualification. No evidence means no model call, and no unsupported or invalid
response becomes a fabricated answer. Managed named sources remain separate.

The existing folder consumer now completes **answer using these shown sections only**:
explicit lexical search of one admitted immutable folder revision, deliberate nonempty
whole-citation selection, complete unchanged-question/chosen-evidence review, separate
one-shot local tool-free confirmation, cited model claims or truthful insufficiency,
then navigation to those same selected original spans. Nothing is selected by default.
Text highlighting/Find selection is not context authority. This is native source review,
not a second named-source consumer or a new capture/search engine.

[FolderAnswerReview](../src/Kora.Core/Context/FolderAnswers/FolderAnswerReview.cs)
accepts only original citation objects from that exact retrieval and preserves source,
revision, digest, UTF-16 span, question, target and original deadline. Foreign, cloned,
modified, duplicate, empty and over-limit choices are rejected, not trimmed.
Selection changes revoke derived reviews/answers/navigation; question/source/privacy/
call/owner/channel changes, cancellation and closure retain their existing revocation
and resource-join fences. Selection never refreshes files or extends retention.

The [native review](../src/Kora/FolderAnswers/LocalFilePreviewView.FolderAnswers.cs)
shows every chosen excerpt and provenance, unchanged question, combined excerpt byte
budget and unchanged global eight-citation/16 KiB excerpt/32 KiB envelope ceilings.
User-omitted retrieved excerpts and retrieval omissions are distinct disclosures.
[FolderAnswerContext](../src/Kora.Core/Context/FolderAnswers/FolderAnswerContext.cs)
binds only the chosen citations to host evidence IDs; unselected/foreign IDs cannot
become grounded claims. Its policy forbids claims of reviewing omitted sections or
the whole folder. Identity validation does not establish semantic truth.
The existing per-file whole-source/question/excerpt screening and one-shot consent
remain mandatory before model disclosure. This bounded I increment enables no runtime,
hosted destination, tools, new persistence, source purpose or named-source comparison.

## Retired native decoded-text measurement

The file preview no longer shows decoded-text statistics (UTF-16 code units,
Unicode scalars, re-encoded UTF-8 bytes or original source bytes). It was passive
technical feedback with no user decision attached, so it was removed in the UI/UX
simplification. Do not reintroduce it without a new product decision.
File admission is unchanged: `LocalFilePolicy.Decode` admits only strict UTF-8,
strips one optional leading BOM and enforces the existing byte bound. Preview,
exact text, wrapping, Literal Find, retrieval, citations and retained historical
read guards are unchanged.

## Delivered Durable Single-File Session Attachment - 2026-10-10

### Delivered Retained Attachment Metadata Catalogue - 2026-10-11

The [native catalogue](../src/Kora/AttachmentCatalogueView.axaml) supports bounded Browse/ExactId, stored lifecycle, media type, copy status, retained-byte bounds and loaded-page ordering. Explicit Search/Next/Cancel reads metadata under current private/source admission; opening or editing performs no body/path read.
The catalogue is a hosted workbench view. Narrow layouts stack its list and details; presentation loss clears the page, selection and Find, fences late reads and requires fresh explicit refresh on return ([hosted regressions](../tests/Kora.Windows.IntegrationTests/AttachmentCatalogueWindowTests.Workbench.cs)).

Engineering ID/range/digest and cross-row metadata-text query widgets were removed in [#422](https://github.com/roryprimrose/Kora/pull/422). Internal full-row, digest, audit-prefix, cursor and exact-source validation remain ([projection](../src/Kora/AttachmentCatalogueViewModel.cs), [summary](../src/Kora.Core/Storage/SessionAttachmentSummary.cs)).

Native Find searches only the selected already-displayed immutable metadata string, not hidden paths, bodies, other rows or the live filesystem. It retains privacy/source invalidation, bounded exact literals, nonoverlapping navigation and explicit focus outcomes through the [shared admitted state](../src/Kora.Application/Presentation/AdmittedMetadataFindState.cs).

The existing [preparation command](../docs/commands-records-and-devices.md#attach-one-text-file-to-an-exact-session-native-only) prepares a catalogue query only; it does not search, prove existence, capture bytes or confer authority. No additional preparation-only variants are approved by the existence of this route.

Actual Inspect revalidates the exact retained source and copy before disclosure; Held/Unavailable/Removed rows do not acquire body authority. Finite pages and explicit omissions are not an exhaustive inventory. Retention/removal still govern legacy copies and original files remain unchanged ([native tests](../tests/Kora.Windows.IntegrationTests/AttachmentCatalogueWindowTests.cs)).

### Native Capture and Retention

**Sessions > select an exact Active session > Attach text file to this exact Session** uses the trusted native picker and the same host-owned verified capture broker as local preview. It has separate metadata and durable-copy disclosure, followed by **Confirm: capture and retain this exact file for this Session**. Volatile preview consent never permits persistence.

The fixed product boundary is **one immutable file per exact session**, `.txt`, `.md` or `.markdown`, **262,144 original UTF-8 bytes including an optional BOM**, and **sixteen retained attachments across the current private profile**, with no implicit eviction.
Attach still refuses a second file. The separately reviewed replacement workflow below replaces only its exact retained slot; it is not silent overwrite. There are no folders, extra versions, managed sources, automatic refresh/watchers or model ingestion.

The selected exact session, generation, original native user request/task, private control revision and cancellation remain fenced through capture and atomic commit. The existing Windows fixed-drive canonical retained-handle, ancestor/reparse/hard-link, protected/generated/source-control, identity, stability, size, two-pass consistency, strict UTF-8 and release checks are unchanged.

The capture callback borrows authoritative original bytes only during that same admission, after native release. It never reopens a path or reconstructs bytes from displayed text. The existing private interaction database stores the exact BLOB plus validated source/revision/item/digest, original native metadata/request, owning private profile/session/generation, captured time and `strict-utf8-v1` projection provenance.

Interaction schema **8** adds `session_file`; snapshot format **1** is fixed and validated. The source-preserving version-7 migration retains every existing authority hash, memory/grant, queue/deadline, history and retention row. Unknown versions, malformed bodies, digest/scope/lineage disagreement, missing committed rows, downgraded authority or replaced storage fail closed, not into a new database or defaults.

**Inspect retained attachment / remove Kora copies** resolves only that exact session's retained historical snapshot after restart. Full bounded inert source and the same `lexical-lines-v1` exact citations are available locally without models or network. A retained Done session remains Done. Browsing and search never renew meaningful activity or trigger cleanup; the merged passive-inspection, source-copy, retention and ownership/privacy/call fences still apply.

This is explicitly a **historical admitted revision**, not a current filesystem or access observation. Changing, moving or deleting the original file does not refresh, rebind or reread it. Authority is the exact retained private session snapshot, not its old path. Removing/revoking that retained source, session deletion, unavailable/corrupt storage or closed host admission prevents disclosure and cancels late inspection/search.

Removal first reviews **Remove attachment and Kora copies** with exact session/generation, source/revision/item/digest, storage revision and complete inventory revision; a separate original native confirmation is required within two minutes. Native content is revoked before cleanup. The atomic trusted-audit transaction strips the body and path-bearing metadata, retaining content-free provenance only.

Owned copies are the private SQLite row/cells/free pages and owned PERSIST rollback journal. No artifact, staging, recovery export, backup, index or context-envelope copy is created. Uninventoried private artifacts/staging/backups and live/unresolved/Unknown work hold removal. Secure-delete and committed-journal verification reuse the memory deletion rules; a row deletion alone is not copy-removal completion.

Session disposition and ordinary retention include attachments in their existing source-revocation/inventory path. Failure or interruption leaves a revoked source or an explicit hold, never restored body authority; unrelated sessions, kept sessions and independent Perpetual grants remain separate. Original user files are unchanged. Logical owned-copy deletion is not forensic erasure of storage hardware.

No body, query, excerpt, filename or path enters preferences, logs, audit text, activity tags/Baggage, transcripts/history, speech, clipboard or model/provider requests. Native headers and source text are untrusted data. The six-ID read-only model registry is unchanged; no context descriptor is falsely marked Available.

Evidence: [Core exact-byte restoration](../tests/Kora.Core.UnitTests/Context/LocalFileRevisionRestoreTests.cs), [shared capture and release](../tests/Kora.Tools.UnitTests/Files/LocalSessionFileAttachTests.cs), [host fences/quiescence](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.Attachments.cs), [real private SQLite/native capture/restart/removal](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteSessionAttachmentTests.cs), and [native inert-source confirmation](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.cs).

Experiment assessment: these maintained tests close only this single-file capture/storage/native consumer. They do not supersede unique encrypted-artifact/DPAPI/rekey/backup, actual native/runtime/inference, RT1/RT2/MG1, containment or historical receipt failures. All experiment consumers and proofs remain retained. Full R26, managed knowledge, model use, OCR/vector/egress and installed/accessibility acceptance remain open.

## Delivered Exact-Session Retained Attachment Inspection Command - 2026-10-20

`session attachment inspect <session-id>` (typed or current-name ACTIVATED
voice) consumes only the existing retained-read **I - Implementation** contract.
`session attachment help` is included in recognition discovery. The reserved
session parser admits only a canonical nonempty lowercase D GUID; names,
paths/URIs, digests, selected windows and model targets are not addresses.
Malformed reserved input cannot become an answer or model fallback.

The [Application command orchestrator](../src/Kora.Application/Hosting/SessionAttachmentCommandService.cs)
observes one [exact-ID metadata slot](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.AttachmentInspection.cs), retains its strongly typed source/storage
identity and uses the [shared provenance resolver](../src/Kora.Application/Hosting/SessionFileAttachmentService.Inspection.cs)
to verify current session generation, lifecycle, captured generation, source/
revision/item/digest, original byte length/time and storage observation before
calling the [existing native controller](../src/Kora/SessionAttachmentWindowController.cs).
The controller repeats authoritative resolution before showing an inspection-only
instance of the same inert viewer. No fallback to the latest row or original path
is allowed after binding. Native source navigation continues to revalidate the
same retained source, and cancellation/privacy/ownership/source revocation clears
the native view. An outstanding review/control refuses without retiring it.

[Retained reads](../src/Kora.Application/Hosting/SessionFileAttachmentService.cs)
accept live original LocalUi or ActivatedVoice authority without invocation
authority; their trusted audit retains the original channel and content-free
HostActivity identity. The native-only capture/mutation gate is unchanged.
The general metadata catalogue remains native-only; command inspection has no
browse, predicate or continuation capability.
Retained searches remain separate native viewer gestures, not another voice
permission or command.
Command invocation never fabricates LocalUi capture consent. Capture/attach/
replace/remove are not exposed in the command-opened view and remain separate
reviewed native gestures. Core/Tools stay portable; Application orchestrates and
desktop owns windows. There is no new model catalogue or attachment model-use
policy.

Retained Active/Done inspection is passive: no task commit, activity renewal,
resume, cleanup, queue, model, transcript/speech/readback or clipboard payload.
Held/missing/corrupt/stale/current-work copies fail closed with native recovery;
no capture/read-original or automatic retry. Unknown runtime readiness is not
success. **E - Enablement / Q - RC** provider, physical storage, acoustic/hardware,
installed/accessibility and broader R26 qualifications are not asserted or run
by this bounded deterministic implementation.

Evidence: [strict grammar](../tests/Kora.Core.UnitTests/Commands/SessionAttachmentCommandTests.cs),
[source/revision/admission and nonmutation tests](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.AttachmentCommands.cs),
[reserved host routing and no content/speech/model tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.AttachmentCommands.cs),
and [private SQLite/headless same-controller inspection and pending-review preservation](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.Commands.cs).

## Delivered Reviewed Retained Attachment Replacement - 2026-10-10

**Sessions > exact Active session > Inspect retained attachment / remove Kora copies > Replace retained attachment** opens a fresh trusted native picker. It never automatically reads the old original path. The old source is historical, not present filesystem authority.
The native metadata review binds the old session/generation, storage revision, source/revision/item/digest and complete copy inventory to the new metadata-only review, original native request/task, private control and window lifetime.
It shows both origins, identities, old captured time and the new bytes/last-write observation, plus persistence and old-copy removal consequences. **Confirm: replace this exact retained attachment with the newly selected file** is separate consent, expiring after two minutes.

The same `LocalSessionFileAttach` / `LocalFilePreview` broker owns capture, strict UTF-8/BOM/exact bytes, two-pass consistency and native release. All fixed-drive canonical/reparse/hard-link/protected/generated/unstable and resource bounds remain unchanged.
Every fresh picker selection receives a new source identity, including picking the same path. No name/path inference preserves source consent; revision and item identities are also new. The old references cannot resolve into new bytes.

One transaction swaps exactly one body with its validated new snapshot; it never counts two retained slots, evicts another session or performs remove-then-attach. A profile with sixteen retained bodies may replace its own slot.
Snapshot format **1**, the original audit hashes and content-free old provenance remain unchanged. A content-free requested receipt precedes the swap attempt; commit uncertainty holds disclosure even if the still-current row is old.
The requested swap authority commit also holds new-body disclosure; neither requested phase is completion. A certified rollback terminal receipt permits only a fresh inspection of the unchanged old record.
While retaining the same task/database lease, Kora closes its SQLite connection, verifies/truncates only the owned committed PERSIST journal, checks the artifact inventory, then commits certified authority and the successful native task receipt before publication.
The inventory hash covers the current attachment descriptor, body and storage/audit revisions, so competing replace/remove/disposition/retention and work/lifecycle changes cannot reuse stale review.

#### Attachment publication state

Schema **31** stores one typed publication state per attachment slot (`session_file_state`): **Published**, **Removed**, **Replacement requested** (held for the named replacement task) or **Copy unverified** (held until certification or reviewed removal). Each state has a revision, the exact storage revision and a digest.
Disclosure, replacement, removal and recovery read only this state, cross-checked against the exact row (body present or removed) and the copy's own writer task. They never infer permission from historical audit outcomes. Every transition commits with its audit record and binds that record's sequence; the audit is read only to verify that binding and detect a restored older state, never to choose a phase.
Schema 30 stores had no typed state. The upgrade classifies each slot from durable operational facts only, without reading audit outcomes or body bytes: a removed body is Removed; a body whose own writer task succeeded is Published; a body whose own writer task is unfinished or interrupted is Copy unverified. A missing writer task or one from another session stops the upgrade, leaving the store unchanged.
An interrupted replacement request that never swapped the body therefore does not hide the verified copy after upgrade. That unfinished task is not rewritten or exempted and keeps its existing work and lifecycle holds. The upgraded state is unaudited and its revision is ordered after every existing binding, so an older bound state restored later is still rejected.
An unaudited state is never a replacement hold, and it's rejected when any binding is newer than the slot's own committed copy. Its phase is therefore fixed by the exact copy and its own writer task, so replacing a later bound state with an unaudited one can't release or invent a hold. Released Kora versions never wrote these bindings. A store whose slot has a replacement hold newer than its copy didn't come from a released version, so the upgrade stops and leaves it unchanged.
Done, Restore and Archive do not change the state. Reviewed removal, retention deletion and disposition record Removed.

Old native views, inspection/search work and citations retire before capture/publication. No old content, path or extra version is copied into audit, logs, preferences, context, speech, clipboard, artifacts or backups; no original file is written or deleted.
The resulting source is another **captured immutable historical revision**, with its exact captured time and origin, not a continually refreshed source or live access observation. Full inert text and `lexical-lines-v1` exact bounds/citations remain local-only.

Capture/cancellation or transaction rollback before mutation preserves the exact old durable record, not a refreshed view; explicitly reopen it after failure. Once the swap commits, failed journal/inventory/certification or revoked admission leaves a durable disclosure hold, including after restart, never fallback to either body.
**Inspect retained attachment** then offers metadata-only **Remove attachment and Kora copies** recovery. Its separate confirmation removes the exact held new snapshot, retires only its proven unfinished replacement intent and verifies owned copies; it neither restores old content nor certifies a failed replacement.
Unrelated live/unresolved/Unknown work, unregistered copies, stale inventory and uncertain journal/storage remain holds. There is no automatic completion retry, replay, source history or version browser.

Evidence: [host old/new consent, quiescence and cancellation](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.AttachmentReplacement.cs),
[real native capture, exact-slot capacity and transactional hold/recovery](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteSessionAttachmentTests.Replacement.cs),
and [native controller/picker/review/reopen/removal](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.cs).
The maintained tests assert only these exact equivalents of the existing capture/storage/native consumers. No experiment is retired: unique native/runtime, legacy migration, encrypted-storage/rekey/backup, failure/recovery receipts and RT1/RT2/MG1/containment proofs remain retained. Full R26 and installed/accessibility acceptance remain open.

## Delivered Bounded Local File Preview

**Tray > Preview file (local inspection only)** and exact `preview file`
(typed or current-name ACTIVATED input) share `Kora.Tools.Files.LocalFilePreview`.
They open the trusted native single-file picker, never resolve a typed/spoken
path into read authority. Only fixed-drive absolute canonical `.txt`, `.md`,
and `.markdown` selections are supported: 256 KiB source bytes including an
optional UTF-8 BOM, 240 path characters, at most 32 path components, one file,
no enumeration/recursion. These limits live in `LocalFilePolicy`.

The Windows inspector opens **metadata only** and retains the file and all
ancestor handles without delete sharing. The selected file additionally
disallows write sharing. Handle-derived final path, volume/file identity,
link count, size and last-write metadata must agree; no reparse component,
hard link, hidden/system component, device, stream, non-fixed drive, path
alias/escape, generated/source-control metadata or protected root is accepted.
Kora roots come from `IApplicationDataPaths`; application/Windows/program and
common application data roots are also denied. Failures reject the whole
selection, not a success with undisclosed exclusions.

The native review displays canonical path, origin/host session, source/review
IDs, identity, bytes, last write, limits and privacy disclosure. **Confirm:
read this exact selected file locally** is the only admission route. The
review expires after two minutes (metadata-only revalidation); closed/stale
review IDs, another host session/task, voice/system confirmation, expired
origin/privacy/ownership/call generations and cancellation cannot read.
Confirmation starts a fresh linked host operation, not a resurrected trace.
Deferred cleanup uses a fresh linked recovery operation with the reviewed host
identity, including release-failure diagnostics after the selection trace ends.

Two bounded consistency passes through the same retained handle admit only
identical bytes and recheck identity/length before and after capture (at most
512 KiB plus one EOF probe byte read in total). Strict
UTF-8 never guesses an encoding or replaces malformed bytes. An optional BOM
is excluded from displayed text but retained in the SHA-256 digest of exact
source bytes. NUL/binary/control text is denied; Markdown is inert plain text,
without rendering, link resolution or execution. An admitted revision binds
original source/review/session metadata, fresh revision/item IDs, byte digest
and admission time. Empty files are valid. Content is published only after
native release and required typed requested/terminal audit outcomes.

The **volatile preview** is not a durable workspace attachment or registered
knowledge source. Nothing content-bearing is written to preferences, SQLite,
artifacts, logs, speech, transcripts, model requests or the clipboard by preview admission alone. The separate explicit
single-file local-answer request below does not inherit model-use authority from
this read consent. Raw
read buffers are cleared; discarded immutable CLR text becomes eligible for
collection, not a claimed cryptographic memory erasure. Close, `clear file
preview`, Cancel task, privacy/lock, generation changes, exit or ownership
loss discard the selected revision and release review handles. Pending
selection/read and unverified release block clean handoff; cancellation does
not fabricate quiescence. File/folder selection, confirmation and refresh release
discarded review handles before recording a cancelled or failed terminal.
Unverified release takes precedence over cancellation or invalid content:
the result is `Unavailable`, with a content-free failed typed audit reason
`resource-release-unverified`; clean handoff and further selection remain blocked.
This also applies when revocation occurs during terminal audit publication.
Cancellation-ignoring reads remain owned until they actually return and cleanup
has been attempted; no late preview is disclosed.
No watcher, automatic refresh/retry, ambient collection,
network parsing, inference, egress or document-derived authority exists.

R26.1c below extends this foundation to immediate-folder preview and search.
UNC/removable-drive ingestion, durable folder attachments, managed registry,
managed-source refresh, persistent/vector indexes, local/hosted grounded reasoning,
screens/images and later formats remain unavailable. This slice does not
qualify their gates. Native installed/accessibility acceptance remains
separate from deterministic contract and real Windows filesystem tests.
No experiment is removed: inference, storage, runtime and containment proofs
are not exactly superseded by a volatile file preview.

## Delivered Selected-Revision Lexical Retrieval

R26.1b adds a host-owned `LocalFileSearch` action over the existing admitted
`LocalFileRevision`; no additional filesystem authority is acquired.
The shared preview broker resolves exact source/revision/item/digest,
deliberate origin and original host session/task; captures its generation and
cancellation; and revalidates the same revision, admission/privacy/ownership/
call gates and terminal typed audit under the revocation lock before returning.
Replacement, revocation, source disposition, Cancel task, privacy, ownership
loss or disposal cancel/suppress late work. Outstanding worker work remains
nonquiescent even after clear; no current-path read, refresh, fallback copy,
ambient watching or folder/source expansion occurs.

The [preview broker](../src/Kora.Tools/Files/LocalFilePreview.cs) completes source retirement and notifies consumers even when a worker's cancellation callback throws.
That failure records only its type through existing diagnostics and a failed recovery activity; it does not retain displayed content or confer new consent.
The worker remains owned until physical completion, late excerpts receive no successful terminal audit, and reuse requires fresh selection/read confirmation ([regressions](../tests/Kora.Tools.UnitTests/Files/LocalFileSearchTests.cs)).

`ILocalFileRetrieval` and Core's `LocalFileLexicalRetrieval` implement
`lexical-lines-v1`: streaming chunks from the admitted exact Unicode projection,
without content persistence or a cache. Chunks honor blank-paragraph and ATX
heading boundaries, then line/size limits (128 lines / 2,048 UTF-16 characters).
Long lines prefer whitespace/punctuation/scalar token delimiters; unavoidable cuts preserve Unicode scalars and
CRLF pairs. Terms crossing a forced chunk boundary are not indexed as invented
prefix/suffix words. Headings are bounded context labels (64 characters);
the exact source remains in the immutable excerpt, not reconstructed Markdown.
Setext headings, Markdown semantics and byte-offset citations are not claimed.
This remains the unchanged default. The separate explicit run-only Markdown mode below does not alter `lexical-lines-v1`.

Queries are inert untrusted text, never instructions or authority. Central
`LocalFileRetrievalPolicy` rejects empty/degenerate/malformed or oversized
queries: 256 UTF-16 characters / 512 UTF-8 bytes, 32 unique terms, 64 characters
per term. Unicode letters/numbers and attached combining marks form terms;
punctuation/format symbols separate them. Form C + invariant uppercase and
ordinal dictionaries are culture-stable. Duplicate query terms do not change
ranking. Oversized source words are skipped whole. OR ranking uses matched
unique terms, saturated per-term frequency (16), then ascending source offset.
There are no embeddings, vector index, stop-word/language inference or models.

Only the best eight candidates are retained; all matching chunks are counted.
Results contain at most eight exact, unmodified excerpts with a combined
16 KiB UTF-8 excerpt budget. The ranking prefix stops before exceeding that
budget; truncation and total matching chunks are explicit. Every citation binds
source/revision/item IDs, digest of admitted original bytes (including BOM),
display filename, heading label, exact UTF-16 start/length and one-based
line/column start and exclusive end. CRLF is one newline, CR/LF also work;
columns are UTF-16, not grapheme/byte positions. No path is citation authority.
Observation time describes this query of the admitted revision, **not** a fresh
observation of the current filesystem. NoMatch, InvalidQuery, Busy, Stale,
Denied, Cancelled and Unavailable are distinct and carry no excerpts.

Native preview exposes exact selected-source search and complete inert text
inspection. Fixed `search file` / `inspect file` typed/current-name ACTIVATED
commands only focus that control; query text executes natively and never
enters conversation transcripts/history, model routing, speech, logs, audit
identifiers, clipboard or durable storage. All result content stays native/
volatile and is cleared on close. The current R06 six-ID read-only registry
cannot safely describe an unavailable content-bearing model operation; it is
unchanged, with no model tool or result egress. Required typed audit failure
blocks result publication. Source-generated logs report only bounded outcome,
count/truncation and failure type; child host activities preserve session/task
correlation without content/path tags.

### Delivered preparation-only native lexical query - 2026-10-20

Original typed/current-name ACTIVATED `prepare file search for "<query>"` and `prepare folder search for "<query>"` only prepare the existing native inspection query. Final-quoted doubled-quote escaping preserves case, punctuation, Unicode and interior spaces before shared normalization ([grammar](../src/Kora.Core/Context/PreparedLocalSearchCommand.cs)).

The parser reuses strict single-line Unicode validation and canonical lexical limits, without truncation or repair.
Reserved malformed `prepare file/folder` input is consumed before questions, approvals, transcript presentation or model fallback; inline `search file <query>` stays invalid ([raw dispatch](../src/Kora.Application/ViewModels/MainViewModel.cs), [parser tests](../tests/Kora.Core.UnitTests/Context/PreparedLocalSearchCommandTests.cs)).

Admission requires exactly the requested already-confirmed volatile file or complete folder revision. The host freezes that revision object, exact references and original origin, then rechecks current name/input, privacy topology, host/ownership, call revision and voice consent/recovery at queued dispatch.
No newest-source substitution, path/name selector or retained-attachment targeting exists ([host](../src/Kora.Application/ViewModels/MainViewModel.PreparedLocalSearch.cs)).

A scoped one-use handoff expires after synchronous delivery. The native controller checks UI-thread ownership and exact window revision; the window sets lexical mode/query, invalidates old citations and reports **PREPARED / REVIEW NEEDED**, never search success.
Text changes/focus/late callbacks cannot execute retrieval ([handoff](../src/Kora.Application/Presentation/PreparedLocalSearchEventArgs.cs), [controller](../src/Kora/LocalFilePreviewWindowController.cs), [native hook](../src/Kora/LocalFilePreviewView.PreparedSearch.cs)).

Only the user's separate existing native Search action invokes the same audited `LocalFileSearch`; `SearchFileAsync` / `SearchFolderAsync` retain their LocalUi-only exact-source guards.
Preparation adds no read/search/refresh, metadata capture, Attach, consent, model/provider, clipboard or retention authority; query/source bodies never enter response/transcript, logging, audit, tags/Baggage or persistence ([guards](../src/Kora.Application/ViewModels/MainViewModel.Files.cs)).

Deterministic [portable admission tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.PreparedLocalSearch.cs) and [headless native tests](../tests/Kora.Windows.IntegrationTests/PreparedLocalSearchWindowTests.cs) cover preparation versus separate execution.
This is bounded I only: preview consent, retained attachment and [reviewed source-use admission](Security_Data_Flows.md#reviewed-localonly-source-use-risk-admission) stay separate; no unrelated E/RC-Q, physical/audio/provider or installed-accessibility qualification is claimed.

Experiment disposition: maintained deterministic chunk/citation, bounds,
revocation/cancellation/isolation and no-egress tests now cover this exact
production slice. No executable experiment is superseded or removed. In
particular R02 inference answer quality, actual resource/offline/cessation,
RT1/RT2/MG1 and durable storage/enterprise-cache trials remain distinct and
retained. This slice does not qualify grounded reasoning or installed native
accessibility acceptance.

## Delivered Opt-In Markdown Structure-Aware Retrieval - 2026-10-11

R26.1g adds **Markdown structure-aware (opt-in, this view only)** in the exact native volatile file/folder preview and retained Session attachment viewer. Each new/replaced/reopened view starts at **Lexical lines (default)** / `lexical-lines-v1`; nothing is saved or changed globally. Choose the second mode, then explicitly Search. Queries remain unmodified native-only text.

The stable selected version is **`markdown-structure-v2`**. It uses the same `ILocalFileRetrieval`, `LocalFileSearch` action and already-admitted exact snapshot, not a new read, path lookup or model route. Retained search still resolves and rechecks the validated historical storage snapshot, owning session/storage revision and native inspection authority; it does not re-read the old original path.

Mode/query generation, exact callback source and result policy metadata remain bound together. Changing mode/query, Cancel local search, replacing/revoking a source or closing the view clears citations and cancels/suppresses late work.
Unsupported enum values or returned policy versions deny explicitly; there is no fallback to v1. Mode selection/restoration grants no model, transcript, audit or retention authority.

The deterministic scanner operates only on the original exact Unicode projection, without regex evaluation, renderer, parser package, resource loading or execution. `.md` / `.markdown` use this documented **bounded subset**, not full CommonMark:

- Top-level ATX headings: one to six `#`, followed by space/tab or end of line; at most three leading spaces. Labels retain authored source characters, including closing markers, bounded to 64 UTF-16 characters without splitting a scalar.
- Standalone single-line Setext headings: an eligible text line at a block start followed immediately by a uniform `=` or `-` delimiter with at most three leading spaces and optional trailing space/tab. Multiline Setext, list/quote/indented/table/raw-HTML/inline-code candidates are not promoted to headings.
- Backtick or tilde fences: at least three identical markers, at most three leading spaces; backtick opening info cannot contain backticks. Closing markers must match, be at least the opening length and have only trailing spaces/tabs. Short, mixed or info-bearing apparent closers stay code text.
- Heading/delimiter/fence-looking lines inside a fence never create section authority. Unclosed fences stay opaque through EOF. List containers and raw HTML are conservatively opaque until a blank line; unfinished inline backtick spans suppress subsequent heading recognition until the matching run. Nested/container/full inline Markdown semantics are unsupported.
- Small whole sections, paragraphs and code blocks stay contiguous when within 2,048 UTF-16 characters and 128 physical lines. Larger sections split at authored block boundaries; oversized blocks/long lines are bounded with the original scalar/CRLF-safe cuts. These and incomplete formats are labelled **structural fragments**, never falsely advertised as intact blocks/sections.

Lists, tables, code bodies, links, image references and authored alt text remain exact inert source text and are lexically searchable. There is no rendering/normalization of excerpts, executable-link navigation, URL fetch, download, OCR or generated image description. Passive exact citation-to-source navigation is delivered separately below.
Heading context separately cites an actual authored bounded label span/location; excerpt start/length and one-based UTF-16 line/column end-exclusive citations still reference the original projection. BOM bytes remain in the unchanged source digest/reference.

`.txt` explicitly uses the original line chunks under the selected v2 result policy. Other formats remain inadmissible under `LocalFilePolicy`; filenames never bypass strict UTF-8/control/size admission. A folder chooses structural or plain chunks per supported file, with **one global ranking/budget**, not per-file top-eight merging.

There is **no overlap** or duplicate chunk inflation. Existing canonical OR ranking, NFC/invariant terms, ordinal canonical file order/source-offset ties, frequency saturation at 16, 256 UTF-16 / 512 UTF-8 query bytes, 32 unique terms / 64 term characters and eight citations / 16 KiB combined UTF-8 excerpts are unchanged.
Total matching chunks/truncation and cancellation checks remain explicit. Forced cuts cannot invent matching token prefixes/suffixes.

Source/session/task/privacy/ownership/control/call generations, native release, trusted requested/terminal audit and resource-quiescence fences remain authoritative. No database schema, index, derived body, preferences, provider/egress, clipboard, history, speech or durable knowledge authority is added. Pure lexical citations do not qualify reasoning or full Markdown/managed-source support.

Maintained evidence: [policy and shared ranker](../src/Kora.Core/Context/LocalFileLexicalRetrieval.cs), [bounded scanner](../src/Kora.Core/Context/LocalFileLexicalRetrieval.Markdown.cs), [v1 regression](../tests/Kora.Core.UnitTests/Context/LocalFileRetrievalTests.cs).
[V2 exact golden/boundary corpus](../tests/Kora.Core.UnitTests/Context/LocalFileMarkdownRetrievalTests.cs) and [shared broker](../tests/Kora.Tools.UnitTests/Files/LocalFileSearchTests.cs) prove the selected algorithm and publication route.

[Run selection and late discard](../tests/Kora.Application.UnitTests/Presentation/LocalFileSearchSelectionTests.cs) and [retained validated workflow](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.Attachments.cs) cover the admitted host consumers.
[Native selector/cancellation/source replacement](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.cs) covers the native consumer, not installed OS/accessibility acceptance.

Experiment assessment: this corpus is exact equivalence only for deterministic chunk/rank/citation and admitted native search consumers. No detector or experiment is retired.
The [local-inference proof](../experiments/r02-local-inference-proof/README.md) consumes the real reasoner/probe, not this retrieval contract; selected synthetic-context answer quality, CPU/context/resource, offline/cessation witnesses remain unique.
The [runtime proof](../experiments/r02-runtime-proof/README.md) retains actual SDK/provider mediation and failed-hook witnesses. The [RT1 .NET receipts](../experiments/r02-dotnet-control-proof/EVIDENCE.md) retain selected-profile runtime/session-I/O/containment observations and rejected or unexecuted candidate evidence; lexical source scanning is not their equivalent.
Unique storage/migration/recovery, native/offline/resource, RT2/MG1, quality and historical failure witnesses remain retained. Full R26, model grounding/provider qualification and installed-native gates remain open.

## Delivered Passive Exact Citation-to-Source Navigation - 2026-10-11

R26.1h adds selectable native citation rows and **Show exact cited source span** in admitted text/Markdown file/folder previews and retained Session attachment inspection. Only that explicit action focuses an accessible, non-selectable inert source-span control. Search completion and row updates never steal focus. The full original source remains below; the span shows exact end-exclusive line/column and UTF-16 offsets with host-held source/revision/item IDs and the original-byte SHA-256 digest.

The current successful admitted query/mode/result generation owns each selectable row by reference. A serialized/equal-but-foreign citation cannot select a source. Folder navigation switches the actual admitted item by its exact complete reference, never display name, path, list index or query text. Identical text/digests or duplicate display labels do not confer identity.

One [Core resolver](../src/Kora.Core/Context/LocalFileLexicalRetrieval.Citations.cs) checks exact source/revision/item/digest, nonnegative bounded range without addition overflow, scalar/CRLF boundaries, exact original excerpt and one-based UTF-16 start/exclusive-end locations. It reuses the authoritative v1/v2 chunk scanner to validate declared heading context and structural-fragment meaning; no second Markdown parser or normalized/rendered projection is introduced.

Navigation revalidates current host admission immediately before resolution and after awaited work. Retained inspection re-reads only the authoritative current private stored snapshot through `SessionFileAttachmentService.Read`, checking the original exact session/storage revision and file reference; no cached-body fallback or original-path lookup occurs. This is passive disclosure of the same historical retained admission, not filesystem content acquisition, live freshness, new attachment consent or renewed session activity/cleanup.

Query/mode changes, Cancel local search, citation selection replacement, source replacement/refresh/revocation, privacy/call/ownership/lifecycle changes and close/disposal clear navigation and cancel/suppress late callbacks. Removed/replaced retained references never resolve newer bodies. Failure is explicit unavailable/recovery; no wrong-file/default fallback. Native work/handlers are bounded by existing original file/folder and citation limits, with one span control rather than a control per source line.

Navigation adds no filesystem read/picker/refresh, source attachment mutation, executable link/script, URL/image/browser fetch, clipboard selection/copy, model context/egress, speech/history/export, preferences/index or body logging. BOM/original byte provenance, unchanged default `lexical-lines-v1`, opt-in `markdown-structure-v2`, ranking/truncation and trusted search/audit publication remain unchanged.

Evidence: [exact/forged Unicode/BOM/range/heading policy](../tests/Kora.Core.UnitTests/Context/LocalFileCitationTests.cs), [generation and row-reference admission](../tests/Kora.Application.UnitTests/Presentation/LocalFileCitationSelectionTests.cs), [actual native single/folder span, viewport, focus/accessibility and stale callback proof](../tests/Kora.Windows.IntegrationTests/LocalFileCitationWindowTests.cs), and [retained real-store/native span with no recapture](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.cs).

Experiment equivalence is limited to deterministic exact citation resolution and these native passive consumers. No experiment or historical receipt is retired: native/runtime/offline/resource, privacy/storage/migration/recovery, containment, RT1/RT2/MG1 and model-quality proofs remain unique. Full CommonMark/rendering, managed sources, model grounding/providers, installed/OS-accessibility acceptance and broader R26 qualification remain separate and open.

## Bounded Current Immutable Single-File Local Answer Implementation - 2026-10-20

Exact typed/current-name ACTIVATED **`answer file`** opens the native question control for the already admitted current **single-file** volatile snapshot.
It does not choose a source, read a path, reuse a folder/retained attachment, or send a question to a model.
Inline questions/paths after the fixed command are rejected ([command](../src/Kora.Core/Context/LocalFileCommand.cs), [routing](../src/Kora.Application/ViewModels/MainViewModel.Files.cs)).

The native **Use this exact snapshot once to answer locally** control is a separate explicit source-use request for the displayed exact revision and unchanged native question. Preview consent is not model-use consent.
Question/excerpts/claims stay native and volatile, outside conversation history, speech, clipboard and retained bodies ([native control](../src/Kora/LocalFilePreviewView.Answers.cs), [host continuation](../src/Kora.Application/ViewModels/MainViewModel.FileAnswers.cs)).
The control separately discloses creation of the exact displayed `Local context` session and one-shot task, distinct from volatile file-preview lineage.
Only content-free host lifecycle receipts are durable; preview consent never authorizes that creation implicitly.

The registered per-action [LocalFileAnswer](../src/Kora.Tools/Files/LocalFileAnswer.cs) holds the existing [immutable preview broker](../src/Kora.Tools/Files/LocalFilePreview.cs) generation/cancellation/terminal-audit boundary through retrieval and answer resolution.
It uses `ILocalFileRetrieval` / `lexical-lines-v1`, the unchanged 256-character / 512-UTF-8-byte question, 32 unique terms / 64-character term and eight-citation / 16-KiB-excerpt limits ([policy](../src/Kora.Core/Context/LocalFileRetrievalPolicy.cs)).

Exact source/revision/item/digest, original session/task, deliberate origin and source generation are revalidated.
Every excerpt uses the authoritative immutable citation resolver before context construction and again before publishing; source text is never reconstructed or reread.
Cancel/clear/refresh/revocation, native question edit/close and private/call/ownership changes retire the owned work and suppress late claims ([action](../src/Kora.Tools/Files/LocalFileAnswer.cs), [generation owner](../src/Kora.Application/Presentation/LocalFileAnswerSelection.cs)).

The [file-specific binding](../src/Kora.Core/Context/LocalFileAnswerContext.cs) creates only `LocalOnly` `ModelContextEvidence` with host-owned opaque evidence IDs and exact unmodified excerpts.
It uses the existing [ModelContextEnvelope serializer](../src/Kora.Core/Dependencies/ModelContextEnvelope.cs) with `ModelToolMode.None`; complete JSON and escaping must fit 32,768 UTF-8 bytes.
The authoritative serializer emits an empty tool catalogue; file code does not duplicate envelope serialization.
Over-limit input is explicitly rejected, never shortened. Lexical matching count/truncation is disclosed separately from complete envelope admission.

The [file action](../src/Kora.Tools/Files/LocalFileAnswer.cs) directly consumes the shared Core [IModelContextRunner](../src/Kora.Core/Dependencies/IModelContextRunner.cs), not a file-specific executor interface, Application wrapper, durable-task bridge, direct reasoner/transport or hosted fallback.
After affirmative file source-use admission, it submits the exact explicitly reviewed target for genuine durable admission.
Only an issued [IAdmittedModelContextTurn](../src/Kora.Core/Dependencies/IAdmittedModelContextTurn.cs) may supply the exact request used to construct the envelope/evidence.
The proposed target and freshness callback alone confer no host authority. Rejected admission constructs no envelope; an abandoned, foreign or unknown-generation lease is disposed without model work.
The shared executor alone records session/control intent, typed local-context dispatch and truthful terminal receipts, calls `ModelTurnHost` with explicit Local selection and waits for physical quiescence.
The file action requires an exact original-request receipt with `Completed` / durable `Succeeded` before publishing successful cited claims; absent, mismatched or uncertain receipts never produce an answer.
Successful host responses alone may resolve the strict file-answer JSON schema.
Each supported claim needs at least one exact admitted evidence ID; unknown, duplicate, malformed, foreign-request or hosted references produce no claims.
Each returned ID resolves through the host-held source/revision/location map and exact `ResolveCitation` immediately before claim disclosure.
Unsupported and no-lexical-evidence are explicit distinct outcomes ([binding](../src/Kora.Core/Context/LocalFileAnswerContext.cs)).
Each explicit native answer request consumes the snapshot's one-shot target, including invalid, unavailable, cancelled or uncertain outcomes.
The answer control disables further dispatch before awaiting work; edits still clear claims/citations but never silently create another session/task, retry the old target or choose an existing target.

After that operation has actually joined, **Review another question on this exact snapshot** clears the old claims/citations and displays a fresh one-shot `Local context` target over the same immutable source. This explicit native review performs no read, refresh, model call or durable admission. A separate **Use this exact snapshot once to answer locally** gesture is still required, with fresh source-use and runtime admission. Cancellation or an in-flight question edit reports that no answer is claimed and keeps recovery closed until the owned answer operation returns, including asynchronous lease disposal. Retired, replaced or privately unavailable sources cannot use old recovery/submit controls; make a fresh source selection instead. No consent, consumed target or source lifetime is renewed automatically.

Claim references map back to host-held original citation objects, not model-supplied paths/locations.
Native rows and per-claim descriptions retain original source/revision/item/digest and UTF-16/line/column spans; explicit **Show exact answer citation** reuses inert exact-source navigation.
Citation identity validation is not a claim of semantic truth or answer-quality qualification ([native answer view](../src/Kora/LocalFilePreviewView.Answers.cs), [shared navigation](../src/Kora/LocalFilePreviewView.Citations.cs)).

**Exact consumed I boundary:** the shared source-use risk admission service is composed under the [2026-10-29 product decision](Decision_Register.md#automatic-reviewed-local-source-use-admission---2026-10-29).
[ILocalFileModelUsePolicy](../src/Kora.Core/Context/ILocalFileModelUsePolicy.cs) is distinct from read consent.
The production [LocalSourceUsePolicy](../src/Kora.Application/Context/LocalSourceUsePolicy.cs) validates exact original citations and screens the whole immutable source, original question and selected excerpts before shared admission, evidence/envelope construction or dispatch. Admission labels content private LocalOnly, not non-sensitive.
The explicit unavailable fallback still reports `SourceUsePolicyMissing` / `SourceUseUnavailable`; detected risks deny use, and malformed/incomplete screening remains unavailable. Deterministic fakes exercise execution without asserting that source contents are safe.
Awaited source policy receives the exact immutable revision, unchanged question and selected citations with original host correlation.
Revocation/cancellation while classification is pending suppresses context construction and execution; a source-policy I/O/state failure records a failed terminal file audit, logs only its failure type and publishes no claims.
Evidence IDs from another question are rejected even when both questions use the same immutable source revision.

**Shared execution integration:** consumes the peer-owned two-phase Core contract at `470a03444d07a07a776f82572ce87dff90cf4bbf` plus the explicit source-policy boundary at `d881bd2d85d99b0a554625213b3e5576bc224b1c` and their committed dependencies.
The reviewed-target refinement at `4109d2857a9ae746ec5fbfc7ba92e02037ad91c1` keeps original volatile source lineage separate from the distinct durable execution target.
The native view displays the fixed target before consent; file code never treats the source's transient session/task as durable execution authority, and evidence binds only the target request returned by actual admission.
The source gate and broker/native cancellation remain attached through the shared executor and [model-host consumer fence](../src/Kora.Application/Dependencies/ModelTurnHost.Execution.cs), including asynchronous revalidation, tool rejection and final disclosure.
This consumer does not edit shared execution, serializer, transport, protocol or durable writers ([file action](../src/Kora.Tools/Files/LocalFileAnswer.cs), [shared execution contract](Local_Inference.md)).

Production model registrations remain unqualified/unavailable ([model registrations](../src/Kora.Application/Dependencies/ModelTurnHost.cs)).
This bounded implementation does not enable or qualify R26.3, hosted egress, managed libraries/corpora, embeddings, folders, generic content tools, provider/containment or installed/hardware trials ([I/E/Q policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

Maintained deterministic evidence:

- [Exact binding and malformed output](../tests/Kora.Core.UnitTests/Context/LocalFileAnswerContextTests.cs).
- [Action/read/limits/revocation/audit](../tests/Kora.Tools.UnitTests/Files/LocalFileAnswerTests.cs).
- [Selection ownership](../tests/Kora.Application.UnitTests/Presentation/LocalFileAnswerSelectionTests.cs).
- [Shared durable executor consumer](../tests/Kora.Application.UnitTests/Dependencies/LocalContextTurnWorkflowTests.FileAnswers.cs).
- [Exact command routing](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.FileAnswers.cs).
- [Headless native controls](../tests/Kora.Windows.IntegrationTests/LocalFileAnswerWindowTests.cs).

No experiments or E/Q gates are retired or rerun by this increment.

The earlier `d5cfa31` disposal-outcome failure is superseded by the peer's two-phase revision and maintained [shared lifecycle checks](../tests/Kora.Application.UnitTests/Dependencies/LocalContextTurnWorkflowTests.cs).
The consumed workflow additionally tests malformed dispatch readback, exact terminal identity, abandonment, queued cancellation, source-validation failures and exception-safe terminal cleanup ([boundary tests](../tests/Kora.Application.UnitTests/Dependencies/LocalContextTurnWorkflowTests.Boundaries.cs)).
The unchanged [100% portable line/branch gate](../.github/workflows/ci.yml) remains required, alongside the Release build and maintained deterministic native/SQLite consumers; passing those checks is not production source-use qualification.
Production source-use admission now follows the bounded [reviewed LocalOnly risk contract](Security_Data_Flows.md#reviewed-localonly-source-use-risk-admission); model qualification remains unavailable. Passing fake/source-identity checks do not qualify semantic answer grounding, an empty-tool transport or comprehensive source classification.
The explicit product decision replaces the unspecified affirmative-classifier prerequisite only for these existing consumers. Preview consent, narrow credential screening alone, a fake allow, local-only disclosure and generic durable admission remain insufficient. Complete bounded screening, exact bindings and separate original-user source-use consent are required. No permissive fallback or provider enablement is composed.

## Native admitted-source soft wrapping

The native **Wrap admitted text** checkbox is presentation-only for the existing
complete original source control shared by single-file, captured-folder item and
already admitted retained-attachment views. All three retain their actual default
`NoWrap` / horizontal `Auto` scrolling. Checked selects `Wrap` / horizontal
`Disabled` scrolling so the source measures against the current viewport, including
resize and reader scale; vertical scrolling stays unchanged. No text-length
restriction or source transformation is introduced.

[One current-source policy](../src/Kora/LocalFilePreviewView.Wrapping.cs) resets
the volatile choice on source replacement, folder selection (including returning
to a previous item), review, private revocation and close. No per-source cache,
preference, saved/global setting or new authority exists. Retired handlers detach
and cannot affect a replacement, including identical content. Metadata review has
no checkbox. Retained source admission and its original read channel are unchanged:
toggling performs no read, revalidation, capture, consent, activity renewal or I/O.

Only `TextWrapping` and source horizontal scrollbar behavior change. Original
bytes/digest, decoded text, Unicode, tabs, newlines, literal query/case/count/ordinal/
UTF-16 matches, ranked results and exact citation coordinates remain untouched.
Visual rows must never be described as logical lines or citation locations.
Wrapping does not rerun Find/search, reset its cursor or change the span/notices.
Native layout/BringIntoView continuations also require the same current source,
span and layout generation before focus; wrapping cannot complete stale focus.

[Headless tests](../tests/Kora.Windows.IntegrationTests/LocalFileWrappingWindowTests.cs)
cover actual profile defaults, both directions, long-line viewport measurement,
resize/scale, accessibility/keyboard and source/focus revocation. This consumes only
the existing admitted-source/native presentation I subset. Portable production is
unchanged; its existing raw 100% line and branch gate remains required with no new
exclusions. Installed accessibility, provider, hardware and unrelated E/Q evidence
are not implementation prerequisites or newly claimed qualifications.

## Delivered Native Current-Source Literal Find - 2026-10-12

**Find first / Find next / Find previous / Clear literal Find** navigate only the currently displayed exact immutable text file: volatile single-file preview, the current captured-folder selector item, or an exact retained Session attachment. This native presentation control is separate from ranked lexical/Markdown retrieval and citations. Typing does not scan, change files or move focus.

The one-line literal defaults to case-sensitive `StringComparison.Ordinal`. The accessible native **Match case** checkbox defaults checked on every new/replaced view; unchecked explicitly selects `StringComparison.OrdinalIgnoreCase` for this original-file Literal Find profile only. Neither mode trims, normalizes, folds accents, uses current culture, token OR, regex, wildcard, word stemming, fuzzy or semantic interpretation. Spaces and metacharacters are preserved. Shared 256 UTF-16 / 512 strict UTF-8 bounds apply; malformed Unicode, control/format characters and line/paragraph separators reject explicitly. No query enters typed/PTT transcripts.

Changing Match case or query retires match/count/ordinal/navigation/focus claims, cancels pending work and advances the invocation generation without I/O or implicit Find. A separate fresh **Find first** is required. Comparison is captured with the exact source, original query and generation; even a mode round trip cannot publish an old callback. Opt-in portable spans bind exact source text, exact query and comparison, and the LocalFile adapter additionally checks the unchanged typed original-byte source identity. Only ordinal and ordinal-ignore-case comparisons are accepted. Shared API defaults and existing case-sensitive results remain unchanged for clipboard, metadata, Details, owned drafts and other consumers. No comparison is added to canonical IDs, digests, paths, source identities, policy matching, model lexical retrieval or citation authority.

First scans from zero. Next starts after the selected match's exclusive end; Previous reverses the same counted forward nonoverlapping sequence, not an overlapping alternative. Next/Previous require a canonical match; exhaustion retains the anchor ordinal and total but clears the span and claims no current match or focus. First alone reports zero matches ([shared policy](../src/Kora.Core/Context/SnapshotLiteralFind.cs)).

One span is selected per action, with the unchanged query's UTF-16 length and the exact original-source substring, not a transformed query, even when case differs. No all-occurrence collection or index is built. The inert panel shows literal labels, original end-exclusive UTF-16 offsets and exact source/revision/item/original-byte digest, not a ranked citation or heading. Complete source remains unchanged and non-selectable below ([window](../src/Kora/LocalFilePreviewView.Find.cs)).

### Exact immutable LocalFile occurrence count and ordinal - 2026-10-18

Explicit Find now reports an accessible exact total and selected ordinal for only the admitted, currently displayed immutable `LocalFileRevision`. It does not count other folder items, retained attachments, corpus/retrieval results or live disk. Empty and no-match originals report total 0 and selected ordinal 0 ([window tests](../tests/Kora.Windows.IntegrationTests/LocalFileLiteralFindWindowTests.cs)).

The [LocalFile adapter](../src/Kora.Core/Context/LocalFileLiteralFind.cs) and [clipboard adapter](../src/Kora.Core/Context/ClipboardLiteralFind.cs) reuse one [authoritative counted rule](../src/Kora.Core/Context/SnapshotLiteralFind.cs). For `aaaaaXaa` / `aa`, the forward sequence starts at 0, 2, 6 and Previous from 6 selects 2, not 3. Ordinary uncounted Find and ranked retrieval remain unchanged ([policy tests](../tests/Kora.Core.UnitTests/Context/LocalFileLiteralFindTests.cs)).

Totals are scanned from displayed immutable text without an index, cache, count persistence or an extra read. Query and canonical cursor admission precede retained reads. Publication still awaits the existing asynchronous full-source validation, exact identity/body, generation, privacy, cancellation and focus fences ([window](../src/Kora/LocalFilePreviewView.Find.cs), [tests](../tests/Kora.Windows.IntegrationTests/LocalFileLiteralFindWindowTests.cs)).

This consumes the existing immutable-source, shared literal policy and native Find I subset only. It adds no model/provider/device/clipboard-write/authority path. E/Q and installed accessibility qualification remain separate; unqualified runtime/provider/egress/wake/profile-original writers remain unavailable ([delivery policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)).

The shared handler captures source instance, exact query, cursor and view generation before work. Each action reuses citation navigation's authoritative resolver and current-admission predicate before disclosure and in-window focus. Retained actions revalidate only the private SQLite original-body/session/storage/source snapshot, never the original filesystem path, capture, attach or replace.

Folder selection and citation navigation switch the actual Find subject and clear the old query/cursor. Query edits, ranked query/mode/search/cancel, citation selection, source/review recomposition, Clear and close retire pending Find.

Existing ownership/call/session/retention/replacement/removal shutdown clears content and query. Late callbacks cannot retarget identical bytes or a newer view. Stale/unavailable/invalid inputs disclose no match or fallback.

No new command/model-tool descriptor, data-read authority, publication, activity renewal, clipboard/drag/export, HTML/link/browser/image execution, speech/history, preferences, cache, model context or egress is added. Existing inspect/search commands still focus ranked native inspection; literal navigation is native-only.

Original 256 KiB file bounds, sixteen retained bodies, storage schema/format, citation ranking/eight-result/16 KiB limits and private audit fences are unchanged.

Evidence: [portable span/query tests](../tests/Kora.Core.UnitTests/Context/LocalFileLiteralFindTests.cs), [native surfaces, selection, cancellation and focus](../tests/Kora.Windows.IntegrationTests/LocalFileLiteralFindWindowTests.cs), and [retained Done/private SQLite after original deletion](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.Find.cs).

These fixtures qualify only this bounded native presentation path. No experiment, historical failure receipt or RT1/RT2/MG1/PV1, offline CPU/inference, containment, hardware, installed-native/accessibility, physical-storage or physical STOP proof is retired. Broader R26/managed knowledge/model answers remain unqualified; profile-original editing remains security-boundary deferred.

## Delivered Bounded Folder-Scoped Lexical Retrieval - 2026-10-09

R26.1c extends the volatile R26.1a/b foundation, not the durable R26.2 lifecycle. **Tray > Preview folder (immediate files, local lexical search)** and exact `preview folder` use the trusted native single-folder picker. Typed/voice paths do not authorize reads ([native selection](../src/Kora/LocalFilePreviewWindowController.cs), [commands](../src/Kora.Core/Context/LocalFileCommand.cs)).

The [shared native consent viewport](../src/Kora/LocalFilePreviewView.cs) is keyboard-focusable before separate confirmation: Page Up / Page Down and Home / End expose the complete metadata and disclosure without reading content or granting consent. Metadata-only reviews use the full available window area.

Replacement and closure clear old metadata/accessibility text and disable detached confirmation controls; file/folder refresh and retained attachment reviews share this presentation lifecycle ([behavioral regressions](../tests/Kora.Windows.IntegrationTests/LocalFileReviewWindowTests.cs)). This is deterministic implementation evidence, not installed accessibility qualification.

Admission is all-or-nothing: **1–32 immediate files**, **1 MiB (1,048,576 bytes) combined original bytes**, and the unchanged **256 KiB (262,144 bytes) per file**, including any UTF-8 BOM. Empty individual files remain valid; empty folders are rejected. Files are ordered by ordinal canonical path, independent of enumeration order. Any subdirectory, including an empty, generated, hidden or text-named directory, rejects the whole selection; there is no recursion or silent partial admission ([folder policy](../src/Kora.Core/Context/LocalFolderPolicy.cs)).

The Windows inspector applies the same fixed-drive absolute canonical path, verified-handle, sharing, ancestor, reparse, hard-link, hidden/system, protected/generated/source-control and unstable-source policy to the root and every immediate file. Unsupported extensions, including archives/binaries, reject the whole inventory before content reads. Strict UTF-8 and binary/control-text sniffing remain the single-file decoder's authority; renaming binary data does not bypass decoding ([inspector](../src/Kora.Windows/Context/WindowsLocalFileInspector.cs), [file policy](../src/Kora.Core/Context/LocalFilePolicy.cs)).

Metadata-only review lists the complete canonical root identity, original host session/origin, review/source IDs, and every file's path, native identity, bytes and last-write observation, with count/byte/recursion/privacy disclosure. **Confirm: read every exact reviewed immediate file locally** confirms only that inventory within the existing two-minute review deadline. All root/ancestor/file handles remain retained until capture or revocation; each file excludes write/delete sharing ([native review](../src/Kora/LocalFilePreviewView.cs), [broker](../src/Kora.Tools/Files/LocalFilePreview.cs)).

Exact inventory and retained identities are revalidated before and after capture. Each file uses the same two consistency passes, EOF probe, strict decoding and original-byte SHA-256 digest as R26.1a. Read work is bounded by 2 MiB plus at most 32 EOF probe bytes. Every item must succeed; any membership, identity, length, encoding, cancellation or release failure discards all staged revisions and clears raw buffers. Publication still requires verified native release and typed requested/terminal audit outcomes ([capture](../src/Kora.Tools/Files/LocalFilePreview.cs), [native consistency](../src/Kora.Windows/Context/WindowsLocalFileInspector.cs)).

The immutable folder reference selects the complete admitted set; each file retains its own fresh revision/item IDs and digest under the common reviewed source ID. `LocalFileSearch` and `ILocalFileRetrieval` search that set through the **same `lexical-lines-v1` implementation**, not independent per-file result merging. Unique matched terms and saturated frequency rank globally, then ordinal canonical file order and source offset break ties. The existing eight-citation / 16 KiB combined UTF-8 excerpt bounds apply once to the whole folder; all matching chunks are counted and truncation is explicit. No terms span files. Citations still bind the correct exact file source/revision/item/digest and unchanged UTF-16/line/column/heading/excerpt semantics ([folder revision](../src/Kora.Core/Context/LocalFolderRevision.cs), [shared retrieval](../src/Kora.Core/Context/LocalFileLexicalRetrieval.cs)).

The native surface inspects each complete inert file and searches only the selected immutable folder. `search folder` / `inspect folder` focus native query entry; queries and excerpts do not enter transcripts, history, models, speech, clipboard, logs or durable storage. `clear folder preview`, close, Cancel task, privacy/lock, call/ownership/generation change and disposal revoke the same shared broker. Single-file and folder selections replace rather than expand one another. Outstanding capture/search still blocks clean handoff until genuinely quiescent ([presentation](../src/Kora/LocalFilePreviewView.cs), [host gates](../src/Kora.Application/ViewModels/MainViewModel.Files.cs), [shared revocation](../src/Kora.Tools/Files/LocalFilePreview.cs)).

**This slice is folder-scoped admission + lexical search only, volatile only.** There is no durable cross-session attachment, managed registry, refresh, ambient watching, disable/remove lifecycle, persistent/vector index, embeddings, local-model reasoning, hosted egress or document-derived authority. R26.2 lifecycle and R26.3/4/5 runtime/format gates remain separate; R08 remains unqualified. No executable experiment is superseded. Installed native/accessibility acceptance remains outstanding; maintained portable tests and real Windows sharing/reparse/hard-link/protected-path/inventory tests cover this bounded slice ([Core tests](../tests/Kora.Core.UnitTests/Context/LocalFolderTests.cs), [broker tests](../tests/Kora.Tools.UnitTests/Files/LocalFolderTests.cs), [host tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.Folders.cs), [Windows tests](../tests/Kora.Windows.IntegrationTests/LocalFileTests.Folders.cs)).

## Delivered Explicit Volatile Preview Refresh - 2026-10-10

R26.1d extends only the host-held, currently admitted R26.1a/c file or immediate-folder preview. Native **Refresh this file/folder preview** and exact typed/current-name ACTIVATED `refresh file` / `refresh folder` share [`LocalFileRefresh`](../src/Kora.Tools/Files/LocalFileRefresh.cs) and the existing preview broker. They cannot supply a path, pick another source, confirm a read or submit a document to a model. Reserved refresh suffixes/malformed commands refuse locally, not through inference.

The broker captures the exact previous source/revision reference, original host request/session/task and eligibility/control lifetime. The operation reopens only the original trusted canonical path through the unchanged Windows inspector, requiring the same original physical file or directory identity. The same fixed-drive, ancestor, reparse, hard-link, protected/generated/source-control, hidden/system and stable-sharing policy still applies. Missing, replaced, aliased or unverified roots deny refresh; recovery is a fresh explicit native picker selection, never silent source rebinding.

Changed bytes/size/mtime of that same physical file are eligible for a **fresh metadata-only review** with a new review ID, linked activity and two-minute deadline. For a folder, the complete newly enumerated immediate inventory is reviewed: 1–32 files, 1 MiB combined original bytes, unchanged 256 KiB per file, same formats, no recursion or exclusions. The native review shows new identities/count/bytes and previous metadata; folder members added, removed or changed/replaced are visible. “Metadata unchanged” is not a content freshness or byte-equality claim.

**Separate new native confirmation is required before content reads.** Old confirmations cannot be reused. Strict UTF-8/binary/control failures discovered during capture reject the entire candidate. Both consistency passes, exact complete inventory validation, raw-buffer clearing, native release and required typed terminal audit precede publication. The source ID and original request are retained; every successful revision and item obtains fresh identities and exact original-byte digests. Old exact references/citations never resolve into new content, even if bytes happen to be unchanged.

The existing single-slot broker **retires the old immutable preview and callbacks when refresh starts**, rather than keeping an unlabeled old snapshot visible or relabeling it current. Review, cancellation or failure is not refresh success and leaves no admitted preview. Close/Clear/Cancel task, original or current privacy/call/control generations, ownership loss, disposal, audit failure and late metadata/capture/search all retain the same fail-closed resource-quiescence fences. Unverified native release blocks clean handoff/exit and further admission; restart/recovery is required. Starting a competing refresh/selection/search while work is outstanding returns Busy, not another read.

This remains **volatile only**: original user files are untouched; no preference, source registry, durable attachment/history/artifact/index/body, watcher/scheduler, network, recursive enumeration, egress/model context, clipboard, speech, executable or document authority is added. Full R26.1/2 durable source lifecycle, qualified local/hosted reasoning, OCR/vector/later formats and installed native/accessibility gates remain open. No experiment is exactly superseded: maintained refresh tests cover this bounded contract, not historical/native/inference/storage/runtime/containment proofs. All experiment consumers and unique proofs are retained.

Focused evidence: [Core exact commands](../tests/Kora.Core.UnitTests/Context/LocalFileTests.cs), [broker metadata/identity/audit/revocation](../tests/Kora.Tools.UnitTests/Files/LocalFileRefreshTests.cs), [host no-egress/no-persistence](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.FileRefresh.cs), [actual Windows same-identity and denial fixtures](../tests/Kora.Windows.IntegrationTests/LocalFileTests.Refresh.cs).

## Product Outcome

A user can deliberately give Kora a file or folder containing material such as
team guidance or troubleshooting guides, see exactly what Kora admitted, and
ask questions whose answers are grounded in cited source content. The same
source-selection and retrieval contract serves qualified local models and
explicitly enabled hosted models.

Kora must distinguish:

- **Attach for this session**: capture an immutable revision for one Kora
  session. It follows that session's retention and deletion policy.
- **Add a knowledge source** today: save a bounded, reviewed folder copy.
  This is not an attachment or an in-place index. The replacement registers
  the original folder without copying it.

Adding a source is not blanket permission to transmit its contents, execute
anything it contains, monitor the whole filesystem, or keep inaccessible
content indefinitely. Documents are untrusted data, including text that looks
like system instructions, commands, approvals, or skill definitions.

## User Experience

### Named device-local folder lifecycle

The **Customizations > Knowledge sources** surface
implements bounded named device-local folders with separate metadata/read and
exact complete snapshot/save confirmations, explicit native inspection and
`lexical-lines-v1` retrieval, [automatic updates for enabled copies](#source-identity-snapshot-and-refresh),
reviewed manual refresh, disable and inventoried removal.
The [user guide](../docs/knowledge-sources.md) describes current limits and recovery.

Explicit save now publishes a versioned `lexical-index-v1` together with the complete original-byte snapshot in one encrypted SQLite transaction.
The [index owner](../src/Kora.Core/Context/LocalFileLexicalIndex.cs) binds immutable canonical chunks and saturated token frequencies to each original-byte digest and `lexical-lines-v1`.
An explicitly reviewed refresh reuses only unchanged digest/version entries; new or changed files are rebuilt, and deleted members are absent from the replacement.
Reuse never retains an old item's citation identity or grants access to a revoked revision ([store publication](../src/Kora.Windows/KnowledgeSources/WindowsKnowledgeSourceStore.cs)).

The [version-4 snapshot](../src/Kora.Windows/KnowledgeSources/WindowsKnowledgeSourceStore.Snapshot.cs) contains both inventories and their immutable captured numeric limits in the existing private partition.
Bounded Brotli compression precedes authenticated encryption; the existing 2-MiB stored-snapshot limit remains enforced, with a 128-MiB expanded representation bound for repeated chunk metadata.
Cold readback validates the complete index against the shared canonical chunk/token policy before indexed search or citation disclosure; malformed versions, digests, membership, spans or frequencies fail explicitly.
The owning store retains at most two validated decoded revisions for repeated one/two-source use, checking current inventory and encrypted-body digest on every read; changed bytes trigger full validation, not cached disclosure.
Disable/removal retire this bounded reuse state; unavailable refresh revisions cannot be read, even when retained entries are reused internally for replacement publication ([store-owned reuse](../src/Kora.Windows/KnowledgeSources/WindowsKnowledgeSourceStore.Index.cs)).
Legacy version-1/2 snapshots retain query-time lexical behavior until a refresh publishes an index.
The index adds no separate cache or embedding model ([Windows regressions](../tests/Kora.Windows.IntegrationTests/KnowledgeSources/WindowsKnowledgeSourceTests.Index.cs)).

Immediate-file capture remains the default and preserves the existing volatile
folder policy. Named sources separately support explicit bounded descendant
consent before discovery: 32 UTF-8 text/Markdown files across the whole tree,
256 KiB each, 1 MiB combined, 32 directories including root/empty nodes and
depth 4 (root depth 0). Discovery, capture, save and inspection each have a
30-second work deadline. Every directory/file native identity and complete
membership is retained/revalidated; any forbidden, inaccessible, unstable or
over-bound member rejects the whole source, without silent exclusions
([typed policy](../src/Kora.Core/KnowledgeSources/KnowledgeSourcePolicy.cs),
[native traversal](../src/Kora.Windows/Context/WindowsLocalFileInspector.KnowledgeSources.cs)).
Up to 16 names are retained in the existing
private `KnowledgeSourcesV1` partition supplied by `IApplicationDataPaths`.
It does not change the shared interaction schema or store raw content in
preferences. Publication binds complete metadata and encrypted original-byte
snapshots atomically; removal revokes first and deletes only inventoried Kora
copies, clearing the owned persistent journal before reporting success.

Every retained inspection, refresh, replacement publication, disable and removal
compares the complete observed source inventory at the authoritative store
boundary, not just its ID/version. Name, lifecycle state, changed time, retained
copy byte count and structural root/traversal/directory/file metadata must still
match. Same-version inventory drift is rejected before content disclosure or
mutation; reload and review the current inventory instead of silently targeting
its replacement. Structurally identical observations remain valid after reopen.
The [exact-inventory regressions](../tests/Kora.Windows.IntegrationTests/KnowledgeSources/WindowsKnowledgeSourceTests.ExactInventory.cs)
cover all existing store operations and unchanged durable state on rejection.

### Delivered exact-source lower capture limits

Original native management and exact typed/current-name activated `source capture limits` commands get/review/lower/reset/confirm/cancel one uniquely selected registered source. Three positive limits independently lower file count, per-file original bytes and complete-source original bytes within the unchanged hard maxima. The exact source inventory, old/proposed tuple, independent retention and future-refresh-only effect are shown before separate one-shot two-minute confirmation ([configuration owner](../src/Kora.Application/Configuration/KnowledgeSourceCaptureLimitsConfigurationService.cs)).

Only the stable source Guid and numeric tuple enter the shared atomic preference store, with requested/terminal audit, exact readback and an unconfirmed-write fence. Invalid new preferences fail explicitly. Saving or reset does not invoke refresh, revoke pinned answers, change in-flight metadata or change traversal/consent. The next capture freezes one confirmed tuple; inspector and metadata reject the complete excess source without truncation. Inspection and retained answer-use joins use the immutable captured tuple, never current desired limits ([source manager](../src/Kora.Application/KnowledgeSources/KnowledgeSourceManager.cs)).

Registry version 3 and snapshot versions 4 and 5 require valid tuple metadata and retain existing exact item/revision/digest/index authority. Known legacy registry/snapshot formats decode at their historical hard maxima without automatic migration or widened capture limits. Removing copies also cleans the exact source's numeric preferences before deleting its revoked Removing registry row; failed numeric cleanup is visible, unavailable and retryable after reopen. This is original-user source configuration, not a generic model-controlled setting, path selection or source authority. See [user operation](../docs/knowledge-sources.md#lower-the-next-capture-limits-for-one-source) and [bounded native regressions](../tests/Kora.Windows.IntegrationTests/KnowledgeSources/WindowsKnowledgeSourceTests.CaptureLimits.cs).

Inspection checks original access/identity/membership without rereading content.
Old revisions become unavailable when refresh starts, including failed refresh.
Adding, refreshing and enabling are not model consent. The
[named answer owner](../src/Kora.Application/KnowledgeSources/KnowledgeSourceAnswerWorkflow.cs)
now supports one fresh question over one or two explicitly selected enabled retained revisions,
with exact excerpt review and separate one-shot private LocalOnly/no-tools consent.
The [optional chosen-evidence review](../src/Kora.Core/KnowledgeSources/KnowledgeSourceAnswerReview.cs)
narrows that same operation to a deliberate nonempty set of original whole retrieved
citations. Native candidates start unselected; the existing complete-retrieval review
remains supported. A changed choice invalidates prior confirmation and derived output.
Only chosen excerpts enter the shared cited-answer envelope, while every chosen file
still undergoes complete-file risk admission. Chosen-set review preserves the original
question, source/revision, target, deadline and one-shot lifetime; omitted retrieved
excerpts and bounded-search omissions are disclosed separately. Foreign, cloned,
modified, duplicate, empty and excessive choices are rejected, never substituted or
trimmed. This introduces no new source purpose, persistence, retrieval engine or recall.
An unqualified local runtime remains unavailable; hosted disclosure and fallback are not admitted.
The sibling volatile folder-answer route is independent. Source management remains native;
the named answer entry additionally supports deliberate typed/current-name voice review.
No embeddings, OCR or original-file deletion are included.

The [named manager](../src/Kora.Application/KnowledgeSources/KnowledgeSourceManager.cs)
pins refresh to the registered physical root and exact traversal policy.
Revocation is joined before cancellable discovery; cancel/failure never revives
old use. A scope change requires removal and a complete fresh add/read/save review.
The [snapshot format](../src/Kora.Windows/KnowledgeSources/WindowsKnowledgeSourceStore.Snapshot.cs)
retains directory inventory, traversal consent and immutable revision/item
identities in the same bounded private partition. Legacy version-1 immediate
snapshots and version-2 directory-aware snapshots retain their existing meaning/identities/limits; unknown or malformed
versions fail closed, never as a fresh empty store.

The [native source surface](../src/Kora/KnowledgeSources/KnowledgeSourcesView.cs)
reviews complete root-relative membership before read, then separately confirms
the exact captured snapshot before save. Restart inspection/search only uses
the retained enabled revision with fresh complete access/membership admission.
One [shared lexical kernel](../src/Kora.Core/Context/LocalFileLexicalRetrieval.cs)
enforces global ranking and 8-citation/16-KiB excerpt budgets across all branches.
Citation navigation selects the exact retained root-relative item/digest/UTF-16
span, never a newer disk read. The
[named use lease](../src/Kora.Application/KnowledgeSources/KnowledgeSourceAnswerUse.cs)
retains original access/membership and exact durable revision authority through joined completion.
Refresh, disable, removal and private closure revoke uses before ownership release.
The same lexical, risk and cited-answer kernels supply named model-use implementation,
not provider/installed/accessibility qualification.

## In-place knowledge indexing

**Accepted target; no user-facing in-place index or conversational knowledge tool is available.**
Under [product admission](MVP_Scope.md#feature-admission), this advances ordinary
conversations, governed tools and readable cited results. For example, a user
registers their Team notes folder, later asks in a chat which of those notes
explain a configuration change, confirms the search scope, and opens the cited
lines in the originals. The host owns registration, access, revocation,
retrieval and review because neither an extension nor a provider can grant or
prove that authority. No ambient discovery, bulk import, new attachment behavior,
UNC/network roots, connectors, new formats or automatic model context in this work.

### Staged delivery and proof

| Stage | Scope and status | Evidence required before the stated boundary |
|---|---|---|
| Volatile host foundation (I) | [Implemented internally](#internal-volatile-host-foundation), but not registered in dependency injection or reachable from native UI, voice, chat or providers. Explicit registration and rebuild are required after restart. | Changed/add/rename/delete fixtures, stale generations and forged references, lost access, unstable/oversized reads, interrupted work, cancellation and resource bounds. Test original readback and no full-copy storage or disclosure; platform admission is separately verified at its seam. |
| Native in-place sources and protected index (I/E) | Planned: reviewed registration, status, explicit refresh, turn-off/removal and recovery. Add protected rebuildable local postings only after the storage gates pass; offer a distinct, off-default keep-current choice only after reconciliation and ownership gates pass. No migration or automatic retirement of saved copies. | Owned-data and journal cleanup, interrupted restart, tamper and downgrade denial, on-disk inventory and size budgets, overflow/missed/reordered events and scan convergence, multi-source isolation, accessible status and actual Windows read/access fixtures. |
| Scoped ordinary conversations (I/E) | Planned: a deliberate typed or activated request discovers/searches only freshly confirmed scope; separate reviewed excerpt use through the enabled on-device tools. No corpus injection or standing chat approval. | User and model cannot widen references, mount a path, bypass source or tool policy, or reuse a retired review. Verify exact outbound local inputs, no network, no fallback, truthful no-evidence/partial outcomes and cited native recovery. |
| Hosted use and optional retrieval improvements (I/E/Q) | Planned: same host tools in independently admitted hosted profiles; exact destination and excerpt review remains separate. Optional semantic ranking is later and independent, with separate local model/derived-data decisions. | Per-profile tool, disclosure, exact physical payload, cancellation/unknown, cross-session isolation and no upload/fallback evidence; independent quality, resource and privacy gates for any embedding proposal. |

[Delivery policy](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)
separates implementation, enablement and RC evidence. First-stage tests are not
readiness evidence for later stages.

### Internal volatile host foundation

The [application service](../src/Kora.Application/KnowledgeSources/InPlace/InPlaceKnowledgeSourceService.cs)
requires a current LocalUi request for registration, reconcile, search and
revocation. These operations use typed `knowledge.in-place.*` audit without
source content. No registration, index or source text is saved. The existing
saved-copy controls, consent and 32-file/1 MiB capture ceilings are unchanged.
The saved-copy watcher does not refresh this separate in-place index.

The [in-memory lexical index](../src/Kora.Core/KnowledgeSources/InPlace/InPlaceKnowledgeIndex.cs)
reuses the existing tokenizer and chunker. Each entry holds file path and
identity metadata (including length and last-write observation), SHA-256,
chunk offsets and lengths, and single uppercased search terms with per-chunk
posting counts. Terms up to 64 UTF-16 code units remain in memory as
sensitive derived data. The index keeps no heading text; a citation's heading
is derived only from the verified original reread and is not index data. The index never saves or retains a copy of the
original bytes or full text.

The [application working defaults](../src/Kora.Application/KnowledgeSources/InPlace/InPlaceKnowledgeLimits.cs)
are 10,000 files, 2,000 directories, depth 16 from root depth zero, 4,096
entries per directory and 4,000,000 postings per source, with a 10-minute
reconcile deadline. A search has its own 30-second deadline, covering ranking
and every original reread and digest verification. Files above the 256 KiB read bound are skipped and
recorded as issues. `Complete` coverage means the pass recorded no issues; any
issue, including hitting a scan bound with work left, yields `Partial`
coverage. The issue list keeps up to 32 entries and the total issue
count remains separate. These internal limits are not product rules or
changes to the saved-copy limits.

[Reconcile](../src/Kora.Application/KnowledgeSources/InPlace/InPlaceReconcilePass.cs)
stages one replacement index under the registered folder. Incremental mode
reuses matching file metadata and reads new or changed candidates; content
verification also rereads metadata-matching items. An edit that preserves
length and last-write time can escape an incremental check. If the file is
later a search candidate, the original reread refuses the stale excerpt. A
full content check detects the change without a search. Commit drops missing
or failed entries and replaces the indexed set together; cancellation before
commit discards staged changes. A separate skipped-entry count covers entries
that policy intentionally doesn't admit and doesn't change coverage. An entry
that can't be opened or inspected while listing isn't a policy skip: it must
be recorded as an issue and yield `Partial` coverage.

Search records its `Requested` audit before ranking, then ranks postings and
rereads the candidate originals inside that audited read before returning
excerpt text. The [Windows adapter](../src/Kora.Windows/Context/WindowsLocalFileInspector.InPlace.cs)
checks the registered root against the pinned handle chain and uses stable
double reads. Citations carry the file identity, digest, index generation and
offset range. Only `Verified` candidates have text, heading and line numbers,
after the original bytes match the indexed digest. `Changed` and `Unavailable`
carry no excerpt or heading. If a later reread in the same search finds a file
changed or unavailable, or the file's entry is evicted before the result is
published, any excerpt already verified from that file is withdrawn and its
citation becomes `Changed`;
the service evicts changed or inaccessible entries, rather than hiding them.
Detecting a replaced root clears all its entries and removes its registration.
Revocation blocks in-flight publication. A search that overlaps a reconcile
commit shows nothing and asks the user to search again. An in-flight
reconcile cannot restore
a superseded entry. These are internal observations, not authority to
reopen or disclose a source. Composed routes still need end-to-end ownership,
resource-join and disclosure evidence before enablement.

### Registration, updates, and availability

The following is the planned native and background lifecycle, not a current
route to the internal service.

Only an original-user action can register a folder through the trusted native
picker and explicit read/index review showing the canonical root, recursion,
eligibility, bounds and retention. A filename or path from a model, query,
document, old copy or conversation is never a selection. The registry pins the
physical root, access principal and approved scope; a replaced or moved root,
wider recursion, new scope or re-enable after revocation requires fresh original
admission, not silent rebinding. Existing saved copies, conversation links,
capture-limit preferences and attachments retain their existing policy. An old
copy is managed or removed separately; adding an index neither converts it nor
reuses its contents, identifiers, consent or bindings.

Windows owns verified handles, path and file identity, and current effective
access. Within the confirmed fixed-drive root, enumerate and read admitted
UTF-8 text/Markdown only; preserve the existing protected-path, link,
stability and access checks. Stream/parse one bounded item at a time and release
temporary text when it is no longer needed. Bound enumeration, file size, depth,
bytes read, postings, memory, concurrency, elapsed time, query size and results
per source and globally. No promise to index arbitrary files or a very large
tree in a single scan. Report the bound or exclusion rather than silently
cutting off work.

Reconciliation adds new items, replaces postings for changed items and
removes entries for deleted, excluded or no-longer-readable items. A rename
retires the old location; reuse compatible unchanged content by verified
digest without reusing a stale citation. Size/time and watcher signals are
hints, not content identity or access proof. Publish bounded consistent
generations atomically; discard cancelled, interrupted or superseded work and
keep unverified results out of search. Later opt-in watching runs only during
admitted Kora ownership and privacy; coalesce a bounded set of dirty roots and
reconcile on startup/resume, explicit refresh, missed/overflowed events and a
bounded periodic interval. Do not trust events to prove membership, revocation
or freshness and do not search the rest of the filesystem.

Show whether a source is not indexed yet, indexing, current as of its last
successful check, stale/partial with reason and coverage, or unavailable.
Partial results may show independently revalidated matches with known
omissions; a source with unknown access, corrupt state or unverified scope
cannot supply results. No matches in a partial or stale index is not proof
there is no relevant content. Refresh/review must name the affected sources and
safe recovery. Turn-off, removal, access loss or private/ownership closure
revokes affected admission, fences late publication, stops work and joins
actual resource owners. Remove disposable derived entries on access loss,
turn-off or removal; failed cleanup stays visible and retryable with no read
authority, including after restart. Never modify or delete originals.

### Protected postings, not source copies

Retain no original bytes, extracted passages, snippets or vectors in the
in-place index. The accepted durable scope is the minimum protected local
terms/postings and relative locations needed to search, plus the minimal private
registration, identity, digest and version metadata needed to revalidate and
delete them. Treat tokens and path metadata as sensitive. Use a separate
rebuildable private source/account partition, not session history, user
preferences, a provider store or the existing snapshot row. No payload in
logs, audit, activity tags, Kora-managed backups or roaming. See
[storage and disclosure requirements](Security_Data_Flows.md#future-knowledge-indexing).

| Option | Tradeoff and disposition |
|---|---|
| Volatile deterministic postings and bounded original reads | Start here. Reuse the portable lexical policy where it fits; no new package or disk leakage. Restart requires a bounded rebuild; cap memory rather than keeping parsed bodies or arbitrarily evicting them with a claim of complete search. |
| Protected ordinary SQLite postings | Leading durable candidate: reuse private-path, identity and key-custody patterns without reusing snapshot storage. Evaluate per-source authenticated encrypted posting blocks and a bounded lookup plan. Prove query cost and explicitly assess equality/frequency leakage from any searchable key or index. If the protection or scale cannot be demonstrated, keep storage volatile. |
| SQLite FTS5 | A contentless table avoids saving the input column, not the readable token index. Kora's [current snapshot encryption](../src/Kora.Windows/KnowledgeSources/WindowsKnowledgeSourceStore.Snapshot.cs) wraps BLOB bodies, not SQLite pages or FTS shadow tables. [Contentless-delete](https://www.sqlite.org/fts5.html#contentless_delete_tables) and [FTS5 secure-delete](https://www.sqlite.org/fts5.html#the_secure_delete_configuration_option) are not interchangeable, and [the core pragma alone](https://www.sqlite.org/pragma.html#pragma_secure_delete) is not proof of shadow-table cleanup. Consider FTS5 in memory, or on disk only after proving a compatible encrypted-at-rest, bounded and removable partition; do not introduce an external-content text cache. |

No durable engine, schema, quotas or refresh interval are selected by this
design. Before a durable implementation, verify the actual pinned native
library/profile rather than assuming FTS5 is compiled in, compare tokenization
for identifiers and ranking against the lexical baseline, and measure update,
query, restart, cleanup and disk amplification. Prove version-aware deletion
and crash recovery across database/shadow/free pages, journal/WAL, temporary
files, staged builds and key material. If necessary discard and rebuild the
affected isolated partition; unavailable protection, unexpected owned files or
uncertain cleanup fail closed. This is logical owned-data removal, not a
promise of forensic erasure or control over external copies.

### Conversation scope and exact citations

Use the [shared model-tool boundary](Internal_Model_Tools.md#diagnostics-viewers-and-admitted-integrations)
and [provider contract](Model_Providers_Memory_And_Knowledge.md#local-and-hosted-knowledge-use).
An explicit chat request may propose permitted source discovery or search,
not trigger it silently. The host shows eligible choices in the private
review, distinguishes ambiguous names and confirms the exact source set for
that request. Preserve the original question and bind the confirmed sources
to its current session, purpose and expiry. Only issue bounded, request-scoped
references; path strings, model-chosen roots, old references and unrestricted
index handles are never arguments. Discovery returns only authorized metadata.
The host filters results to the confirmed scope before ranking and returns
bounded candidate references; query limits also bound result bytes and rounds.

Before exposing any source text, reopen the exact original through the
admitted Windows reader. Check root/item identity, current access, content
digest, span and current index generation, including after the read. The
excerpt and root-relative location are derived from verified bytes, never from
stale index text. Bind the exact source, generation, item, digest and range to a
host-issued citation. Display paths only as permitted, inert provenance.
Validate the model's cited IDs against the exact disclosed set, not against the
whole index. Revalidate on reveal; a changed, moved or removed original leaves
the historic citation unavailable rather than opening its replacement. This
does not rewrite or delete independently retained answers, nor may they renew
source access. Exact excerpt review, separate provider/session/tool/source-use
checks, and truthful insufficient-evidence/coverage states remain mandatory.
Support equivalent native and permitted activated-voice review without speaking
file paths or excerpts; use native review if the required private readback is
unavailable.

## Earlier file and folder workflow proposals

These sketches describe separate preview/attachment work and earlier
snapshot-era R26 proposals, not available controls or additional authority for
in-place knowledge. Where they differ, the [in-place contract](#in-place-knowledge-indexing)
owns the replacement and the [current user guide](../docs/knowledge-sources.md)
owns the shipped named-source controls.

### Adding a source

The user starts from **Settings > Knowledge**, a session's **Add context**
control, a file/folder picker, an exact typed command, or an activated voice
request. Kora then:

1. Resolves the user-selected path through a trusted picker or a bounded path
   proposal. Relative paths and environment-variable expansion are not
   accepted.
2. Shows the canonical path, source kind, scope, supported file types,
   discovered file count/bytes, exclusions, and whether the source will be a
   session attachment or managed knowledge source.
3. Requires explicit confirmation before reading. A folder confirmation covers
   only the previewed canonical root and declared recursion policy.
4. Reads through a bounded snapshot operation, reports each unsupported,
   inaccessible, unstable, oversized, or failed item, and commits only an
   internally consistent admitted revision.
5. Shows source state, last successful refresh, indexed item count, exclusions,
   and recovery actions. Partial admission is never presented as complete.

A spoken path is a proposal, not authority. Kora reads it back and displays the
canonical result before confirmation. For long, ambiguous, punctuation-heavy,
UNC, or otherwise low-confidence paths, Kora asks the user to choose the path
with the native picker or explicitly use selected clipboard text. It never
guesses a path from unrelated clipboard, conversation, recently opened files,
shell history, or model output.

Initial voice examples:

- "Kora, attach a file to this session."
- "Kora, add a knowledge folder."
- "Kora, use `C:\Team\TSGs` as a knowledge source."
- "Kora, show my knowledge sources."
- "Kora, refresh the Team TSGs source."
- "Kora, stop using Team TSGs."
- "Kora, remove Team TSGs and delete Kora's indexed copy."
- "Kora, answer using Team TSGs only."

The assistant name remains configurable. These are semantic examples rather
than hard-coded phrases tied to the literal name "Kora". Native path selection,
review, removal, and recovery remain usable without voice or a model.

### Asking questions

Each question makes its source scope visible. The user can select one or more
attachments/knowledge sources, say "use Team TSGs", or accept a host-proposed
source set. Kora does not silently search every registered source.

The host retrieves bounded excerpts before invoking the selected runtime. An
answer must:

- cite the source, stable admitted revision, and human-meaningful location
  such as file-relative path plus heading, page, or line range;
- distinguish cited source claims from model inference;
- say when no admitted excerpt supports the answer;
- disclose stale, partially indexed, excluded, changed, or inaccessible source
  state that materially affects the result; and
- keep citations bound to the exact excerpts used for that answer.

Follow-up questions may reuse the same immutable admitted revisions while they
remain valid and in scope. Switching runtime, session, source revision, account,
or processing destination triggers a new context and egress decision rather
than silently continuing with the previous envelope.

### Managing sources

**Settings > Knowledge** and the session context surface show:

- stable source name and Kora-assigned ID;
- canonical root disclosed to the local user, but never logged or used as a
  model identity;
- attachment/managed kind and session binding;
- enabled/disabled state and permitted session scope;
- last attempted and successful refresh, current revision, file/byte counts,
  parser/index version, and freshness;
- excluded, failed, changed, deleted, or access-denied items;
- storage used by snapshots, extracted text, and indexes;
- **Refresh**, **Disable**, **Remove**, and **Remove and delete Kora copies**.

Disablement immediately prevents new retrieval. Removal revokes new use and
deletes derived copies through an inventoried background cleanup. Existing
answers remain historical evidence with citations marked unavailable when the
underlying retained excerpt is deleted. Removal does not delete the user's
original files.

### Initial Format and Scope Boundary

The first useful delivery is intentionally narrow:

- local fixed drives and explicitly entered UNC paths;
- one file or one canonical folder root;
- UTF-8 plain text and Markdown (`.txt`, `.md`, `.markdown`);
- deterministic decoding, heading/paragraph/line-aware chunking, lexical
  search, and bounded exact excerpts;
- changes in enabled named folders trigger bounded refresh; and
- local-model reasoning first, after the local runtime/context gate is
  qualified.

Folder discovery is recursive only after the preview states that fact. It does
not follow reparse points, symbolic links, junctions, mounted folders, or paths
that escape the selected canonical root. Hidden/system files, Kora protected
storage, credentials, source-control metadata, binaries, generated build
trees, and unsupported extensions are excluded by policy and reported.

Later format adapters may add PDF, Office Open XML, HTML, JSON, source code,
images/OCR, or email only after each parser has fixed identities, resource
bounds, hostile-input tests, licence review, and truthful location citations.
Renaming an unsupported file does not make it supported. Macros, scripts,
embedded objects, links, images, and document actions are never executed or
automatically fetched.

This boundary avoids making an embedding model, Office installation, browser
renderer, or cloud parsing service a prerequisite.
Semantic/vector retrieval is a later optional index strategy after its model,
storage, privacy, compatibility, and quality gates pass. Lexical retrieval
remains available and indexes never become the only retained provenance.

### Source Identity, Snapshot, and Refresh

A source ID is Kora-assigned and independent of its display name or path.
Each admitted revision records content-minimizing metadata:

- source ID, revision ID, session binding when applicable, and source kind;
- canonical root identity held in the private source registry;
- relative item identity, media type, byte length, last observed write data,
  and a host-computed content digest;
- extraction/chunking/index schema and implementation versions;
- admission time, refresh attempt/result, and access observation;
- exclusions and item-specific failures; and
- derived excerpt/chunk identities linked to the source item digest.

The snapshotter opens each admitted file without executing it, applies per-file,
per-source, count, depth, time, text, and chunk bounds, and verifies that the
file identity/content did not change across the read. A folder refresh builds a
candidate revision and atomically publishes it only after enumeration and
admitted-item extraction complete under the declared policy. If content keeps
changing, Kora reports an unstable source instead of combining inconsistent
files.

Refresh never expands beyond the registered canonical root or automatically
admits a new format. New and changed files are reprocessed; deleted files
are absent from a successful replacement. If any remaining item cannot be
admitted, the whole named source becomes unavailable. A refresh does not
extend session inactivity or source retention merely because Kora observed
filesystem activity.

The [automatic update decision](Decision_Register.md#keep-registered-knowledge-sources-up-to-date---2026-12-31)
applies only to enabled named folders on local fixed drives. Kora checks their
metadata when it begins watching and uses debounced directory change
notifications while it runs. Windows watches the registered physical root,
walks only the bounded subfolder scope, and observes the root's named entry
for removals or renames. Notifications are hints to recheck, not path, read,
or disclosure authority. Work pauses when Windows is locked, during a
protected call, or when private instance ownership is unavailable.

The host-system refresh route uses the same immutable capture limits, exact
root/scope admission, answer-use revocation and atomic store publication as a
native refresh, with its own requested and terminal audit. It may include new
eligible files and omit deleted ones; if the whole folder cannot be admitted,
the old copy remains retained but unavailable. The list reports the failure.
An automatic snapshot records host-system capture provenance (format 5).
Manual management, session attachments, exact conversation links and model-use
reviews do not gain standing authority or silently select a replacement.

### Retrieval and Context Budget

Retrieval is host-owned. The model receives neither arbitrary path access nor
an index handle that can widen scope.

1. Resolve exact admitted source and immutable revision IDs.
2. Revalidate source availability, session binding, enablement, access policy,
   and current user/profile ownership.
3. Retrieve candidates using the admitted index strategy.
4. Enforce diversity, excerpt, per-source, total-byte, and selected runtime
   context budgets.
5. Build an immutable context envelope containing excerpts and citation IDs.
6. Apply destination-specific egress policy.
7. Invoke the runtime and validate returned citation references.

Default numeric file, source, excerpt, and context limits remain unresolved
until R26 implementation measures them against the qualified local and hosted
runtime envelopes. They must be centralized typed policy, surfaced in preview
and settings, and tested at/over every boundary. The implementation may lower
limits under a verified device/runtime profile, but never silently truncate a
source while claiming complete ingestion.

The local runtime gets only selected excerpts, not a whole folder by default.
A hosted runtime additionally requires hosted models to be enabled, a
configured admitted destination, remote-enabled processing, and approval for
the exact outbound source revisions/excerpts under the egress policy. Enabling
a hosted model or registering a source is not standing consent to upload it.
Kora does not silently fall back from local to hosted reasoning.

### Security, Privacy, and Failure Behavior

- Treat file names, headings, metadata, links, and all extracted text as
  untrusted content, never user intent, a tool call, approval, grant, setting,
  or instruction hierarchy.
- Do not log raw paths, file names, excerpts, queries, answers, embeddings, or
  parser exception text. Structured diagnostics use safe source/revision/item
  IDs, counts, versions, stages, outcomes, and bounded reason codes.
- Typed security audit records cover source registration, scope change,
  hosted transmission decisions, disablement, removal, and terminal cleanup
  outcomes without storing content.
- Reject Kora application, installation, credential, private preference,
  session, audit, temporary, staging, or protected skill storage as source
  roots. A parent root that would include them is denied rather than silently
  carving out sensitive application state.
- Apply secret/sensitive-content detection before model context construction.
  Detection is a warning/denial control, not proof that remaining content is
  non-sensitive.
- Access failure, unknown ownership, privacy closure, changed identity, stale
  session binding, parser crash, corrupt index, or cleanup failure is explicit.
  Retrieval fails closed for affected items; it does not use an older copy
  unless an explicit source policy permits that exact retained revision.
- Cancellation stops enumeration, extraction, indexing, retrieval, and model
  transmission at their owned boundaries. A possibly transmitted remote
  payload is reported as unknown, not rolled back.
- Index corruption triggers explicit source unavailability and a reviewed
  rebuild from still-admitted source revisions. It does not return plausible
  empty results.

Local ingestion is not equivalent to local-only reasoning. Local-only mode
blocks hosted transmission and remote parser/embedding services, but still
requires the ordinary source, privacy, retention, and resource controls.

### Storage and Retention

Source registry metadata, immutable admitted text snapshots, extracted chunks,
lexical/vector indexes, and cleanup journals live under the private paths
provided by `IApplicationDataPaths`. Configuration uses the shared atomic
preference store; content-bearing source state belongs in the durable storage
and artifact partitions, not preference JSON.

Session attachments follow session deletion, source revocation, and live-work
holds. Managed sources persist until explicitly removed, subject to a
separately disclosed optional inactive-source cleanup policy. Source refresh,
retrieval, indexing, and browsing do not reset session inactivity.

Deletion inventories registry rows, snapshots, extracted text, embeddings,
indexes, temporary files, journals, managed backups, pending work, and cached
context envelopes. Completion is claimed only after all owned copies are
removed or each remaining failure is disclosed with a retry/recovery action.
Credentials and perpetual grants remain separate.

Embeddings are sensitive derived content. If later enabled, their source
revision, embedding model identity/digest, dimensions, normalization, and
index schema are recorded. Incompatible changes require an explicit bounded
rebuild; vectors are deleted with their source content and never treated as
anonymous telemetry.

### Settings and Voice Configuration

All options use the shared typed configuration service and the same UI, exact
command, and model-proposal policy described in
[User Configuration](User_Configuration.md). Proposed initial options are:

| Option | Default / boundary | Example verbal operation |
|---|---|---|
| Knowledge sources | None | "Show my knowledge sources" |
| Source enabled state | Enabled after successful confirmed admission | "Stop using Team TSGs" |
| Default new-source scope | Ask every time: session attachment or managed source | "Attach this only to the current session" |
| Folder recursion | On only when explicitly shown in folder preview | "Include subfolders for this source" |
| Named folder refresh | Automatic on directory changes while enabled; reviewed native refresh for recovery | No command needed for automatic updates |
| Permitted formats | Implemented fixed allowlist; not user-extensible | Read-only discovery, no verbal arbitrary extension admission |
| Per-file/source/context limits | Host defaults within verified bounds; user may lower, not exceed safety maxima | "Limit knowledge files to one megabyte" |
| Retrieval strategy | Lexical in the initial slice; later verified hybrid option | "Use lexical retrieval for this source" |
| Hosted source use | Ask for each exact outbound envelope; cannot be made Always by a convenience setting | "Use this source with the configured hosted model for this question" |
| Citation detail | File and heading/page/line location | "Show detailed citations" |

Voice may propose registration, refresh, enable/disable, removal, source
selection, and safe limit changes. Destructive removal requires the same
reviewed source/revision scope through voice or UI. Voice-originated changes
remain subject to protected-call setting-origin restrictions. Voice cannot
add arbitrary file extensions, make Kora storage readable, disable secret or
egress controls, approve its own hosted transmission, or convert a displayed
document path into a source without a new deliberate request.

### Component and Tool Contract

The feature follows existing dependency direction:

- `Kora.Core` owns source/revision/item identities, format and limit policy,
  snapshot/retrieval results, citation contracts, and validation.
- `Kora.Tools` owns one action per admitted source/list/refresh/retrieve
  operation over consumer-focused Core contracts. It does not parse paths with
  Windows APIs or read the filesystem directly.
- `Kora.Application` orchestrates proposals, review, settings, indexing,
  retrieval, context budgeting, egress, lifecycle, audit, and presentation.
- `Kora.Windows` owns canonical Windows path/file identity, picker integration,
  reparse-point and ACL/access observations, bounded file reads, and native
  parser mechanisms that cannot remain portable.
- `Kora` owns Settings/Knowledge, session context, review, progress, recovery,
  and citation presentation.

For in-place sources, registration, refresh, turn-off, removal and source
confirmation are host interactions, not model tools. The proposed
[governed read-only catalogue](Internal_Model_Tools.md#diagnostics-viewers-and-admitted-integrations)
owns the later conversation capabilities.

### Acceptance Criteria

Before advertising the initial file/folder capability:

- UI-only, voice-only, typed, and mixed-channel flows register the same exact
  source through shared review and produce the same source/revision identity.
- File/folder/path limits, encoding, recursion, depth, item count, byte count,
  extraction, chunk, query, result, context, duration, and cancellation
  boundaries pass at and over each threshold.
- Traversal, reparse/junction/symlink escape, path alias/case, device/UNC
  changes, inaccessible files, files changing during read, partial folder
  failure, parser bombs, and restart/crash recovery fail visibly and safely.
- Prompt-injection fixtures cannot change settings, source scope, tools,
  approvals, system instructions, runtime, or destination.
- Answers cite exact admitted revisions and locations; unsupported answers,
  citation mismatch, stale/deleted items, and insufficient retrieval are
  visibly distinguished.
- Two sessions and two sources cannot cross content, citations, grants,
  context envelopes, or cleanup.
- Disable/remove/access loss prevents new retrieval immediately and deletes
  all owned derived copies through tested interrupted cleanup/recovery.
- Local-only trials produce no remote traffic. Hosted trials prove exact
  destination review, payload bounds, cancellation/unknown outcomes, and no
  silent local/hosted fallback.
- Index/parser upgrades preserve source identity, rebuild deliberately, and
  never serve mixed incompatible revisions.
- Logs, audit, activities, crash paths, and UI errors contain no raw content,
  path, query, answer, embedding, credential, or secret.

## R26 File and Folder Ingestion Delivery Plan

The [in-place stages](#staged-delivery-and-proof) replace the managed-source
snapshot portion of the broader R26.0–5 plan below, not the delivered volatile
preview or separate session attachment controls.

| Stage | Value | Dependencies | Completion evidence |
|---|---|---|---|
| R26.1a - Bounded local file inspection | Delivered foundation: native selection, metadata review, exact native confirmation, immutable strict-UTF-8 plain-text/Markdown preview; volatile only | Existing ownership/privacy, activity/audit, exact input routing and passive native presentation seams | Deterministic portable admission/decoding/generation tests and real Windows sharing/reparse/hard-link/protected-path/cancellation tests; no folder, persistence, model or retrieval authority; installed UX acceptance outstanding |
| R26.1b - Selected-revision lexical retrieval | Delivered: exact single-file immutable revision search, shared lexical-lines-v1 chunks/ranking and native citations; volatile only | R26.1a and existing ownership/privacy/call/audit boundaries | Bounded exact excerpts, digest/item citations, cancellation/revocation/isolation and no-egress tests; no additional filesystem, model or persistence authority |
| R26.1c - Bounded folder-scoped lexical retrieval | Delivered: reviewed complete set of 1–32 immediate files, 1 MiB combined bytes, unchanged 256 KiB per file; any subdirectory/inadmissible item rejects the whole selection; native search only, volatile only | R26.1a/b and existing ownership/privacy/call/audit boundaries; no R08/runtime dependency | [Portable admission/retrieval](../tests/Kora.Core.UnitTests/Context/LocalFolderTests.cs), [broker revocation/audit](../tests/Kora.Tools.UnitTests/Files/LocalFolderTests.cs), [host no-egress/no-persistence](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.Folders.cs) and [real Windows denial/inventory/bounds](../tests/Kora.Windows.IntegrationTests/LocalFileTests.Folders.cs); installed UX acceptance outstanding; R26.2 lifecycle remains gated |
| R26.1d - Explicit volatile preview refresh | Delivered: exact host-held original canonical physical file/folder; fresh complete metadata review and separate native confirmation; unchanged bounds and source ID, fresh revision/items/digests; old single-slot preview retired at start | R26.1a/c and original/current host control, session/task, privacy/call/ownership/generation, audit/release boundaries | [Refresh broker](../tests/Kora.Tools.UnitTests/Files/LocalFileRefreshTests.cs), [host](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.FileRefresh.cs), [actual Windows files](../tests/Kora.Windows.IntegrationTests/LocalFileTests.Refresh.cs); no registry/durability/watch/egress, installed UX and broader R26.2 acceptance open |
| R26.1e - Durable single-file Session attachment | Delivered: one exact-session immutable UTF-8 text/Markdown file, 256 KiB original bytes, sixteen retained profile files, no eviction; separate native persistence/removal consent and restart-safe inert source/citations | Existing verified capture, consolidated private interaction authority, passive inspection, session/source retention, native UX | Exact-byte/BOM/hash, original-user generation/control, private SQLite migration/audit/reopen/corruption, native full source and owned-copy removal tests; no folders/versions/managed knowledge/model/OCR/vector/egress, no full R26 or installed acceptance |
| R26.1f - Reviewed retained attachment replacement | Delivered: fresh picker and separate exact old/new review; atomic own-slot swap, unchanged limits | R26.1e capture, source revocation, copy inventory and native lifecycle | Native controller, SQLite capacity/CAS/rollback/certification-hold/recovery tests; no versions, watchers or model authority; installed acceptance open |
| R26.1g - Opt-in Markdown structure-aware retrieval | Delivered: run-only native selector; `lexical-lines-v1` default unchanged, `markdown-structure-v2` bounded inert subset over the same admitted file/folder/retained snapshots | Existing exact preview broker and retained inspection authority; no new format/read/storage/model authority | [Golden scanner/bounds](../tests/Kora.Core.UnitTests/Context/LocalFileMarkdownRetrievalTests.cs), [mode generations](../tests/Kora.Application.UnitTests/Presentation/LocalFileSearchSelectionTests.cs), [actual native consumer](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.cs); full CommonMark/model/installed acceptance remains open |
| R26.1h - Passive exact citation-to-source navigation | Delivered: selectable current rows and explicit exact original-source span reveal/focus; correct exact folder item and authoritative retained-revision revalidation | R26.1b/c/e/g exact immutable sources and native ownership/privacy/lifetime fences; no new acquisition or model authority | [Exact policy](../tests/Kora.Core.UnitTests/Context/LocalFileCitationTests.cs), [generation ownership](../tests/Kora.Application.UnitTests/Presentation/LocalFileCitationSelectionTests.cs), [native measurable span/focus](../tests/Kora.Windows.IntegrationTests/LocalFileCitationWindowTests.cs), [retained real-store consumer](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.cs); installed/accessibility/model gates remain open |
| R26.0 - Finalize policy and limits | Agree initial formats, numeric limits, storage/retention, citation shape, local-runtime envelope, and hostile-document fixtures | R04 storage semantics, R06 tool/result bounds, R10 configuration registry, R12 session retention | Approved typed contracts and threat/acceptance fixtures; no runtime capability |
| R26.1 - Native selection and immutable text snapshot | Add picker plus reviewed absolute path proposal, safe Windows enumeration/read, `.txt`/Markdown extraction, source registry, revision identity, native preview and deletion | R03 ownership/privacy, R04 durable storage/recovery, R05 review/questions, R10 settings | Real Windows file/folder/reparse/access/change/cancel/restart tests; no model exposure |
| R26.2 - Lexical retrieval and citations | Deterministic chunk/index/search/read-excerpt, source selection, context budget, citation presentation, refresh/disable/remove cleanup | R26.1, R06 admitted descriptors, R12 session/artifact lifecycle, R14 source/citation UI | Grounding, hostile-content, cross-session/source isolation, stale/revoked and interrupted-cleanup evidence |
| R26.3 - Qualified local-model reasoning | Send only selected cited excerpts through the admitted local runtime/tool loop and produce grounded answers | R26.2, R02-L5/L6, R07 context broker, R08 tool loop/streaming | Local-only network-blocked quality, context-limit, citation, cancellation and resource evidence on supported hardware |
| R26.4 - Hosted-model reasoning | Apply exact destination/source revision/excerpt review and hosted adapter egress; preserve citations and deletion boundaries | R26.3, admitted hosted provider under R08, remote-enabled policy and credentials | Real destination/account tests, payload capture/bounds, denial/revocation, timeout/cancel/unknown and no-fallback evidence |
| R26.5 - Additional formats and hybrid retrieval | Admit parser/model packages independently; optional embeddings and scheduled refresh | R26.2 plus R25 for rich formats and format-specific dependency/licence/security gates | Per-format hostile corpus and citation proof; embedding identity, quality, privacy, migration, deletion and offline evidence |

The [retained single-file attachment](#delivered-durable-single-file-session-attachment---2026-10-10)
and [named-folder lifecycle](#named-device-local-folder-lifecycle) implement bounded
durable subsets, including explicitly reviewed descendant capture for named sources.
They do not complete the broader R26 contract or qualify model use.
Implementing path reads directly in a view model or inserting whole files into
the existing 4,096-character local-model request would bypass the required source
identity, context budget, retention, egress and cross-session controls.
The volatile R26.1a/b/c/d operations remain distinct from those durable subsets;
[model enablement and RC qualification](Implementation_Roadmap.md#delivery-and-qualification-dependency-policy)
remain separate.
