# Window and application task commands

These commands follow the rules in [Voice and typed commands](commands.md): type them without the assistant name, or hold **Push to talk** and say them after your configured name. Phrases are exact; a similar sentence may not match.

## Window and application tasks

**Review PowerShell setup for built-in skills**

Say `open skill runtime setup` after the current assistant name, or type it, to open **Settings > Readiness** at the PowerShell card. `open skill runtime setup for lock`, `open skill runtime setup for shutdown` and `open skill runtime setup for restart` do the same: the built-in skills share one PowerShell registration. Opening only navigates: it does not check, prepare, verify, forget registration, create a grant or run a skill ([navigation owner](../src/Kora/CustomizationSkillReviewNavigation.cs), [exact phrases](../src/Kora.Application/Skills/SkillReviewCommand.cs)).

Open **Settings > Readiness**. With that page shown, say these exact phrases after the current assistant name, or type them. The same actions are in the PowerShell card's actions menu:

- `inspect skill runtime`
- `review skill runtime prepare`
- `review skill runtime verify`
- `review skill runtime forget`
- `confirm skill runtime setup`
- `cancel skill runtime setup`

Inspection changes no registration. Review prepares one exact five-minute plan; spoken review requires complete permitted playback of the operation, registration-only disclosure and exact inventory/device digests. Forget warns that fixed bundled actions become unavailable until Prepare is reviewed and approved again ([review plan](../src/Kora.Windows/Skills/RuntimeSetup/BundledRuntimeSetupPlan.cs)).

Separately confirm, or choose **Approve exact registration operation** on the PowerShell card. Voice confirmation of a review started on screen first speaks the complete exact readback. **Decline** and cancellation join owned I/O. A hidden or closed Readiness page refuses selection; privacy, ownership, name, call-policy, inventory, device and expiry changes refuse stale confirmation ([card owner](../src/Kora/BundledRuntimeSetup/BundledRuntimeSetupCard.cs)).

Protected calls require the existing spoken-approval setting ([command admission](../src/Kora.Application/ViewModels/MainViewModel.SkillRuntimeSetupVoice.cs)).

This changes only the device-local Kora registration. It never downloads, installs, executes or removes runtime files, creates a package grant or confirms a fixed action. Voice retains `VoiceCommand` audit attribution; plan application remains single-use in its original host request ([authoritative setup](../src/Kora.Windows/Skills/RuntimeSetup/WindowsBundledRuntimeSetup.cs)).

**Revoke one inspected exact grant by voice**

Open **Permissions**, select exactly one active exact operation grant and
choose **Inspect**. Say **Kora, grant revocation review** to hear that inspected
record's identity, action, destination binding, holder, scope and lifetime.
Separately say **Kora, grant revocation confirm** to revoke only that unchanged
record, or **Kora, grant revocation cancel** to discard the spoken review
([review owner](../src/Kora.Application/Interaction/ExactGrantsViewModel.cs)).

Complete permitted speech playback is required. A changed selection, record,
control generation, privacy or owner retires confirmation. Protected calls
require the existing spoken-approval setting. The typed audit retains the voice
channel; revocation denies future consumes, not already-running effects
([voice admission](../src/Kora.Application/ViewModels/MainViewModel.GrantVoice.cs),
[authoritative store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ExactGrants.cs)).

**Revoke a selected exact grant batch by voice**

In **Permissions**, select the exact rows to revoke. Say **Kora, grant batch revocation review**. Kora previews the complete frozen selection and speaks its count, scope counts and action kinds, never grant identifiers, paths, servers or resources. Separately say **Kora, grant batch revocation confirm**, or **Kora, grant batch revocation cancel** ([batch review](../src/Kora.Application/Interaction/ExactGrantsViewModel.cs)).

**Remove script file-access rules**

