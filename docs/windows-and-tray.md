# Windows, tray, and appearance

Use the tray to show Kora, open Sessions or Settings, recover voice access, or
exit. Closing a window usually leaves the app running.

**Start here:** [tray controls](#tray-icon), [show and choose conversations](sessions-window.md#expand-and-collapse-the-interaction-window),
[unsent messages](sessions-window.md#exact-session-conversation-and-composer),
[find a saved message](sessions-window.md#find-a-message-across-conversations),
[work needing attention](#all-work--attention-overview), or
[file previews](#native-local-file-inspection).

The expanded conversation and compact conversation share the selected
session's unsent text. Selecting a conversation does not read it, submit text
or approve work. **AI answers are unavailable in this build**; submitting an
accepted session message records your words and Kora's reported outcome,
not a fabricated model reply.

**Product realignment:** conversation input is moving from saved-draft document management to per-conversation in-memory unsent text. The saved-draft catalogue/comparison and engineering-heavy normal workspace controls below describe current implementations approved for retirement or simplification, not the target workflow.
Existing saved content remains governed by retention and private recovery. See the [approved scope](../Design/MVP_Scope.md#approved-retirement-and-simplification).

### Review an unsent message before sending

In Session management or the Chat window, choose **Review unsent message once**.
Inspect the complete unchanged message, conversation, local-only scope, original channel and expiry, then choose **Confirm and submit reviewed message once** or **Cancel review; keep unsent message**.
Review and cancellation do not save or submit the input; ordinary direct Send remains available ([interaction contract](../Design/Interaction_And_Sessions.md#conversation-input-realignment)).

Switching conversations preserves their independent unsent text but retires the review. Editing input, replacing a review, expiry or privacy/ownership loss requires a fresh review; returning to the same conversation does not restore approval.
You can cancel while review preparation is waiting. After confirmation, inspect the reported original HOST outcome or actual retained answer; unavailability is not an answer, and uncertainty is not permission to retry automatically.
No disk autosave or new retention is introduced ([source and review owner](../src/Kora/SessionsViewModel.ComposerRequest.cs)).

## Native app provider field review

**Settings > Providers** retains the complete app tuple workflow and adds individual exact model/reasoning/context review. Inspect current catalogue, select the service, review one field, inspect the whole resulting tuple/account/revision/provenance, then confirm or cancel separately. Individual edits retain the app default, other service tuples and session overrides.

Reasoning/context pickers use the saved model. Model review retains both dependent IDs only if supported; missing, stale or incompatible complete bases require the existing full draft/save. No defaults or individual resets are invented. Current production catalogues have no models; these field controls are unavailable. [Settings and recovery](settings.md#app-default-service-and-desired-profiles) describe the exact boundaries.

## Customizations

Open **Tray > Kora Customizations** for a shared Skills / Instructions / Agents /
MCP servers / Prompts window with **Built-in**, **Kora**, and **User** source
groups. Built-ins are read-only; writable sources support reviewed native
editing, skill component changes, recoverable saves and local-model proposals.
Every artifact can be persistently disabled in Kora without deleting its files.
See [Customizations](customizations.md) for exact commands and the separate
source-write, model-disclosure and runtime-use boundaries.

## View the contents of an item under review

Reviews for shared and owned skills, built-in skills, agent runs, owned
instruction use and prompt previews include a **View contents** link. It opens
the exact files that review captured beside the conversation in the expanded
window: a file tree (folders first) for multi-file items such as skill packages
and agents with resolved instructions, and a read-only viewer showing each
file's path and SHA-256. Declared files that were not read yet, such as skill
references awaiting consent, are listed as not included rather than hidden.
You can also type or say `show contents`. It opens the most recent review
that is still current. Viewing contents is optional and never approves,
enables or runs anything; each review keeps its own confirmation, and closing
or retiring the review retires its contents view.

## Owned instructions and prompts

Open **Customizations** and choose **Instructions** or **Prompts**. Kora's own items
are in the **Kora** group; select one to edit it, or type a name and choose **Add**.
**Save** shows the complete change before writing. **▾ > Save as copy** saves a new
item, and the **⋯** menu has Rename, Restore previous version, Compare with saved,
Check for problems, Update from saved file and Delete. Each item's switch decides
whether Kora uses it. Closing with unsaved changes asks whether to save or discard
them. See [Instructions and prompts](instruction-editor.md).
## Sessions and conversations

Choosing, reading, searching and sending in conversations, including reviews,
Details, holds and stopping work, is described in
[Sessions and conversations](sessions-window.md).

## All work / attention overview

Open **All work / attention overview**, then explicitly Refresh.
Browse by saved session name or exact ID, stored **All / Active / Done**, ordinary task state or **Observed needs answer**.
Opening grants nothing; unavailable observations remain explicit rather than an empty success.
Authority/queue/count ranges and retained task/request-ID query machinery are retired ([overview](../src/Kora/AllWorkViewModel.cs)).

Each read consumes a bounded session page, preserving complete-record byte limits, omissions and continuation.
Order affects only the loaded page; Find searches only selected displayed metadata.
Neither grants navigation or execution authority.
Select an observed exact row before explicit navigation; source/private changes retire selection and late callbacks ([overview service](../src/Kora.Application/Hosting/SessionWorkspaceService.WorkOverview.cs), [Find](../src/Kora/AllWorkViewModel.Find.cs)).

With focus in the details pane, say "**Kora, find text** _literal_", "**Kora, find next match**", "**Kora, find previous match**" or "**Kora, clear find**". Use your configured assistant name ([voice binding](../src/Kora/AllWorkView.Find.cs)).
The readback describes the operation, never the query or matches; results remain on screen ([readback policy](../src/Kora.Application/ViewModels/MainViewModel.LiteralFindVoice.cs)).

With one visible All work view focused in the active window, say "**Kora, search all work metadata**", "**Kora, next all work metadata search**", "**Kora, cancel all work metadata search**" or "**Kora, clear all work metadata search**". Use your configured assistant name. Search and Next use the visible query and filters, just like the native buttons ([grammar](../src/Kora.Core/Commands/SessionMetadataSearchVoiceCommand.cs), [native binding](../src/Kora/AllWorkView.MetadataSearchVoice.cs)).

The spoken readback describes the operation and its selection-clearing effect, never query text, names or result content. Search and Next clear the current row selection; Clear clears the query, page and selection without reading. Cancel requests cancellation of the current read, not rollback or proof that it has finished. Nothing opens a conversation. A completed page's group count is spoken only while the result source remains current; result content stays on screen ([voice route](../src/Kora.Application/ViewModels/MainViewModel.SessionMetadataSearchVoice.cs), [read lifecycle](../src/Kora/AllWorkViewModel.cs)).

No focused current view, multiple focused targets, changed query/filter/source or lost focus refuses or retires the voice operation. Speech output/privacy must permit the readback; protected calls refuse. Native clicks are unchanged and remain available ([admission](../src/Kora.Application/ViewModels/MainViewModel.SessionMetadataSearchVoice.cs)).

## Search the session list

Choose **Browse**, **NameSubstring**, **ExactName** or **ExactId**, then explicitly Search.
Names remain labels, never action authority.
Name availability and stored lifecycle remain useful filters; generation, name-revision and Unicode-name-length bounds are no longer browsing controls ([query policy](../src/Kora.Core/Storage/SessionListSearch.cs), [native controls](../src/Kora/SessionsWindow.axaml)).

Browse requires empty query text. Name queries reuse authoritative name validation; substring/whole-name matching is literal ordinal and case-sensitive. ExactId requires the complete canonical nonempty session GUID. Duplicate names remain independent sessions, while invalid or missing exact sources never fall back to an inventory ([query policy](../src/Kora.Core/Storage/SessionListSearch.cs)).

Search and Next retain bounded scanning and complete output, including empty nonmatching pages with continuation.
**Source**, **NameAscending** and **NameDescending** order only a loaded search page, with unnamed rows last for name ordering.
Query/source/private changes retire stale results; all internal ID, generation, name and metadata-revision validation remains ([search service](../src/Kora.Application/Hosting/SessionWorkspaceService.ListSearch.cs), [page ordering](../src/Kora.Core/Storage/SessionListPageOrdering.cs)).

## Native local file inspection

The exact `preview file` command opens the trusted Windows
single-file picker. A separate metadata-only review shows the canonical path,
identity, scope, original host session/origin, byte count and limits. Confirm
that exact review locally before content is read; it expires after two minutes.
The result is inert, immutable plain text with exact-byte digest and provenance,
not a Markdown renderer, attachment or model submission. Close revokes it.
Exact typed/current-name ACTIVATED `preview file` / `clear file preview` use the
same host workflow. Exact **search file** / **inspect file** focus native
lexical search of that admitted revision. Queries execute only in this
native control; bounded exact excerpts carry revision/digest/line citations,
observation time and truthful truncation/failure states. Results stay inert,
volatile and host-only. The exact `preview folder` command reviews all 1–32 immediate text/Markdown files (1 MiB combined, 256 KiB per file); any subdirectory or inadmissible item rejects the whole selection ([commands](commands-records-and-devices.md#explicit-local-file-preview)).

Use native **Refresh this file preview** / **Refresh this folder preview**, or exact typed/current-name ACTIVATED `refresh file` / `refresh folder`, for a fresh complete metadata review of that exact admitted canonical physical source. **Confirm again** before new content reads; an old confirmation cannot be reused. Folder additions/removals/metadata changes are visible in review. Starting refresh retires the old immutable preview/citations. Failure/cancel leaves no admitted preview; missing/replaced/aliased roots require a new native picker selection. Original files are never changed.

There is no automatic refresh, watcher, recursion, registry, durable attachment, knowledge/persistent-index/reasoning authority. Same privacy/ownership/call/control/lifetime and native release fences apply; unverified release blocks clean handoff/exit until recovery.
See [commands and limits](commands-records-and-devices.md#explicit-local-file-preview).

Original typed/current-name ACTIVATED `prepare file search for "<query>"` / `prepare folder search for "<query>"` may pre-populate this same exact preview's lexical query. **PREPARED / REVIEW NEEDED** is not a search result: review the exact source and click **Search selected immutable revision locally** separately ([native preparation](../src/Kora/LocalFilePreviewView.PreparedSearch.cs)).

Quoted literals use doubled quotes, keep exact case/punctuation/Unicode/interior spaces, and reuse the existing bounded lexical validation. Preparation performs no metadata/content read, refresh, search, clipboard, model, attachment, retention or consent operation.
Missing/wrong-kind/stale/closed previews or changed admission refuse rather than choosing another source; retained attachments and Literal Find are not targets ([host handoff](../src/Kora.Application/ViewModels/MainViewModel.PreparedLocalSearch.cs)).

### Wrap admitted original text

**Wrap admitted text** changes only the presentation of the complete admitted source
in a file preview, selected captured-folder file or already inspected retained
Session attachment. It starts unchecked, preserving each view's original unwrapped
layout. Check it to fit visual rows to the available viewport; uncheck it to scroll
horizontally. Window resizing and reader text scale do not change the source.

The choice is volatile and belongs only to the current source in this window.
Selecting another folder file, replacing/reopening the view, privacy revocation or
closing resets it; returning to an earlier file starts unchecked again. Metadata
and consent reviews have no wrap control. This does not read or revalidate an
attachment, renew activity, save a preference, copy, or grant source-use permission.

Original bytes, decoded text, newlines, spaces and tabs remain unchanged. Literal
Find query, count, ordinal and UTF-16 offsets and lexical citation positions remain
unchanged, without an automatic search. Soft-wrapped visual rows are **not logical
source lines or citation positions**. Notices, excerpts and exact match spans are
not reformatted by this control.

### Decoded/admitted display text size

The native preview passively shows **UTF-16 code units**, **Unicode scalars** and
**strict UTF-8 re-encoding bytes** for only the exact currently displayed admitted
text. Combining marks count separately; an astral scalar uses two UTF-16 units.
Newlines and an actual displayed BOM character count as text, unchanged.
An admitted empty text has zero counts; missing or retired text is unavailable,
not an empty-file claim. Invalid Unicode makes scalar/byte measurement explicitly
unavailable, never replacement text or a guessed zero.

These are **decoded/admitted text metrics**, not the original file's encoding,
on-disk size, retained storage bytes, folder totals or model tokens/capacity.
The separate **Original source bytes at admission** comes from existing admitted
metadata and includes a stripped leading UTF-8 BOM, so it can differ from the
re-encoded text. It is not a fresh filesystem observation.

Changing the folder item changes the measurement subject; no other item is
counted. Retained inspection measures the already loaded historical text on its
existing read channel, without recapture or storage reads. Source/window,
privacy, host input and admission retirement clear the derived values.
This native-only feedback does not search, edit, copy, save, refresh, renew
activity, authorize model use or send text/counts to a response, speech, log or
clipboard. No new text quota or model capacity is inferred.

### Find a literal in the currently inspected original file

In an admitted file preview, selected captured-folder file or retained Session attachment, enter a one-line literal in **Literal Find** and explicitly choose **Find first**. This searches only the displayed immutable original, not every folder file, the current filesystem, a provider or a conversation.

**Match case** defaults checked: matching uses case-sensitive ordinal comparison. Uncheck it for explicit **ordinal ignore case** in this original-file Literal Find only. Neither mode uses the current culture, accent folding, normalization, regex, word stemming or fuzzy matching. Spaces, punctuation, original query and original source stay unchanged. Limits are 256 UTF-16 characters / 512 strict UTF-8 bytes; empty, malformed or unsafe control-bearing input is unavailable. Nothing searches on keystrokes or checkbox changes.

Editing the query or changing **Match case** immediately retires the match, total, ordinal, navigation and focus claims without I/O. Choose **Find first** separately to search again. Reopened/replaced views default checked; no mode is persisted. This option does not change clipboard, metadata, Details, draft Find or model lexical retrieval/citation rules.

**Find next** starts after the selected match's exclusive end. **Find previous** reverses the same complete forward nonoverlapping sequence under the selected comparison, including near-overlapping literals. The total and ordinal describe that sequence only. There is no overlapping cursor step or wrap. End-of-direction is not a claim that the whole file has no match. **Clear literal Find** cancels work and clears its query, cursor and span.

The focused match is inert, non-selectable **original-source text**, even when its case differs from the query, with exact source/revision/item/digest and original UTF-16 `[start, end)` metadata; it is not a ranked citation. Full original source remains below. Folder selection/citation navigation clear the old query and cursor; query/mode/search/cancel/source/private/window changes suppress late Find results.

Retained Find validates the exact private historical Session/storage source after original-file removal, without rereading that path or renewing session activity. No clipboard, export, links, source speech, history, query persistence, model or new read permission is added. Literal Find is separate from existing inspect/search focus routes and unchanged ranked lexical/Markdown search.

### Activated voice for focused Literal Find

Focus one visible, current Find surface: clipboard preview, displayed file/folder file, Details, a complete Evidence page, the New request draft, an owned instruction buffer or one comparison pane. Say **Kora, find text exact literal**, **Kora, find next match**, **Kora, find previous match** or **Kora, clear find**, using your configured assistant name ([grammar](../src/Kora.Core/Context/LiteralFindVoiceCommand.cs)).

The literal keeps its exact case, spaces and punctuation and must fit the same native query limits. File Find uses its current **Match case** choice; other surfaces keep their native matching rules. Each command uses only that surface's existing Find/reveal route; it does not open another surface, combine panes, edit, save, submit, copy or invoke a model ([native regression cases](../tests/Kora.Windows.IntegrationTests/DetailLiteralFindWindowTests.cs)).

Readback describes the operation and focused-surface scope, never the literal or match. If speech/privacy/call/ownership admission is unavailable, focus or source changes during readback, or the target is missing or ambiguous, Find is refused without dispatching another request. The literal never enters session history, displayed transcripts, logs, audit payloads, model requests or speech; only content-free voice-channel audit outcomes are retained ([host](../src/Kora.Application/ViewModels/MainViewModel.LiteralFindVoice.cs)).

### Opt-in Markdown search in an exact file view

In an admitted file/folder preview or **Inspect retained attachment**, choose **Markdown structure-aware (opt-in, this view only)**, then **Search selected immutable revision locally**. New/reopened/replaced views always start at **Lexical lines (default)** / `lexical-lines-v1`; no preference/global mode is saved.

The second mode reports `markdown-structure-v2`. Markdown files use bounded top-level ATX/standalone Setext sections and backtick/tilde fences; `.txt` keeps original line chunks. Lists, tables, code, links and authored image alt text stay exact inert text. It is not a full CommonMark parser, renderer, image reader, download or AI answer.

Oversized/incomplete sections/code are labelled **structural fragments**. Citations still show the original exact revision/digest and UTF-16 locations; bounded authored heading locations are separate context. Queries are unchanged and remain native-only, never history/model/log/clipboard data.

Changing query/mode or **Cancel local search and clear citations** clears results and suppresses late old work. Source replacement, privacy/ownership loss and close retain the same revocation fences. Unknown policies fail explicitly, not into defaults. Retained files are historical snapshots, not a new original-path observation.

Unchanged limits: 256 UTF-16 characters / 512 UTF-8 query bytes, 32 unique terms / 64 characters per term; 2,048-character / 128-line chunks; eight citations / 16 KiB combined UTF-8 excerpts **once for a whole folder**. No overlap/duplicate-count inflation or new read/retention/egress permission is added.

See the [precise supported subset, unsupported formats and maintained evidence](../Design/File_And_Folder_Ingestion.md#delivered-opt-in-markdown-structure-aware-retrieval---2026-10-11). Model grounding, managed knowledge, OCR/vector retrieval and installed/accessibility acceptance remain unavailable or separately gated.

### Show an exact cited source span

After a successful search, select a citation row and press **Show exact cited source span**. Kora reveals and focuses an accessible inert text span containing exactly those original characters; its identity and one-based UTF-16 line/column range (end exclusive) are shown above it. The complete original source remains below. For a folder, the actual exact admitted file selector changes to the cited item, not another item with a similar name.

The action uses only this current successful search generation and exact source/revision/item/digest. It does not open links, render Markdown, fetch images, read the original path, refresh, copy to the clipboard or send content to a model. Retained Session files are revalidated against the current private stored revision; they remain historical snapshots, not live filesystem observations. Truncated results omit matches honestly; navigation never fetches omitted files or expands the admitted scope.

Search completion does not move focus. Query/mode changes, Cancel search, another citation selection, source refresh/replacement/removal, privacy/lifecycle changes and closing the view clear the target and prevent late old callbacks from revealing content. If the exact source is unavailable, inspect the current source and search again; no newer body or cached fallback is substituted.

The span is non-selectable plain text, without clipboard-copy shortcuts. Heading context describes an authored label, not executable navigation; a structural fragment is still a bounded fragment, not an intact section. Full CommonMark/rendering, managed sources, AI grounding and installed accessibility qualification remain separate. See [exact navigation scope and evidence](../Design/File_And_Folder_Ingestion.md#delivered-passive-exact-citation-to-source-navigation---2026-10-11).

## Kora's presence

Kora's presence is the animated group of dots that communicates the assistant's
current state. Its particle cloud appears on a small, borderless, transparent
surface near the bottom-right of the primary display's working area. It floats
above ordinary windows without a rectangular application frame.

The presence is **click-through by default**: clicks, scrolling, and other mouse
events reach the window underneath it, even over the visible dots.
To reposition it, **hold Ctrl, then left-click and drag the visible presence**.
While Ctrl is held, the presence receives mouse events instead of passing them
through, and the pointer over it changes to the **four-way move cursor**, including
when it was already resting over the presence. Release the mouse button and Ctrl
to return to click-through mode.
Either Ctrl key works, and Kora does not need keyboard focus.
An in-progress mouse gesture stays with the window where it began; pressing or
releasing Ctrl mid-gesture takes effect after the mouse buttons are released.

Kora stores the position on
this device and restores it after restart when that display remains connected.
If the saved display is unavailable, the presence returns to the
bottom-right of an available working area.

The presence can be hidden while push-to-talk is armed without recording. It appears
when you interact with Kora, while Kora is processing work, or when a result
requires attention. Colour and motion reflect whether Kora is calculating,
waiting, executing, reporting information, succeeding, or failing.

The presence communicates state, not percentage complete. Hiding it does not
turn off listening or stop ongoing work. Microphone status is separate from
the presence's visibility.

While idle or listening without a prompt needing attention, presence hides
automatically after **10 seconds** without Kora interaction. It does not ask
before hiding. Change **Presence timeout** in the **Presence** group under **Settings > Appearance** to any value from 1 to 60 seconds ([settings layout](../src/Kora/SettingsWindow.axaml)). New interaction
restarts the timer, including Ctrl-dragging the presence.
Active work, speech, approvals, questions, recovery actions, grant editing,
and unacknowledged failures keep presence visible. After these finish, the
timer starts fresh. Hiding presentation never disables listening.

When visual text is enabled or forced by a voice-output problem, Kora shows the
chat window near the presence, with the message on its status line above the
message box and a **Dismiss** action. Drag its title area to reposition it.
Kora remembers the position when it is still on a connected display.

In the **Appearance** group under **Settings > Appearance**, configure ([settings layout](../src/Kora/SettingsWindow.axaml)):

- **Always show** - keep the current response visible until dismissed;
- **Stay on top** - keep the response above other windows; enabled by default;
- **Response timeout** - change the response's 1-60 second inactivity timeout,
  default **5 seconds**.

Presence and response timeouts are independent. **Always show** keeps only
the response window visible; idle presence still uses its own timeout.

See [presence states](presence-states.md) for a picture of each state's colour.

## Retained session attachments (metadata only)

### Order this loaded page

After explicitly reading a page, use **Order this loaded page** to choose
**Source order (default)** or **Retained byte count ascending/descending**
(unknown last). This is **page-only, metadata-only**
presentation: it never reads a file, body or path, refreshes a source, changes a
query, scans more rows, changes storage order or gives a global order/count.

This catalogue does not admit display names, so no display-name ordering is
offered. Equal byte counts use the canonical exact retained-slot session ID,
ascending ordinal, as a stable tie-break in both directions. Unknown byte
counts remain last in either direction, not zero. Removed/unavailable provenance
never recovers former names, counts, digest or source metadata.

Changing order erases selection, details, literal Find and native open readiness,
including pending open callbacks. Select a current row again explicitly.
**Clear order (Source order)** restores the original loaded-page sequence
without a read. **Next bounded page** still uses that page's original semantic
continuation, not its last displayed row. The chosen order applies separately to
the next admitted page. Clear query, privacy/source/control revocation and close
restore Source order; existing lifetime and private-admission checks remain.

### Find within selected displayed metadata

Read a catalogue page and select a row. Use **Private one-line Find** in its details pane: **Find first** (Enter), **Find next** (F3), **Find previous** (Shift+F3). Only that frozen displayed text is searched: exact case/spaces, no overlap or wrap, explicit invalid input ([state](../src/Kora.Application/Presentation/AdmittedMetadataFindState.cs)).

Status gives UTF-16 start/end-exclusive coordinates and a focusable inert exact match span. At a boundary the span hides; reverse using the last cursor without wrapping. **Clear Find**, or Escape here, clears query/match/status without closing or reading ([controls](../src/Kora/AttachmentCatalogueView.axaml), [gestures](../src/Kora/AttachmentCatalogueView.axaml.cs)).

The same four spoken Find commands described under **All work** also work here. Exactly one visible, current metadata pane must have focus; focus elsewhere, a retired selection or a closed pane is refused ([catalogue binding](../src/Kora/AttachmentCatalogueView.axaml.cs)).
They also work in the shared-skill inspector's focused identity Find pane, excluding skill bodies and uninspected files ([identity binding](../src/Kora/Controls/IdentityMetadataFindPane.axaml.cs)).

Voice uses the existing speech/privacy, microphone-consent, ownership and protected-call checks. Its readback never speaks the literal or matches, and the typed voice audit contains no query/source content. Queries remain only in the current private Find state, not session history ([voice admission and audit](../src/Kora.Application/ViewModels/MainViewModel.LiteralFindVoice.cs)).

Find cannot change filters/selection, open/resume a session, read files/bodies/paths or copy/paste/export metadata. Hidden and tombstone-suppressed metadata are excluded. Selection/filter/page/refresh/operation/cancellation, privacy/control/source revocation and close erase old Find state; each row needs a new Find ([lifecycle](../src/Kora/AttachmentCatalogueViewModel.cs)).

### Catalogue reading and filters

Open **Retained session attachments**, then explicitly **Search / refresh metadata**.
Browse or prepare one canonical exact session ID; opening and typing perform no read.
The catalogue opens within the Workbench. Its list and details stack when narrow; leaving, hiding or minimizing clears loaded metadata and Find without reading on return ([catalogue view](../src/Kora/AttachmentCatalogueView.axaml.cs)).
Stored lifecycle, inclusion of removed slots, copy status, retained media type and inclusive stored-byte bounds remain available ([native catalogue](../src/Kora/AttachmentCatalogueView.axaml), [query contract](../src/Kora.Core/Storage/SessionAttachmentQuery.cs)).

Generation/revision, authority/profile/source correlation, digest, observation-time and file-reference query fields are retired.
Selected details still display admitted source/provenance/integrity metadata; ordinary loaded-page size ordering and literal Find remain.
Displayed metadata is not a body-integrity receipt or execution authority ([presentation](../src/Kora/AttachmentCatalogueViewModel.cs)).

Each bounded page validates authoritative storage and retained row shape before applying ordinary filters. Signed continuations bind the exact query, viewer, source and authority; retired cursor versions are rejected rather than broadened. An empty page with Next does not mean no retained copy exists ([store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.AttachmentCatalogue.cs)).

Select a confirmed row and explicitly **Open exact session/attachment**.
The existing private inspection re-resolves the exact source and validates bytes, digest and provenance.
Held, removed, stale or unavailable sources never become a different file or a successful fallback.
Browsing does not resume a Done session or add model context/consent ([catalogue service](../src/Kora.Application/Hosting/SessionAttachmentCatalogueService.cs)).

## Tray icon

The **Permissions** view in the main window opens the shared inventory for active Always grants and device-local URI permission rules. **Permission grants...** in a selected session additionally includes only that session's grants. **Show retained history** explicitly includes terminal records and selected-session Once records. Optional grouping is None, Artefact type or Artefact scope (Built-in/Kora/User; missing metadata is Unknown). Grouping affects only the displayed inventory, clears confirmations and never selects a whole group. Exact-ID inspection, history, one-ID revocation and reviewed bounded batch revocation retain their existing authority checks. URI rules use their existing matching/audit policy and cannot join exact batches. This is not the legacy Approvals list and creates no execution authority. [Instructions and limits](settings.md#permission-grants) cover each grant kind.

**Help > Evidence & diagnostics** offers an explicit **AuthorityAudit** source for
committed typed interaction-store audits, separately from diagnostic **Audit**,
**All**, **DailyLog** and **CombinedLog**. It shares the existing bounded native
filter/page/citation display, without copying, export, execution or approval
controls. [Privacy, limits and source distinctions](privacy-safety-and-logs.md#committed-authority-audit-inspection)
describe its snapshot and recovery behavior.

After an explicit successful complete Evidence Search/Next/trace/segment read,
use **Find first**, **Find next**, **Find previous**, or **Clear literal Find**.
This native Find scans only the current serialized page in memory, not retained
sources or bodies. Ctrl+F focuses its query; Enter finds first; F3/Shift+F3 moves
next/previous. One inert exact literal is focused with its UTF-16 location;
case and spaces are exact, matches do not overlap or wrap, and page-local
no-match is not an all-clear. The full page and selected citation stay unchanged.
The volatile query has no copy/paste, export, speech, model or persistence route.
All reads, filter/source edits, replacement, failures/cancellation and private
closure clear it. Failed/unavailable/incomplete pages cannot enable Find.
See [query bounds and retirement](privacy-safety-and-logs.md#logs); installed
accessibility and general Ask Evidence/export remain unqualified/unavailable.

Expand **Advanced filters (optional)** for exact request/invocation/approval/
audit-correlation IDs, inclusive ISO times with `Z` or explicit offset,
diagnostic severity and typed audit outcome. **Clear advanced filters** unsets
them without reading. Any filter edit retires results/selection/Next and
requires a fresh search. [Formats, source support and time semantics](privacy-safety-and-logs.md#logs)
are enforced without broadening authority, copying or export.

The same area exposes exact **Event ID**, **Category** and **Audit action ID**; empty-only unset, canonical signed integer parsing, case-sensitive text and source-specific support are described in [Evidence formats and source semantics](privacy-safety-and-logs.md#logs).
Unsupported sources require explicit recovery rather than an empty-success result; edits, Clear advanced and private closure use the existing retirement lifecycle ([native filters](../src/Kora/EvidenceViewModel.Filters.cs), [viewer lifecycle](../src/Kora/EvidenceViewModel.cs)).

Kora keeps a notification-area icon while running.
Windows may initially place it under **Show hidden icons**. You can drag or pin
the Kora icon into the always-visible notification area using normal Windows
taskbar settings.

- Single left-click: request Kora's presence immediately, without the Windows double-click
  interval.
- Double-click: also show or activate Kora, never Settings; each click uses the same immediate Show action.
- Right-click: open the tray menu.

The right-click menu contains:

- Read-only generic **input status** (no endpoint ID/name or transcript in the tooltip)
- **Show Kora**
- **Submitted activity**
- **New request** (a separate fresh-session composer)
- **Sessions**
- **Kora Customizations** (skills, instructions, agents, MCP servers and prompts)
- **Disable listening** (close input for this run, not Stop speaking)
- **Settings**
- **Help**
  - **Documentation**
  - **Evidence & diagnostics** (read-only)
- **Exit Kora**

These ten root rows are separated into navigation, input, settings/help and exit groups. Show/Exit and the tooltip use the configured assistant name ([tray implementation](../src/Kora/SystemTrayController.cs)).
Kora Customizations sits immediately below Sessions and opens the existing shared management window. Tray command labels have no trailing ellipses ([menu construction](../src/Kora/SystemTrayController.cs), [customization workflow](customizations.md)).
Show Kora is bold as the default action for both single- and double-click. Settings opens only through its explicit menu entry or existing commands ([default-action styling and click routing](../src/Kora/SystemTrayController.cs)).
There is no Stop speaking entry. Use the existing [speech controls or exact command](commands-tasks.md#stop-speech-playback) instead.

Specialist links live in their owning screens: **Customizations** opens the instruction/prompt editor, skill-package inspection and knowledge sources; the **Permissions** view opens the distinct exact-grant inventory; **Sessions > Retained attachments...** opens the cross-session metadata catalogue ([Settings](../src/Kora/SettingsWindow.axaml), [Sessions](../src/Kora/SessionsWindow.axaml)).
Compact conversation remains inside Sessions. Update review remains in **Settings > Maintenance**. Clipboard/file/folder previews retain their [explicit commands](commands-records-and-devices.md#explicit-local-clipboard-preview), not tray shortcuts.

For manual call protection use **Settings > Calls** from the tray. The
native **I'm in a call** checkbox, **Reset manual off** and
passive **Cached call status** share the [exact current-run commands](commands-records-and-devices.md#exact-current-run-manual-call-control).
This adds no ambient detector or separate tray mutation authority. Manual
state is not restored across restart; clearing never clears automatic Unknown/
Active evidence, changes saved flags, speaks, replays output or opens capture.

**Release maintenance (notify-only)** shares the existing native cached
review/snooze workflow with exact typed/activated **maintenance status**,
**maintenance review** and **maintenance snooze**. These cached commands never check,
refresh, grant/renew network consent or silently open a browser. Review
reveals only the exact fresh native record; snooze affects only its eligible
notice in this run, not pending questions/approvals or security prompts.
Unknown/stale/error state stays explicit. [Command bounds and exclusions](commands-records-and-devices.md#exact-cached-release-maintenance)
apply; this is not a general notification broker or installed acceptance.

The separate activated-voice **maintenance open**, **maintenance refresh**, public-check on/off, channel and interval commands read back one exact action and require a separate **maintenance confirm** within 60 seconds.
Open names the version, canonical URL and external browser; checks name the network destination. Speech/privacy refusal, changed ownership, target or call admission leaves the action unavailable; native controls remain available ([voice maintenance](../src/Kora.Application/Maintenance/MaintenanceCommands.cs)).

Selection does not release a privacy/manual-disable recovery hold. Tray clicks
never implicitly activate capture. Windows privacy events hide sensitive
Kora surfaces; unlocking alone does not reveal them or reopen input. Use the
launcher/tray to return to native status and recovery.

### Microphone and listening recovery

Choose the microphone in **Settings > Speech & audio > Microphone**. The
dropdown lists **System default**, showing the device Windows currently uses,
then each active microphone with an icon and a short description of its type
and connection, such as **Headset · USB**, **Webcam · USB** or **Built-in
microphone**. Choosing an entry saves only that preference, through the same
audited seam as the bounded
[`settings.speech-audio.input.device` commands](commands-records-and-devices.md#exact-input-device-preference).
Commands do not combine selection with Enable or renew consent/permission;
reset explicitly selects System without releasing manual/run holds.

The Microphone setting's actions button has **Refresh**, which re-reads
microphone metadata without recording, and **Open Windows microphone
settings**. Kora also refreshes when Windows reports that a microphone was
connected, removed or disabled, or that the default changed.
Refresh is single-flight and has a five-second caller deadline. If Windows
enumeration is still finishing after a timeout, retry later; repeated clicks
do not start more workers. Failure reports **Microphone recovery needs
attention**, and capture stays closed.

If the saved microphone is disconnected, it stays selected, marked with a red
error badge and **Unavailable · not connected or disabled**; Kora does not
substitute another device. While listening is allowed, the Chat window
shows **Microphone unavailable · choose another**, which opens the expanded
window at the Microphone setting, and the Settings icon on the expanded
window's side rail shows a red badge. System can explicitly clear an
unavailable pin even when Windows has no usable default.

The tooltip distinguishes PTT-ready (**microphone closed; wake word off**), wake listening
from actual PTT capture, disabled input, unavailable selection and denied/
unknown Windows privacy. It contains no device identity or private content.

Choosing an endpoint saves only that current revision's preference. Changed
selection closes input and requires explicit **Enable listening** under
**Settings > Speech & audio > Listening permission** afterwards;
it does not test the device, record audio or grant consent. Changed Windows
topology, lost ownership, locked/disconnected/unknown privacy or a failed save
reports refusal, and the dropdown returns to the saved microphone.

**Enable listening** requires saved consent and fresh existing host gates; it
only arms PTT. **Disable listening** is always an explicit close, never a toggle
that can accidentally enable from an old menu. **Stop speaking** stops only
playback. **Voice consent / push-to-talk** opens existing Settings for consent
and readiness only, not held PTT or command capture. Use the response window's
push-to-talk control when offered. These actions do not cancel tasks or approve work.
No microphone test or ambient wake is provided by this recovery slice.

Exact typed/current-name activated `stop listening` and `disable listening` use this same native/tray [Disable action](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs), not Stop speaking or Cancel task.
Acceptance closes input admission; native release is awaited and unconfirmed release remains explicit. Repeated Disable never toggles back to Enable ([shared stop action](../src/Kora.Application/Voice/ListeningStopAction.cs)).

After manual Disable, queued PTT/transcription, device/default refresh and unlock recovery cannot automatically reopen input. Saved consent and device preferences remain unchanged ([voice stop and recovery](voice-and-audio.md#exact-stop-listening)).
A new deliberate **Push to talk** can capture one command after confirmed release and current gates; native **Enable listening** restores readiness separately. Choosing a microphone in Settings alone does neither ([deterministic tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ListeningStop.cs)).

## Passive document details

### Minimal durable Sessions

Choose **Sessions**, use exact **open sessions**, or press **Ctrl+Shift+S**
in the compact response. **Refresh** lists existing Active/Done durable IDs
and generations with bounded user names and metadata revisions, 25 per page
(50 maximum at the store). Host control sessions carry a fixed name such as
**Session routing** or **Maintenance**; only preserved legacy sessions are
explicitly unnamed.
Selection reads actual typed question history and current task records, never
a fabricated conversation or progress.
Next session/question/task/evidence controls are independently bounded.
Select an exact task from the current page and choose **Inspect exact selected
task** for its current durable source/state/question and conflict tokens.
Selection alone does nothing. **Cancel inspected pre-dispatch wait** is a
separate deliberate action available only for an admitted current-run
local-version question still waiting before dispatch. It shares the exact
typed/activated-voice task workflow and commits task/question/audit atomically.
Stale, expired, foreign, prior-run, answered, dispatched and Unknown work
refuses; no worker termination or replay is claimed. The native question's
Cancel button uses that same host workflow, and committed exact-text
cancellation closes its outstanding native wait without a late answer.
**Read selected evidence** uses the separate diagnostic/audit projection;
missing conversation/session sources remain unavailable.

Selection and browsing do not redirect questions, approvals, voice input or
the session message box, and never resume. **Mark selected ID Done** and
**Explicitly resume selected ID** are explicit actions on the displayed ID
and expected generation. Live/Unknown work and unresolved questions block
them; Kora does not cancel or abandon work to make them eligible. Ownership,
privacy, call policy/revision, committed control intent and atomic authoritative
audit are checked by the writer, not inferred from the display. A conflict or
failure reports refusal/recovery; refresh before retrying.

Enter a name and choose **Create empty Active session** to deliberately create
a new immutable session ID, Active generation 1 and metadata revision 1.
This creates no execution task, executor, model context, question, approval or
permission; Kora retains an administrative control intent/receipt for audit.
**Rename selected ID** applies only to the displayed exact ID and its observed
generation/metadata revision. Duplicate names are permitted, never ambiguous
authority. A stale edit is refused: refresh and select the exact ID again.
Rename is allowed on Done or unresolved-work sessions without resuming,
abandoning or resolving work, changing grants or extending meaningful activity.

Names must be nonblank NFC Unicode with no surrounding whitespace, at most
**120 Unicode scalars / 480 UTF-8 bytes**, with no control/format characters
or line/paragraph separators. Invalid names are refused, never silently
normalized/truncated. Names are intentional private content, stored only in
the existing private interaction partition, not raw audit/log/activity content.
The validated transactional v1-to-v2 metadata upgrade and v3 task consolidation preserve existing
authority/history and does not invent names. Missing/corrupt/unsupported data
is unavailable, never replaced with empty authority. Create/Rename require
the same fresh original-user ownership/privacy/call admission and required
atomic audit as lifecycle controls; protected/unknown call state denies them.

Done/resume each advance generation and invalidate old scoped authority.
Perpetual records remain independent. Resume does not rerun tasks, revive
approvals or restore/transmit old context. Privacy closure clears this window.
Full conversations, general effect work queues, name-based voice targeting, automatic archive,
full recoverable-copy deletion/retention, export and scheduling are not delivered. No live visual,
screen-reader or OS-session acceptance is claimed by fixture tests.

### Bounded passive interaction history

Select a session or enter its canonical exact ID, then explicitly **Read exact history**.
Next continues the bounded original snapshot; later appends require a fresh read.
Select a receipt and **Open immutable receipt details** to freshly resolve its exact retained provenance into the passive native viewer ([history workflow](../src/Kora/SessionsViewModel.cs), [details](../src/Kora.Application/Hosting/SessionWorkspaceService.cs)).

**Search exact history** accepts lexical words and optional receipt kind, task state, decision, question status and answer-channel choices, each with explicit **Any**.
Predicates AND-compose; editing retires results without reading. Enter searches, Next continues, Cancel suppresses pending results, and Clear/Escape clears query, predicates and results ([search presentation](../src/Kora/SessionsViewModel.Search.cs)).
Engineering receipt/task/request/source-ID predicates and revision/generation/sequence ranges remain retired. Ordinary receipt states are passive search choices, not current task, answer or approval authority ([validated predicates](../src/Kora.Core/Storage/SessionHistoryMetadataFilter.cs)).

History remains passive: no question answer, approval, replay, task execution, activity renewal or implicit source repair. Unavailable/redacted citations remain explicit; privacy/source/lifetime changes fence late content. Internal exact receipt identity and snapshot validation remains authoritative ([history service](../src/Kora.Application/Hosting/SessionWorkspaceService.Search.cs)).

Existing queued records remain inspectable and cancellable under their current exact-source policy.
There is no normal enqueue, dispatch, reorder or expired replacement route; retained deadlines and Unknown quarantine are not rewritten or treated as success ([queue grammar](../src/Kora.Core/Commands/SessionCommand.Queue.cs), [admission boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.Commands.cs)).

### Logical session disposition

For a conversation with running work, **Review stop and delete** offers **Stop this conversation's running work, then delete this conversation** as one separately confirmed operation. Review itself stops nothing and preserves input.
Read the conversation name, exact unsent/pending input and retained-data disclosure, then explicitly choose **Confirm stop and delete** or **Cancel deletion**.
The review is scrollable and keyboard-focusable; neither opening it nor pressing a navigation control confirms deletion ([native controls](../src/Kora/SessionsWindow.axaml), [presentation owner](../src/Kora/SessionsViewModel.StopAndDelete.cs)).

After confirmation, Kora waits for the exact owned provider/tool resources, not merely a cancelled token or terminal task label. New work, metadata/generation/source or private-control changes invalidate deletion.
Cancel deletion while joining prevents delayed deletion but does not abandon an accepted stop's resource ownership. **Work stopped; not deleted** is a partial outcome, not rollback: obtain fresh review before deletion.
Unconfirmed deletion receipts require inspection, not automatic retry. Only confirmed deletion discards the reviewed conversation's input; other memory buffers, independent audit/diagnostics, Perpetual grants and external copies keep their existing rules
([coordinator](../src/Kora.Application/Hosting/SessionConversationService.StopAndDelete.cs), [disposition scope](../src/Kora.Core/Storage/SessionDispositionPreview.cs), [native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.StopAndDelete.cs)).

For explicit removal from the live workspace, select the exact existing ID and
choose **Preview logical disposition**. Review the displayed ID, name (only a
label), generation, metadata revision, row counts and retained-data warning.
Nothing changes during preview. **Confirm logical disposition** is a separate
deliberate action using that single-use host-held preview. There is no
typed `session delete`, model, name-based or automatic deletion route.

Original typed/current-name activated voice may open this **same preview** with `review session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>`. Separately, `confirm session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` confirms only the matching open preview ([grammar](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs)).
The equivalent `review session stop-and-delete ...` / `confirm session stop-and-delete ...` pair addresses the already-selected exact running conversation. GUID forms never follow newer observed revisions ([native route](../src/Kora/SessionsViewModel.StopAndDelete.cs)).

For either pair, replace the three identity/revision arguments with `selected` to use the conversation currently selected in Sessions. Voice reads its name before acting; confirmation still requires the exact same ID, generation and metadata revision as the open review. No selection, a selection change, window close or model replacement refuses the captured target; names are never matched ([selected target](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedTarget.cs), [routing](../src/Kora.Application/ViewModels/MainViewModel.SessionDispositionReview.cs)).

Voice confirmation reads the conversation name, every inventory count and logical scope/exclusions through the existing speech/privacy policy; stop-and-delete also reads the exact unsent input and stop/join effect. If readback is forbidden or incomplete, nothing is confirmed by voice. Protected calls refuse; private/native owner, source, selection, consent and name are revalidated before mutation. The actual original voice channel is retained in typed audit without session content; native controls remain available and unchanged ([command contract](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs), [native presenter](../src/Kora/SessionsWindowController.cs)).

Both launch paths show questions, scoped grants, observations, waits, durable attachments, provider overrides, submitted conversation messages and legacy saved conversation drafts, plus retained-data/exclusion disclosure. Opening the review preserves unsent input without a Save decision; only confirmed disposition retires affected memory ([presentation](../src/Kora/SessionsViewModel.cs), [scope](../src/Kora.Core/Storage/SessionDispositionPreview.cs)).

Confirmation removes only this session's live name/metadata, questions
(including drafts/answers), host observations, admitted wait bindings and
scoped grants, and atomically redacts durable history source/content. Exact
event IDs, sequence, source revisions and provenance digests remain readable.
It advances generation and retains a Removed identity tombstone
that cannot be reused or resumed. Other sessions and independent Perpetual
grants are preserved. Live or Unknown work and unresolved questions block
disposition, including expired questions. Kora does not abandon work to permit
removal. An intervening record/task change, stale generation/name revision,
privacy/ownership/call change or unavailable/corrupt store requires a fresh
preview after resolving the blocker.

**This is not full or forensic deletion.** Task/event and content-minimising
authority audit provenance, independent diagnostics, Perpetual provenance,
inert legacy migration storage, SQLite journals/free pages and copied databases
remain outside the specifically inventoried owned SQLite cells and committed journal scope. Submitted conversation bodies, saved drafts and session provider overrides are inventoried; general managed session artifacts, source
snapshots/indexes/caches and managed-backup deletion are not delivered ([authoritative scope](../src/Kora.Core/Storage/SessionDispositionPreview.cs)). Local
disposition cannot erase user exports or provider copies. No inactivity timer,
automatic purge or session retention setting is added.

The receipt says **Committed logical disposition** only after the writer's
single transaction commits removal, tombstone, terminal control success and
required audit. Errors never imply success, abandoned work or rollback of a
possible commit. Refresh to inspect durable state; do not automatically replay
confirmation after an uncertain error. A successful Removed ID disappears from
the list. Closing or switching selection discards the displayed confirmation;
it never performs disposition.

Assistant-name commands in a session and activated voice also expose bounded
[exact-ID session commands](commands-window-tasks.md#bounded-exact-id-session-commands).
They share this host service/store, never inherit the selected row/window,
and require explicit generation/metadata revisions for mutations. Structured
results are observations rather than runtime progress or conversation history.
Protected-call voice mutations remain unavailable; session questions and exact
approvals retain their original decision targets. Legacy fallback questions and
named model-action approvals are retired ([host routing](../src/Kora.Application/ViewModels/MainViewModel.cs)).

### Use clipboard as an ordinary clarification answer

For an ordinary free-text conversation clarification, deliberately choose **Use clipboard as my answer** in that exact question window. Allow or deny the existing clipboard-read permission review; opening a question or choosing the shortcut does not grant permission ([question controls](../src/Kora/QuestionWindow.axaml)).

In that read-permission question, **Why is this allowed / why does it need approval?** shows only the pending policy snapshot.
Choose **Return to same approval** before the separate exact-record review and approval. Neither policy control reads the clipboard, accepts an answer draft or submits the original clarification.

Review the **complete captured text** and its snapshot provenance. Choose **Accept reviewed text as draft**, then separately **Submit answer**. If a manual draft already exists, first acknowledge replacing that displayed draft.
Accepting never submits, approves an action or sends anything to a model; normal task and transmission reviews remain independent ([workflow](../src/Kora/QuestionClipboardAnswer.cs)).

The source must wholly fit the displayed question bound (currently 500 characters for conversation clarification) and normal Unicode/credential rules. Invalid or overlong text is rejected, not shortened. Changing the system clipboard after capture cannot replace the reviewed text or trigger a reread ([regressions](../tests/Kora.Windows.IntegrationTests/QuestionClipboardAnswerTests.cs)).

**Cancel clipboard answer** preserves the prior manual draft and leaves the question unanswered. Manual typing retires the capture without overwriting the new typing.
You can select and replace text in the answer field before or after accepting the snapshot. The exact edit, caret and normal Undo/Redo remain intact; the clipboard review clears, leaving an ordinary unsubmitted manual answer. Over-limit edits remain fully visible with an **Invalid answer** warning and disabled Save/Submit controls. Separately choose **Submit answer** to record a valid edited answer.
If a new edit arrives while clipboard acceptance or cancellation is updating the window, its own validation status remains visible; an older clipboard status cannot replace its **Invalid answer** warning.
Permission loss, expiry, stale/replaced question or unavailable private presentation refuses the candidate; start a fresh deliberate review. Clipboard drafts cannot use **Save draft** before submission ([native answer state](../src/Kora/NativeQuestionViewModel.cs)).

This shortcut is unavailable for choices, approvals, authentication, permission, consent and security questions. It is not clipboard explanation, source grounding, polling, automatic paste/answer or a new clipboard archive. Existing manual OS paste and source-copy restrictions are unchanged ([scope](../Design/Interaction_Fallback.md#delivered-ordinary-clarification-clipboard-answer)).

### Local clipboard preview

The exact snapshot is shown in a supporting tab of the Workbench. Its source, Find, wrapping, local explanation and same-snapshot question controls share that owner; displaying the tab does not grant use permission ([clipboard view](../src/Kora/ClipboardPreviewView.cs)).
Leaving, hiding or minimizing retires the volatile snapshot and its review; returning does not recapture or replay clipboard text. Exact clipboard permission questions remain inline under the real owner ([hosted regression](../tests/Kora.Windows.IntegrationTests/ClipboardLiteralFindWindowTests.cs)).

The separate [clipboard preview](commands-records-and-devices.md#explicit-local-clipboard-preview)
uses inert native plain text, not Markdown/HTML parsing or the document viewer's
copy controls. It has exact-ID reuse, revoke/clear and native literal Find. Closing it revokes
the selected snapshot. It does not authorize explanation or model transmission.

A separate [read permission question](commands-records-and-devices.md#explicit-local-clipboard-preview)
appears before the first native read unless an applicable read grant already
exists. Choose Once, This session or Always, or Cancel question to deny without
reading. That read grant does not authorize explanation.

To explain it, separately confirm **I reviewed this exact text and confirm one
local-only explanation**, then choose **Review and explain locally**. The built-in
tool's permission question supports denial, Once, This session and Always.
You are responsible for sensitive clipboard text; there is no clipboard-specific
classification or scanning. Each new explanation still needs exact-snapshot
confirmation even with a reusable grant. A qualified local runtime is required;
the answer appears only here, remains volatile and is never automatically spoken.
There is no hosted/bootstrap fallback.

For a new original question about that same capture, expand **Ask a question
about this same snapshot**. Type the question, choose **Review question and same
snapshot**, review the full unchanged question and source with its LocalOnly
destination, and separately confirm **Ask locally using this same snapshot**.
The existing clipboard explanation permission still applies. No previous answer
or history is included; no clipboard read, lifetime renewal, saved question or
speech is added. Editing retires review. **Cancel clipboard question** cancels
disclosure and waits for actual owned work to join. Expired/replaced/revoked
sources and lost original host admission require a fresh deliberate operation,
never automatic recapture or replay.

Alternatively, say **Kora, clipboard question \<original question\>** in this
open preview to fill the same full native review. The question and source are
not spoken or logged. **Kora, clipboard question review** reads only the exact
capture identity, LocalOnly destination and one-use/privacy scope; inspect the
full native text, then separately say **Kora, clipboard question confirm**.
**Kora, clipboard question cancel** retires the question and joins owned work
([voice route](../src/Kora.Application/ViewModels/MainViewModel.Clipboard.cs),
[shared native controls](../src/Kora/ClipboardPreviewView.Question.cs)).

Forbidden or unavailable speech refuses the spoken confirmation route. Source,
question, ownership, privacy and protected-call checks remain current through
confirmation; the separate clipboard tool permission and original expiry still
apply. No hosted send, automatic recapture or spoken answer is introduced
([clipboard workflow](../src/Kora.Application/Context/ClipboardExplanationWorkflow.cs)).

**Wrap snapshot text** soft-wraps only the original source body to the available
width. It starts unchecked (the existing unwrapped view); uncheck it to scroll
long lines horizontally. Resizing and reader text scaling change visual lines,
not snapshot text, tabs, line endings, identity, Find offsets/counts or explanation
policy. This is a volatile choice for this source view only: replacement,
revocation, privacy/ownership/call loss, close and disposal clear it. It never
rereads or writes the clipboard, inserts newlines, parses text, grants model use,
renews snapshot lifetime or saves a preference.

Enter an unchanged one-line query and choose **Find first** (or Enter in the query). **Find next** (F3) starts at the selected span's exclusive end; **Find previous** (Shift+F3) returns to the preceding span in that same forward nonoverlapping sequence ([clipboard Find policy](../src/Kora.Core/Context/ClipboardLiteralFind.cs)).
Ctrl+F focuses the query without retargeting questions or voice. Case/spaces/punctuation remain exact; limits are 256 UTF-16 characters / 512 strict UTF-8 bytes, with visible rejection rather than truncation.
Explicit Find reports the complete `n matches; match k/n` count for this snapshot, with one inert exact span and original end-exclusive UTF-16 offsets. There is no wrap: a boundary hides the span but retains the ordinal for reversal. Zero matches clears selection; rejected queries are not zero ([Find implementation](../src/Kora/ClipboardPreviewView.Find.cs)).
Editing immediately clears count, ordinal and match without I/O. **Clear literal Find** also releases the query/cursor, not the snapshot or Windows clipboard. Count grants no source, disclosure or model permission ([clipboard boundary](../Design/Security_Data_Flows.md#delivered-r07-local-clipboard-preview---2026-10-07)).
Reader text scaling applies to the snapshot body and exact span without changing query text, offsets or focus; query/status controls remain unscaled ([headless scaling contract](../tests/Kora.Windows.IntegrationTests/NativeReaderTextScaleTests.cs)).
Cut/copy/paste/context routes are blocked, including query shortcuts. Private/owner/call loss, replacement, revoke, close and disposal clear volatile state and fence callbacks. Find never rereads the clipboard or invokes reuse/revoke, inference, persistence, history, activity renewal or a new timer.
See the [canonical contract and automated evidence](../Design/Security_Data_Flows.md#delivered-r07-local-clipboard-preview---2026-10-07); installed-native accessibility/privacy qualification remains separate.

### Return to an open question window

To bring an open question window back to the front, use
[`open pending question <session-id> <task-id>`](commands.md#focus-the-exact-pending-native-question).
Both IDs must match the original currently host-owned wait and its still-open
native window. This command preserves unsaved answers and never reloads source
content, selects a session or resurrects a closed/historical question.
`pending question help` is constant syntax, not a list of questions or IDs.
Navigation status is separate; answer or cancel only through the existing
explicit controls.

Choose **Documentation**, select a guide page, then **Open details** to read
that exact page in a separate native window. Its host-owned title, provenance,
revision, digest and sensitivity stay outside the document. Opening the same
page again activates its existing viewer; it does not regenerate the page or
silently replace an older revision.

Use the native Rendered/Source and search controls to inspect the complete
admitted item. Native headings and code are styled; emphasis is plain text,
and tables, images, HTML and diagrams use labelled exact-source fallback.
Use **Continuous text** for cross-block selection/search. **Ctrl+F** finds,
**F3** / **Shift+F3** navigates matches, **Ctrl+U** switches source, and
**Escape** closes only the viewer. **Ctrl+A** selects current continuous
content. **Copy selection** / **Ctrl+C** copies just the selected nonempty
range after the same access/disclosure checks; cut/paste are unavailable.
**Copy exact source** deliberately copies Unicode plain text
with the original Markdown, whitespace and line breaks. It is not rich HTML
copy. Copying discloses the text to other applications and possibly clipboard
history/sync. No page can initiate copy, fetch images, follow external links,
approve an operation or capture model context.

With one Details surface focused, say the configured assistant name followed by **copy details all**, **copy details source**, or **copy details selection**. Selection copy requires a nonempty selection in Continuous text or Exact source.
Kora reviews the representation, character count, whether sanitized formatting is included, and that other applications can read the clipboard; it never speaks the copied content ([copy grammar](../src/Kora.Core/Context/DetailCopyVoiceCommand.cs)).

After that readback, separately say **confirm details copy** or **cancel details copy** within 60 seconds. Generic **yes** is not confirmation. The existing one-reply microphone preference applies. Changed focus, selection, view, privacy, ownership or call policy retires the review ([voice review](../src/Kora.Application/ViewModels/MainViewModel.DetailCopyVoice.cs)).
Protected calls require spoken approvals and permitted speech. Current-response and passive retained-conversation Details still grant no clipboard authority ([native copy boundary](../src/Kora/DetailWindowController.cs)).

When the separately qualified pipe-table profile is available, Details exposes
bounded read-only native tables to accessibility as tables. Use arrow keys for
header/cell navigation, Home/End across a row and Ctrl+Home/End for the first
header/last cell. Cells name the exact header, row/column and complete value;
empty cells remain explicit. Source and Find still address the same immutable
result. Tables do not enable editing, automatic copy, model input or network.
The subset permits one header row, at most 32 total rows and 8 columns per table,
128 cells across the document and 2,048 UTF-8 bytes per semantic cell, without
merged/spanning cells. Unsupported/oversize tables retain labelled complete-source fallback. The profile
remains unavailable by default; automated tests do not qualify installed
screen readers, DPI or high contrast
([supported subset and evidence](../Design/Information_Display.md#document-local-heading-and-final-table-interaction)).

The native-text-v1 source limit is **256 KiB UTF-8**, with **512 blocks**,
**4,096 nodes**, **32 nesting levels**, and **8 open viewers**. Unsupported
content, missing rendering or structural limits show labelled exact-source
fallback; oversized/invalid input reports rejection without truncating it.
Search accepts at most **256 characters**. Closing/hiding details is
presentation only; it does not stop work, finish a session or delete source.
Privacy closure clears and closes details rather than restoring them on unlock.

This is an embedded-document reader, not durable conversation history or
general response routing. Full conversation/history, verbal detail offers, rich HTML,
diagrams, export and full script/diff review remain planned. Native visual and
assistive-technology trials remain pending.

Closing Settings, Documentation, details, or the visual response closes or hides only
that surface. Kora remains available in the background until you choose
**Exit Kora** or use the supported exit command.

## Launching another build and returning

Installed and developer builds share a SID-scoped ownership domain. Ownership
is checked before application services, migration, tray or audio initialization.
A Release launch activates the existing owner, even for a different version or
Debug build, and exits after acknowledgement. It never requests a takeover.
A Debug launch activates the same build. Neither forwards task
arguments. An unreachable, incompatible or unverifiable owner is a blocker,
not permission to run a second assistant.

A different Debug build remains a waiting candidate without microphone, model,
network work or a second assistant tray. The original presents a native
question with independently verified build/content and process identities.
Decline, expiry, lock or candidate death leaves ownership unchanged. Current
setup/reasoning/provider work must finish before handoff; it is not silently
killed. Approved transfer waits for actual desktop/service/audio quiescence.

After a safely released replacement exits, the original process acts only as a
native lifecycle supervisor and offers an explicit return. It has no assistant,
speech or capture services. Accept revalidates the exact original bytes and
normal ownership/readiness; decline or dismissal never restarts automatically.
Release retains the strict unclean-owner blocker after an unverified exit.
Debug-only automatic recovery can proceed on an explicit launch when its
versioned recovery record proves the previous owner is dead and no external work
remains. Legacy markers without that record, unknown process lifetime and
uncertain external work still block recovery. Process death alone is not proof of
worker quiescence. Follow the native blocker rather than deleting files without
checking interrupted work. Recovery never replays tasks or automatically
relaunches Kora. An older owner without activation-only protocol support reports
an error instead of a Release takeover.

Developer builds use `%LOCALAPPDATA%\Kora\Development`, separate from installed
release data and microphone consent. Handoff does not transfer consent,
approvals, tasks or audio.

The bounded 2026-10-05 interactive trial verified same-build Release x64
activation, Debug x64 decline, accepted Debug/Release takeover and
exact-original Release return with one active tray/UI throughout. Exit during
active speech also completed cleanly after asynchronous provider shutdown was
made independent of Avalonia's retired UI context. Active-work refusal,
expiry, candidate death, lock during approval and crash recovery remain
unverified. A framework-dependent Release x86 candidate was blocked before
handoff because the x86 .NET Desktop Runtime was not installed; installer
acceptance must provision and verify that dependency before cross-architecture
takeover/return can close.

## Themes

Kora supports:

- **System** - follows Windows and changes while Kora is running;
- **Light**; and
- **Dark**.

The selected theme applies to Kora-owned visual surfaces, including this
Documentation window. Light and Dark are explicit overrides and do not change
the Windows system theme.

## Assistant identity

Renaming Kora changes visible and spoken assistant identity immediately:

- presence, response, and Settings titles;
- tray labels and tooltip;
- command prefix and recognition grammar;
- responses; and
- voice preview.

The program identity stays fixed as Kora. The executable remains `Kora.exe`.