This workflow is implemented but unavailable until contained scripts can create
real rules. Select one file-access row in the open private Permissions view and say
**Kora, file access rule removal review**. For several selected file-access rows,
say **Kora, file access rule batch removal review**. Kora reads the complete frozen
numbered set's count, access kinds, effects and coverage, never paths or script
names. Separately say the same command with **confirm** or **cancel** instead of
**review**. Any changed or ended member refuses the entire removal with none removed.
The separate file-access review/confirm/cancel buttons use the same workflow;
either user channel can answer the other channel's review, with permitted spoken
readback before a voice confirmation. Mixed grant types are refused. Existing
single-rule Remove and Narrow controls are unchanged.

Voice may review a natively previewed batch; a click may confirm a voice-reviewed batch. A voice confirm without a completed spoken review first reads the batch back and still requires a separate confirm. The answer's channel is recorded; model and invoked input cannot answer ([decision admission](../src/Kora.Application/Interaction/ExactGrantControlAdmission.cs)).

Complete permitted playback, unchanged selection and current privacy, ownership and call admission remain required. The reviewed-or-Approve-all rule and its automatic-control audit remain in force. A changed record rejects the entire transaction: none of the batch is revoked. One batch decision audit retains every grant outcome; running effects are not stopped or rolled back ([voice policy](../src/Kora.Application/ViewModels/MainViewModel.GrantVoice.cs), [atomic store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ExactGrants.cs)).

**Read the inspected grant's history by voice**

Open **Permissions**, select one exact grant and choose **Inspect**. Say `grant history read` after the current assistant name to read its first history page with the filters currently set. Say `grant history next` to read the next page of that same snapshot ([history owner](../src/Kora.Application/Interaction/ExactGrantsViewModel.History.cs)).

Kora speaks each entry's time, recorded outcome and scope kind, plus the number of entries and whether more history remains. Full details stay on screen; resource content, paths, addresses, request text and long identifiers are not spoken.

Retained history is not proof of execution or complete use history ([spoken route](../src/Kora.Application/ViewModels/MainViewModel.GrantVoice.cs)).

Reading changes no permissions and clears revocation reviews; no confirmation is needed. Speech permission, current name, private-view ownership, control revision and call policy still apply. A changed filter requires a fresh first-page read. To switch between voice and on-screen paging, read the first page again in that channel ([read admission](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ExactGrantHistory.cs)).

### Retrieve an explicit web page

Say or type:

- `get web page https://example.com/page`

This is an original-user request for that exact absolute HTTP or HTTPS address.
Kora retrieves only public-network UTF-8 plain text or HTML, follows at most
five redirects, and rechecks DNS and authorization for every redirect. It does
not send cookies, ambient credentials, proxy credentials, referrers, or a model
conversation. HTML is returned as bounded normalized text; scripts, styles,
markup and external resources are not executed or loaded.

Cancellation prevents later connections and suppresses late results even if a
transport or body read ignores its token. Kora waits for the owned response to
be released before reporting a terminal result, and rechecks address authority
before returning successful text. A response-release failure is a retrieval
failure, never a successful result; retry requires a fresh explicit request.

After success, select **Open exact web-result details** in the actual response. This opens the same immutable, volatile native plain-text result, not the website. Search, exact source, reopen and close perform no additional network request or navigation.
The viewer shares the existing eight-window limit and private copy requires explicit disclosure confirmation.

Complete source provenance shows requested/final addresses, media type, redirect count, retrieval time, truncation and the SHA-256 of **exact returned normalized text**, not original HTML or current server content.
Limits are 256 KiB raw content / 60 KiB normalized text / 64 KiB serialized tool result; complete native source including metadata is bounded to 256 KiB UTF-8 with explicit failure, not further truncation. Empty successful text stays empty.

Only the current result is retained in memory. A later response, dismiss/response close, cancellation, privacy/ownership/call/control change or disposal retires its reference and viewer/copy access; an old button never selects a newer page.
Closing details alone changes only presentation and allows reopening while that source is still current. No page content is saved, spoken, captioned, logged, exported or sent to a model.

This explicit command remains separate from
[ordinary Submit's fresh-page model tool](tools-and-built-in-skills.md#retrieve-and-summarize-one-public-page-through-submit), `network.get_web_page`.
That route binds exact page permission and current-turn use to the selected
admitted Ollama or Claude profile; it does not reuse this command's retained
LocalOnly text or change its result lifetime
([fresh owner](../src/Kora.Application/Network/ConversationWebPageTool.cs),
[binding](../src/Kora.Core/Tools/ConversationResourceResultUse.cs)).

### Open the existing New request composer

- Typed: **open new request**, optionally prefixed by the current assistant name.
- Activated voice: **Kora, open new request**, replacing Kora with the configured name.

This is navigation into the existing [singleton native composer](sessions-window.md#new-request-with-a-fresh-session), not a new conversation or submission. Reopening preserves its exact memory, reviews, held state and active operation; it never selects a target, transfers text, saves, submits, resumes work or renews session activity ([controller](../src/Kora/NewRequestWindowController.cs)).

Use the exact phrase without punctuation or trailing arguments. Malformed reserved input does not become a question answer or model request. A conflicting assistant name such as **New Request** requires explicit renaming ([parser](../src/Kora.Core/Commands/NewRequestOpenCommand.cs), [admission](../src/Kora.Application/ViewModels/MainViewModel.NewRequest.cs)).

Resolve the current question or approval first. Privacy, ownership, call activation and original-input restrictions apply; stale queued opening is refused. Later Create/Submit require their own native gesture/review. Model-facing opening is unavailable: this event is not a registered model tool ([navigation](../src/Kora.Application/ViewModels/MainViewModel.NewRequest.cs)).

### Inspect existing minimal durable sessions

- **open sessions**

The configured-name prefix is supported. This expands the same primary
[interaction window](sessions-window.md#expand-and-collapse-the-interaction-window) as the tray
and compact response's **Ctrl+Shift+S**. It does not change a pending question
or approval target, create a conversation, resume a session or call a model.
Done/resume are explicit selected-ID native actions, not inferred from words
in history or from selecting a row.
The separate **Session management** workspace offers **Create session** and **Rename
selected ID** with bounded durable names and optimistic revisions. These are
also available through the bounded exact commands below, but not model tools. A name never selects authority,
and the selected window never redirects global commands. Creation grants no
execution permission; rename/browse never resumes or changes approvals.
Native Sessions additionally offers separate
[preview/confirmation for logical disposition](windows-and-tray.md#logical-session-disposition).
It removes addressed live authority rows, not recoverable copies or full
history. No typed/voice `session delete` or model deletion tool is admitted.

### Review one exact session's logical disposition

`review session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` opens the existing private native review for that exact observed identity and revisions. Typed input or voice activated with the **current** assistant name may launch it ([grammar](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs)).

Alternatively, select one conversation in Sessions and say `Kora, review session disposition selected`, using your current assistant name. Kora reads the selected conversation's name before opening its exact preview. No selection, changed selection, closed window or replaced Sessions model refuses the route; names and the current question are never selectors ([selected target](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedTarget.cs)).
Use `confirm session disposition selected` separately for the same open review, with the current assistant name outside an automatic reply window. Both commands also accept original typed input. Changing the selection never substitutes a different target into the open confirmation ([routing](../src/Kora.Application/ViewModels/MainViewModel.SessionDispositionReview.cs)).

The question names the session and warns what you'll lose. Expand **What will be deleted and kept** for the exact ID, label, generation, metadata revision, inventory counts, retained records and exclusions. Opening the preview speaks no private inventory and sends nothing to a model ([shared preview](../src/Kora/SessionsViewModel.cs), [routing](../src/Kora.Application/ViewModels/MainViewModel.SessionDispositionReview.cs)).

Review removes nothing. Choose **Cancel** to keep the conversation. To confirm, choose **Delete session**, or use `confirm session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` matching the already-open preview. Original typed input and current-name activated voice share the same single-use confirmation. Before a spoken confirmation commits, Kora reads the conversation name, every inventory count and the logical scope/exclusions through the speech/privacy policy. Forbidden or interrupted readback refuses the spoken route. Protected calls refuse command confirmation; changes to source, selection, preview, name, consent or private ownership prevent stale execution. Typed confirmation uses the already-displayed review without speech. Audit retains the actual input channel, never relabels voice as native UI, and contains no conversation content. `session delete` and model deletion tools remain unavailable ([one-shot confirmation](../src/Kora.Application/Hosting/SessionWorkspaceService.Disposition.cs)).

Stale generations/revisions, lost private/native ownership, busy or unbound presentation, cancellation and replaced previews require a fresh review. Review navigation preserves unsent input; the command never saves, submits or discards it ([native launch](../src/Kora/SessionsWindowController.cs), [tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.DispositionReview.cs)).

For the combined running-work operation, original typed or current-name activated voice can open `review session stop-and-delete <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` for the already selected exact conversation.
The equivalent `review session stop-and-delete selected` and separate `confirm session stop-and-delete selected` use the same bound Sessions selection and name readback; GUID forms remain available ([grammar](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs)).
Separately use **Confirm stop and delete**, or `confirm session stop-and-delete <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` matching that open review. Voice confirmation reads the conversation, full inventory, logical scope and exact unsent input before stopping anything, under the same speech/privacy and protected-call fences. Independent explicit Stop remains separate ([grammar](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs), [native route](../src/Kora/SessionsViewModel.StopAndDelete.cs)).

The compound review shows the readable target, exact unsent/pending input and retained-data impact.
Confirmation closes new conversation dispatch only for that target, requests its exact cancellation, joins actual owned resources, and revalidates before the existing audited logical disposition. Decline changes nothing.
Expiry, source/control/buffer changes or cancellation prevent delayed deletion; an accepted stop is not rolled back. **Work stopped; not deleted** requires a fresh review.
Unknown deletion commit/readback requires receipt inspection without replay ([operation owner](../src/Kora.Application/Hosting/SessionConversationService.StopAndDelete.cs), [existing transaction](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.Disposition.cs)).

### Mark one retained answer reviewed

In private Sessions, read answer-review metadata, select one retained answer and open its current canonical Details. Then type `mark answer reviewed` or `unmark answer reviewed`, or say the exact phrase after the current assistant name. Voice reads the conversation name and answer sequence before changing only that answer's flag. Forbidden speech, protected calls, changed selection/source/presentation or lost original-input admission refuse the route. No missing answer, newer result or other conversation is substituted.

The existing authoritative mutation and audit preserve `ActivatedVoice` for spoken choices. Native controls are unchanged. After a voice change, **Read again** explicitly refreshes the metadata list; no zero count is inferred. This is not a read receipt, model request, retention renewal or batch operation ([host boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.AnswerReviews.cs), [native selection](../src/Kora/SessionsViewModel.AnswerReviews.cs)).

### Bounded exact-ID session commands

Typed input and **activated** voice share one grammar, with the configured
assistant-name prefix supported. Use **session help** for the full syntax:

- `session list [after <exact-id>] [limit <1-50>]` - Active/Done IDs, names, authorization generations and metadata revisions
- `session status <exact-id>` - Exact authority and optional durable name; not inferred runtime progress
- `session inspect <exact-id> [tasks|questions] [after <exact-id>] [limit <1-50>]` - A page of existing task IDs/request IDs/states/revisions/origins or question IDs/revisions/states
- `session create "<name>"` - Empty named Active session with a fresh host-owned ID
- `session rename <exact-id> <generation> <metadata-revision> "<name>"` - Rename only, including a Done session
- `session done <exact-id> <generation>` - Guarded idle lifecycle transition; not cancellation or proof of success
- `session resume <exact-id> <generation>` - Explicit Active transition; never reruns work or revives approvals
- `session history <exact-id> [after <generation>:<snapshot>:<sequence>] [limit <1-50>]` - Passive ordered host interaction history with stable exact citations; no control intent or activity extension
- `session get <exact-id> <event-id>` - One exact history event belonging to that session, or explicit unknown; never name lookup or replay
- `session search <exact-id> [after <generation>:<snapshot>:<sequence>:<query-digest>] [limit <1-50>] "<query>"` - Passive lexical search of committed retained fields, exact receipt citations and explicit bounded-scan gaps/omissions

Select one conversation in Sessions to use `session status selected`, `session done selected`, `session resume selected` or `session rename selected "<name>"`. Voice first reads back the conversation name, current state and proposed effect. Done, resume and rename then require a separate exact `confirm session lifecycle` or `cancel session lifecycle` within two minutes; generic yes is not confirmation.
The confirmation rechecks the same selection, generation and metadata revision. Selection, owner, privacy, speech-policy or call changes refuse stale work; no name matching or replacement target is used. Lifecycle changes retain the existing idle-work and pending-question gates, scoped-grant and memory invalidation, and original-channel audit ([selected route](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs)).

`session history selected [next]` and `session search selected "<query>" [next]` show a private numbered page. Use `session get <number>` for one event from that page. Voice reads only the conversation name and a content-free disclosure notice, never history, search queries or retained event contents. Numbers and continuations refuse after selection, metadata, lifecycle or history-head changes; request a fresh first page. Exact GUID forms remain unchanged ([grammar](../src/Kora.Core/Commands/SessionCommand.cs), [private snapshot](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs)).

IDs must be nonempty canonical hyphenated GUIDs. Revisions are unsigned decimal
integers (generation positive, metadata revision zero for absent legacy metadata).
Copy the exact observation; a stale revision fails and requires a fresh request.
Names are NFC single-line Unicode, at most 120 scalars and 480 UTF-8 bytes,
without surrounding whitespace or control/format characters. Names must be
quoted; double an interior quote, e.g. `session create "A ""quoted"" label"`.
No punctuation stripping, name lookup, ordinal/window selection or fuzzy matching
applies to this grammar. Whole input is limited to 1,024 UTF-8 bytes, pages
default to 25/max 50, and the complete structured JSON result is at most 64 KiB.
Overflow fails explicitly rather than truncating. List/inspect cursors are exact IDs, not
saved snapshots; refresh for concurrent changes. History continuations instead
use the returned generation, snapshot ceiling and last sequence, separated by
colons. They remain bound to that exact session and exclude later appends.
Lifecycle changes require a fresh history read. Lifecycle results omit
unobserved metadata; request status to observe it.

Each accepted command has fresh original-user lineage. Except for passive
`history/get/search`, legacy controls retain a durable host control
intent/terminal receipt; reads do not change lifecycle, metadata, question or
grant authority. Existing partitions must be present. Errors are explicit:
refresh after conflict, resolve live/Unknown work or pending questions, or recover
private storage/ownership before a new deliberate request. A receipt failure
after a commit is not rollback; inspect current state before retrying.
The typed Run entry remains available for this deterministic namespace while
bootstrap work is busy; it does not cancel that work. Mutations still pass the
same exact-subject live-work and current host gates, not a new executor lane.

History records only committed host question snapshots/final answers, decision
metadata and task-state receipts. Gaps/current migration baselines, metadata-only,
over-budget unavailable content and disposition-redacted events are explicit.
Bootstrap user/model messages and response bodies are unavailable, not recovered
from logs. A task success is not proof of an external effect. Done histories
are readable; an exact Removed ID returns redacted citations only. This receipt
lane has no composer, model history reasoning, Ask Evidence, broad export, attachment,
queue, scheduler, automatic resume or playback. History does not import volatile
file previews/shared skills or reconstruct captions. See the
[native workflow](windows-and-tray.md#bounded-passive-interaction-history).

The separate [exact-conversation search](#search-one-explicitly-addressed-retained-conversation) and native [selected-conversation search](sessions-window.md#search-one-exact-retained-conversation) search actual retained USER bodies and typed HOST outcomes.
This older `session search` command remains Question/Answer/task receipt `HistorySearch`; it is not implicitly remapped to body search.

Native transcript search additionally accepts optional inclusive observed message Generation (positive Int64) and Revision (1-2) min/max, AND with its existing predicates. Empty means Any; strict decimal input is not trimmed or repaired. This adds no command syntax, routing, submission or hidden body read ([range contract](../src/Kora.Core/Conversation/ConversationRangeFilter.cs)).

Search uses the [shared lexical query rules](../src/Kora.Core/Context/LocalFileRetrievalPolicy.cs): 1-256 UTF-16 characters, at most 512 strict UTF-8 bytes, 1-32 distinct words of at most 64 characters, NFC/invariant case and literal whole-word OR matching. Punctuation separates words, not operators, wildcards or regular expressions. Quotes inside the final quoted query are doubled.

### Search one explicitly addressed retained conversation

Typed input and current-name activated voice share the distinct `conversation search` family:

```text
conversation search <session-id> -- <verbatim query>
conversation search next <session-id>
conversation search cancel <session-id>
Kora, conversation search abcdef12-1234-1234-1234-123456789012 -- café
```

Use a complete nonempty canonical lowercase D-format session GUID, never a name, selected window, partial ID or model-supplied destination. Voice requires the current assistant-name prefix.
The query is everything after the single space following `--`, including any additional leading/trailing spaces, case, quotes, Unicode or later `--`. It is not trimmed or repaired.
The canonical lexical limits above apply; empty/invalid input refuses before body reads, never Browse, a question answer or model fallback.

One original-user action calls the same [canonical search service](../src/Kora.Application/Hosting/SessionConversationService.cs) as native search. Active and retained Done are readable without Resume.
Native Sessions and compact search additionally retain inclusive submitted-date bounds and an observed task-state choice with explicit Any. These AND-compose with the query and role, bind the continuation, and require explicit fresh Search after editing; typed/voice syntax is unchanged ([native search](../src/Kora/SessionsViewModel.ConversationSearch.cs)).
Results are inert chronological original USER messages and separate typed HOST outcomes with exact session/generation/request/task/sequence/revision provenance, not generated snippets.
Each page returns at most 25 messages, scans at most the existing 100-message session bound and preserves the complete serialized 64 KiB limit, counters and source-qualified cursor.

`next` accepts only the same exact session ID, not a caller-supplied cursor or JSON. The host holds one memory-only cursor, original query/channel, private control revision, exact lifecycle/generation/metadata snapshot and original admission, expiring 60 seconds after the first page without renewal.
Zero matches do not imply Browse or unavailable content. Changed source, snapshot, origin, privacy, call revision, voice/name readiness or expiry requires a fresh search. Cancel clears the exact host-held search and cancels its in-flight read.

Search results are visual-only, including in Voice Only mode. No query/body is spoken, captioned, logged, persisted, sent to a model or added to transcript chrome.
No session navigation occurs: unsent buffers, existing legacy saved text, question/approval/voice targets and retention activity remain unchanged ([conversation search](../src/Kora/SessionsViewModel.ConversationSearch.cs)).
There is no draft/history/all-session body search, model descriptor, submission, replay or automatic resume.

Deterministic evidence: [grammar and query bytes](../tests/Kora.Core.UnitTests/Commands/ConversationSearchCommandTests.cs) and [source-bound continuation/cancellation](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.ConversationCommands.cs).
Also see [typed/voice and decision isolation](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ConversationSearch.cs) and [private SQLite/headless dirty-composer checks](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ConversationSearch.cs).
Hardware/provider/wake/acoustic/installed qualification is not enabled or required by this bounded implementation.

#### Search retained assistant answers explicitly

Add `--role ASSISTANT` before the unchanged query separator to search only complete retained `AssistantResponse.Body` text. Omitting the role keeps **All** compatibility: original USER bodies and typed HOST fields only. Named `All`, `USER` and `HOST` roles are also accepted; unknown or numeric roles refuse rather than default ([grammar](../src/Kora.Core/Commands/SessionCommand.ConversationSearch.cs), [field policy](../src/Kora.Core/Conversation/ConversationSearch.cs)).

```text
conversation search <session-id> --role ASSISTANT -- <verbatim query>
Nova, conversation search abcdef12-1234-1234-1234-123456789012 --role ASSISTANT -- café
conversation search next <session-id>
conversation search cancel <session-id>
```

The voice example assumes the current assistant name is **Nova**. Typed/current-name activated voice uses the same exact-session host route. Next keeps the original query, role, source and nonrenewing 60-second expiry; it accepts no replacement role or caller cursor. Cancel releases the host-held continuation and cancels an in-flight read ([command service](../src/Kora.Application/Hosting/ConversationSearchCommandService.cs)).

Results contain complete unchanged inert retained answers, not new generation or implicit model context. Missing assistant output does not fall back to USER/HOST text. Active/Done read admission, full-record validation, complete serialized page bounds and source/privacy revocation still apply. Search neither renews retention nor creates an index, persistence, provider call or replay ([search owner](../src/Kora.Application/Hosting/SessionWorkspaceService.ConversationSearch.cs)).

For Search/Next, complete answer inspection and Cancel/Clear in the existing role selector, see [native assistant search](sessions-window.md#search-retained-assistant-answers). Deterministic coverage includes [grammar/role isolation](../tests/Kora.Core.UnitTests/Conversation/AssistantConversationSearchTests.cs), [continuations/budgets/revocation](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.AssistantSearch.cs) and [private restart/native inspection](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AssistantSearch.cs).

The native receipt-history controls additionally offer exact kind, task state,
decision, question status and answer-channel choices, each with explicit Any.
They AND-compose with the lexical query and bind the continuation digest; changed
choices require fresh Search. This does not add typed/voice predicate syntax.
See [native receipt search](windows-and-tray.md#bounded-passive-interaction-history)
for no-read editing, Clear recovery and passive-only authority boundaries.

The [bounded scan](../src/Kora.Application/Hosting/SessionWorkspaceService.Search.cs) reads only actual retained question/option labels, final answer/choices and typed kind/task-state/decision/question-status fields. Results stay in ascending session-local sequence, not relevance order. Each call scans at most 200 receipts and returns the requested 1-50 complete receipts within 64 KiB, including JSON overhead. A query-bound SHA-256 continuation preserves the original session/generation/ceiling; equivalent normalized term sets may continue, changed terms require a fresh search.

`scanned`, `gaps`, `omittedMatches` and `next` are explicit [result fields](../src/Kora.Core/Storage/SessionHistorySearchPage.cs). Baseline/gap/redacted/unavailable receipts count as gaps; oversized matching receipts are omitted explicitly, not truncated. An empty page with `next` is an incomplete scan, not proof of no matches. Continue until `next` is absent. A fresh search includes later appends. Removed content never matches; Done reads never resume. Query text is volatile and is not stored, logged or sent to a provider. No indexes, schema changes or persistent query cache are added.

The native history page can open immutable **receipt details** for an exact
event belonging to the selected session. This freshly resolves the same
authoritative record as `session get` into the shared native plain-text viewer;
it adds no new typed/voice/model command, artifact persistence or execution
route. Availability/redaction/baseline and provenance remain visible.
Search/source and explicit disclosure-confirmed copy reuse existing viewer
policy. Work/queue/questions, lexical file citations and skill inspections
remain distinct; browsing never extends activity, reprioritizes or resumes.
Privacy closure and pre-deletion retention/disposition retire owned viewers.

Activated voice uses the existing enablement/consent/capture/privacy boundary
and retains its originating channel and observed call/recovery revision through
commit. During protected calls, reads require permitted activation and private
presentation; voice mutations are explicitly unavailable under the existing
workspace clear/unavailable-call gate. Nothing is queued for later. Unknown
ownership/privacy fails closed. Pending bootstrap questions/approvals block
session commands without changing their targets; resolve them explicitly first.

**Exact task controls** use the same typed/activated-voice grammar and limits:

Select one conversation in Sessions, then type or say
`Kora, session inspect selected`, optionally followed by `tasks` or `questions`.
This creates a private numbered task snapshot for that exact selection. Use
`task status <number>` or `task inspect <number>` from that inspection; use the
current assistant-name prefix for voice. Kora reads the conversation name,
task number, kind and state, not the question body or private task contents.
Missing selection, changed metadata, task/question revisions or retired
authority requires a fresh inspection; numbers are not global task identities
([selected task owner](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs)).

`task cancel <number>` only reviews cancellation. It reads back that cancelling
stops the waiting task and its pending question, then requires a separate exact
`confirm task cancel` or `cancel task cancel` within two minutes. With automatic
voice replies enabled, use that exact phrase in the normal reply window;
otherwise include the current assistant-name prefix for a new voice command.
Generic yes, a changed selection/task or a different channel cannot confirm.
Private speech is mandatory for voice; protected calls additionally require
spoken-approval permission. The existing waiting-task restrictions below still
apply. The GUID cancellation form remains immediate, without this new numbered
confirmation step
([numbered review and commit](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs)).

- `task help` - Syntax and availability
- `task status <session-id> <task-id>` - Exact durable state/revision, session generation, source/current-run and pending/terminal question distinctions
- `task inspect <session-id> <task-id>` - The same complete bounded authoritative record, not inferred progress or remaining steps
- `task cancel <session-id> <task-id> <task-revision> <generation> <question-id> <question-revision>` - Atomically cancel only admitted current-run local-version work still waiting before dispatch

Copy exact IDs and all tokens from a fresh inspection. Only the Readiness diagnostic native
local-version question currently admits that wait. Its question is now before
dispatch; cancellation commits the terminal task, revised cancelled question,
target capability revocation and required audit together. It never creates or
consumes a grant, deletes a task, replays work or terminates a worker.
Unknown/foreign IDs, stale/different questions or revisions, expiry, previous
runs, answered/committed/dispatched/Unknown work and lost host authority refuse.
Already terminal work stays terminal; inspect its real outcome. A confirmed
pre-dispatch cancellation is not a claim that an already invoked effect stopped.
A confirmed cancellation claims no effect termination. This safe cancellation is also available during a protected call with private
ownership and eligible original activation; call/recovery revisions still gate
commit. Pending legacy bootstrap questions/approvals remain unchanged.

This is not conversation/transcript persistence, a queue/executor/scheduler,
general effect cancellation, deletion/retention, routing inference, model tools, or a
session-name inference feature. Native selected-ID Create/Rename/Done/resume
continue to use the same host workspace service and guarded storage transaction.

### Show the Kora window
- **show Kora**
- **open Kora**
- **show your window**
- **open your window**
- **show yourself**
- **bring up Kora**

### Hide the Kora window
- **hide Kora**
- **hide your window**
- **hide yourself**
- **close your window**
- **hide the Kora window**

### Exit Kora
- **exit Kora**
- **quit Kora**
- **close the Kora application**
- **close Kora**
- **exit the application**
- **quit the application**

### Restart the Kora application
- **restart Kora**
- **restart your application**
- **restart the app**
- **restart yourself**
- **relaunch Kora**

Closing or hiding the window leaves Kora running; exiting the application
releases the microphone. Application restart is different from restarting
Windows.
