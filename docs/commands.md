# Voice and typed commands

Type a command without the assistant name. For voice, hold **Push to talk** and
use your configured name, for example **Kora, open settings**. Phrases below are
exact: a similar sentence may not match.

If a previous voice input is still closing, Push to talk waits for its cleanup.
Releasing before that completes cancels this gesture without opening the
microphone later. Press again after cleanup to start a new command; listening
permission and preferences are unchanged.

**Push to talk** stays beside Submit. It is available when Kora is not
automatically listening, including when voice is ready but wake listening is
unavailable. During a detected call, a deliberate held press can capture one
command even if call settings pause automatic input. Release closes the
microphone; it does not enable automatic listening or change your call settings.
Consent, Windows microphone access, device readiness and lock/privacy checks
still apply.

In a chat's message box, text that starts with `/` or your assistant name runs
as a command and Kora's reply is kept in that chat; other text is sent to the
conversation. Words inside a message do not become commands.
**AI answers are unavailable in this build**, even after model setup.
Review and editor commands may open useful controls without enabling the
model-dependent operation.

**Find a task:** [open a window](#open-existing-workspace-surfaces),
[conversation input](#unsent-conversation-input-and-legacy-recovery),
[settings](#settings-and-guidance-tasks), [voice and devices](voice-and-audio.md),
[files](#explicit-local-file-preview), [clipboard](#explicit-local-clipboard-preview),
[web pages](#retrieve-an-explicit-web-page), or [reusable guidance](#run-skills-and-artifacts).
Full identifiers are needed only where the exact command syntax asks for them;
use native lists or readable-name routes elsewhere.

## Find a setting

Open **Settings** in the expanded Kora window. Use **Search settings** to match
setting IDs, titles, descriptions or displayed values. Search ignores case;
multiple words must all match. Choose a page or subsection in the hierarchy to
narrow the results, or **All settings** to search everywhere. Clearing the search
restores settings in the selected section. Categories without search matches are
hidden; **All settings** remains available when nothing matches. Clearing search
restores the categories. Filtering preserves unsaved edits and
does not apply settings or start any setup operation.

Choose a setting's cog, then **Copy Setting ID**, to copy just its ID. If the
cog covers several options, choose one ID from that submenu. A collection-valued
setting has its own ID; you do not need to choose an item inside the collection.
Category-only refresh menus have no individual setting ID.

Paste a copied ID into **Search settings** to show just that setting result.
Exact IDs ignore case and surrounding spaces, clear a conflicting category
selection and do not match similarly named IDs or mentions in other descriptions.
Related fields may share one review/save panel, but have distinct IDs; a specific
capture-timing or caption option selects its existing editor without saving it.

In a chat's message box, start with your assistant name, for example `Kora, show setting speech.windows-rate`:

- `show setting speech.windows-rate`
- `show appearance.presence.show`
- `show settings for Reduced motion`
- `view setting reading text size`
- `open setting playback volume`

For activated voice, use the same command after your current assistant name.
These commands open the pane, choose All settings and prefill the search field.
They do not require a model. Existing commands such as `open speech settings`
instead select that page and clear any previous search.
`appearance.presence.show` identifies **Show presence**; the older
`appearance.presence-display` still resolves to that same setting.

When a qualified conversational model with settings navigation is available,
you can also ask "Where can I change how fast you speak?" Kora can open the same
filtered pane. This does not enable unavailable AI answers, bypass model/privacy
admission or give a model access to setting values or permission to change them.

## One source's next capture limits

Use original private typed input or current-name activated voice:

- `source capture limits get "Team notes"` reads saved desired limits and current captured limits without reading source contents.
- `source capture limits lower "Team notes" 8 65536 262144` reviews **file count / original bytes per file / combined original bytes** for only the exact named source.
- `source capture limits reset "Team notes"` reviews removal of that source's override.
- `source capture limits confirm` confirms only the current exact two-minute review.
- `source capture limits cancel` discards the review without writing.

Names must resolve uniquely. All three numbers must be positive and at most **32 / 262144 / 1048576**. Confirmation saves, audits and reads back a numeric preference, not a source capture. Only the next separately reviewed native refresh consumes its immutable tuple and rejects the whole excess source without truncation. Pending/pinned captures, model permissions and other sources remain unchanged. Source selection, field changes, stale inventory/preferences or lost privacy retire confirmation. This is not a model `set` proposal, arbitrary filesystem authority or natural-language numeric guessing. See [source controls and recovery](knowledge-sources.md#lower-the-next-capture-limits-for-one-source).

## Address an exact chat by name

Use `Kora, in Build plan, check the next step` with your current assistant name in a chat's message box or during **Push to talk**. The comma after the chat name is optional, so `Kora in Build plan check the next step` also works ([parser](../src/Kora.Core/Commands/SessionCommand.SpokenNameRoute.cs)).

Names match exactly, including case. Kora resolves the longest unique Active chat name at the start of the addressed request. For chats named **Build** and **Build plan**, the example targets **Build plan**. Duplicate longest names, absent names, incomplete inventory or an empty body refuse without choosing another destination or creating a chat ([resolution](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)).

Review the exact destination, complete message, original channel and 60-second expiry, then separately use `session request confirm` or `session request cancel`. Native confirmation preserves a voice request's original channel; it does not bypass privacy, call, ownership or hosted final-send checks ([review owner](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)).

After the wake word, you can say `in Build plan, check the next step` without repeating the assistant name. Only the current trusted wake capture admits this bare form; typed and push-to-talk input still require the literal assistant-name prefix. Wake bodies not starting with `in ` keep their existing routing. The same exact-name review, separate confirmation, original voice channel and expiry apply. The quoted `session request review "<exact readable name>" -- <original body>` form remains available ([activation boundary](../src/Kora.Application/ViewModels/MainViewModel.SpokenNameWake.cs)).

## Ask once about this request's Details

Use `Kora, ask this conversation with details offer <original message>` (with the current assistant name) in a chat's message box or during deliberate push-to-talk.
Review the unchanged original request and **Offer to open Details once for this request**, then separately confirm.
The equivalent unchecked choice is available in an ordinary foreground original-request review ([review](../src/Kora/SessionRequestReviewPanel.cs)).

If that exact foreground request genuinely completes with eligible full Details, answer the native question with **Yes** or **Not now**.
Typed `yes`/`show it` and `no`/`not now`, or deliberately activated equivalents, target only that exact question.
There is no automatic microphone opening.
The offer expires within 60 seconds; source, selection, input, preference or privacy changes retire it without replay ([owner](../src/Kora.Application/Presentation/DetailsOfferService.cs)).

Existing Offer/LinkOnly preference, manual Details and unsent conversation text remain independent. Answering does not rerun work, change preferences or renew retention. Unavailable answer runtimes remain unavailable; this command does not enable a model ([boundary](../Design/Decision_Register.md#exact-opted-in-details-presentation-question---2026-11-06)).

## Manage customizations

`show customizations`, `show skills`, `show instructions`, `show agents`,
`show MCP servers` and `show prompts` open the shared categorized native window.
Use `show me example instruction`, `edit example skill`,
`add an instruction named example`, `disable example agent`, or
`enable example MCP server` for the corresponding source-qualified workflow.
Activated voice uses the current assistant-name prefix.

`refine this artifact <request>` discusses or proposes changes to the currently
open editable draft only after separate exact local-model disclosure review.
Accepting a proposal does not save or enable it. Native source/component editing,
recoverable User-original writes, disabled-use persistence and availability
limits are described in [Customizations](customizations.md).

## Stop all submitted work

Type `stop all work`, or explicitly activate voice and say
`Kora, stop all work` using your current assistant name. **All Work > Stop all
work…** starts the same operation. The host shows all affected submitted work
across conversations, not merely the overview's loaded page or selection.
Review alone does not stop anything. Confirm separately using the original
input channel, or cancel to release only this review's hold.

After confirmation, pending originals are withdrawn and running originals are
cancelled. Kora waits for actual provider, question, voice and worker completion
and retained terminal readback. Already admitted finite compatibility reads
finish under their existing rules. A stop request is not completion; an uncertain
result says so and must not be treated as all-cancelled.

Kora stays open. Unsent text, editor changes, history and grants remain unchanged;
existing conversation holds still need fresh Resume. This grants no authority
over future requests. A changed review needs fresh confirmation, and an unavailable
native owner reports unavailable. Model suggestions and reusable model grants
cannot authorize this action. `stop` and `stop speaking` keep their prior meanings.

## Inspect session model metrics

Use ordinary **Submit** to ask about one exact conversation's content-free work or observed question expiry. An admitted tool-capable Ollama or Claude profile can request the metadata tool; include another subject's complete exact name or canonical ID in the original input. The host resolves and approves the exact read before observing work, under the session permission level
([operation](../src/Kora.Application/Tools/ConversationMetadataTool.cs), [review](../src/Kora.Application/Tools/ConversationMetadataReview.cs)).

The explicit local-only typed/current-name activated syntax remains
`review session metadata <subject-id> for <caller-id>: <question>`.
Local admission precedes inspection; separate frozen disclosure confirmation
precedes model execution. Unknown local readiness stays unavailable.
See [the complete review and exclusions](model-session-discovery.md#review-one-content-free-session-metadata-answer).

Select a conversation in Sessions or the compact conversation window, then expand **Session metrics**. Opening it reads a fresh observation; **Refresh session metrics** updates it without a model call or network request ([native reader](../src/Kora/SessionsViewModel.Metrics.cs), [session admission](../src/Kora.Application/Hosting/SessionConversationService.Metrics.cs)).

In a chat's message box or by activated voice, start with your assistant name and use `show session metrics`, `show token usage`, `how many tokens have I used in this session?` or `what is my context usage`, for example `Kora, show session metrics`. These require an exact current foreground conversation; otherwise use `session metrics <session-id>`. Existing private, call, question, approval and editor restrictions still apply ([grammar](../src/Kora.Core/Commands/SessionCommand.Metrics.cs), [presentation](../src/Kora.Application/ViewModels/MainViewModel.Metrics.cs)).

Session totals add reported input/output tokens across all models. Separate provider/model rows show their own totals, finished execution counts, elapsed time and latest request context. Context percentages are never added across models. A missing provider report is **not reported**, not zero; partial coverage is labelled. Context means the latest finished request's input, not a live conversation window or guaranteed remaining capacity ([metrics contract](../src/Kora.Core/Dependencies/SessionModelMetrics.cs), [per-model presentation](../src/Kora.Core/Dependencies/ModelUsageSummary.cs)).

With an independently qualified tool-capable model, questions in the conversation can use the read-only `session.get_metrics` tool. It accepts no session identifier and reads only the host-bound current session. Its bounded result includes up to four model rows and explicitly counts omitted rows; session totals still cover every model. The native panel shows all rows. Existing hosted disclosure approval remains required; this feature enables no provider ([host route](../src/Kora.Application/Dependencies/ModelTurnHost.cs), [tool projection](../src/Kora.Tools/Sessions/SessionMetricsGet.cs)).

Usage observations are retained with the conversation and survive restarting Kora. Earlier uninstrumented calls and in-flight/interrupted calls may lack reports; this is not a billing statement. Cost/credits are not reported or estimated. Inspection does not renew activity or retention. Only model identity, counts and timing are recorded, not message bodies or credentials ([ledger](../src/Kora.Application/Dependencies/SessionModelMetricsLedger.cs), [record contract](../src/Kora.Core/Dependencies/SessionModelUsage.cs)).

## Ask what remains in one conversation

Select one conversation in Sessions or the compact conversation view, then choose **What work remains?** The button completes a factual host answer without opening All Work, submitting a message or stopping execution ([native action](../src/Kora/SessionsViewModel.RemainingWork.cs)).

In a chat's message box or by activated voice, start with your assistant name and use `session remaining "<exact readable name>"` or `what work remains in "<exact readable name>"`, for example `Kora, what work remains in "Build"`.
`what do you have left to do in "Build"` is equivalent; quotes delimit the exact case-sensitive name and an embedded quote is doubled ([grammar](../src/Kora.Core/Commands/SessionCommand.RemainingWork.cs)).

Duplicate names produce up to eight numbered, host-bound choices. Use `session remaining choose 2` or `session remaining cancel` on the original channel within 60 seconds.
If the rows cannot be distinguished, cancel and choose the exact native conversation. Nothing uses focus or recent activity to pick a target.
The technical exact-ID route is `session remaining <session-id>` ([resolution](../src/Kora.Application/Hosting/SessionRemainingWorkCommandService.cs)).

The answer separates the durable ledger's source time from the ordinary lane's observation time.
It reports the actual host step when available, submitted FIFO positions, separate manual/recovery/application hold facts, original expiries, pending-question kinds and unresolved Unknown/Interrupted records, with explicit omissions.
It excludes message/question bodies, unsent input and other conversations. No worker is not proof of completion; this is not an atomic global inventory, future-step plan, percentage, ETA or effect claim ([answer projection](../src/Kora.Application/Hosting/SessionRemainingWorkAnswer.cs)).

Done conversations are inspected without Resume. Changed or unavailable sources require a fresh request, not an empty/all-complete answer or automatic retry.
A question, approval, editor, dictation or protected-call/private/channel restriction can refuse or retire the answer.
The complete timed answer remains visual; a bounded factual spoken summary follows normal speech policy. The existing untargeted `status` and `what do you have left to do` commands remain setup status, not this conversation answer ([query](../src/Kora.Application/Hosting/SessionConversationService.RemainingWork.cs), [presentation admission](../src/Kora.Application/ViewModels/MainViewModel.RemainingWork.cs)).

## Pause one ordinary conversation's dispatch

Use the [ordinary dispatch controls](windows-and-tray.md#ordinary-conversation-dispatch-hold)
for one exact existing Active conversation:

```text
session dispatch status <session-id>
session dispatch pause <session-id>
session dispatch resume <session-id>
```

Activated voice requires the current assistant-name prefix, for example
`Kora, session dispatch pause <session-id>`. No model is needed. Native
**Refresh submitted work > Pause ordinary dispatch / Release manual dispatch
hold** performs the same operation. A turn already dispatching or running
continues unchanged; pending requests are neither cancelled nor discarded.
Original FIFO and source/context authorization expiry remain in force.
Resume clears only the deliberate manual hold; failure/cancellation recovery
has its separate **Resume held dispatch** control. Neither is action approval,
authority renewal, replay, Resume Done or a new conversation.
The [command owner](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)
revalidates original input/channel and exact host-owned target before changing
the lane. Current questions, approvals and editor/dictation handling retain
precedence. The retired public diagnostic queue controls still refuse
pause/resume/reorder/settings; this adds no global scheduler or configuration.

## Invoke one registered agent by readable name

To refine an inert owned original instead of invoking it, use **agent author inspect example**,
choose native **Edit existing original**, then **agent author describe Make the guidance shorter.**
and **agent author ask** (exact typed or current-name activated voice). Only inspected tool-free/reference-free native v1
originals support this local two-field proposal. Review disclosure and complete source comparison; adoption is memory-only.
Then independently review and confirm **Save existing original** natively. No invocation, activation, tools or grants follow.
See [owned-original refinement and separate save](agent-profile-authoring.md#edit-the-same-existing-original).

Type `agent invoke "Exact readable name" <original task>`, or use the current
assistant-name prefix for activated voice, for example
`Kora, agent invoke "Planning helper" Explain the next step.`
The double quotes delimit one literal, case-sensitive registered agent name.
The task after the separating space is preserved exactly; it is not another
command, source path or approval.

Select one existing Active conversation from the native readable list, or use
`agent conversation <displayed conversation name>`. Then use
`agent review invocation` to read and review the exact current source, original
task, conversation and original channel. Any declared reference reads retain
their separate consent. Finally use **Consent to this exact bounded invocation**
or `agent confirm invocation`. Review does not run a model. One confirmed bounded
run retains its genuine answer or explicit terminal failure in that exact
conversation. `agent stop` closes authority and joins owned work.

Missing, duplicate, disabled, changed or deleted sources refuse without another
agent, last-good revision or ordinary-model fallback. Names are never technical
IDs. The source and task are fixed for this command; changing either requires a
fresh command and review. Voice-origin input keeps its original channel through
native review and confirmation; existing voice/privacy/call/ownership admission
can still expire it. No model/definition text can invoke this original-user route.
See the [complete governed interaction and availability](tools-and-built-in-skills.md#invoke-a-registered-agent-by-readable-name).

## Prepare an exact Evidence trace filter

Type `prepare evidence trace 0123456789abcdef0123456789abcdef`, or use the
current assistant-name prefix for activated voice, for example
`Kora, prepare evidence trace 0123456789abcdef0123456789abcdef`.
The trace value must be exactly 32 lowercase ASCII hexadecimal characters and
not all zero. It is not a GUID, span ID, traceparent header, URI or link.
There is no trimming, case folding, punctuation repair or inferred context
([exact parser](../src/Kora.Core/Commands/EvidenceTraceCommand.cs)).

This opens/focuses the **same native Evidence window** and prepares only
**Trace correlation filter**, with exact native value and focus confirmation.
**All other filters and the selected source remain unchanged and AND-composed**,
even if they restrict or conflict with the trace. A new window keeps its usual
defaults. Old rows, Details/selection, Find, actions and next-page cursors retire,
including a pending page; preparation does not search, scan, read or count.
Click **Search / refresh** separately to query the existing bounded retained
reader. **Next page** remains a separate action over that exact snapshot.

`evidence trace help` returns constant syntax/disclosure only; it reads no
current trace, source, metadata or evidence. Malformed reserved commands do not
answer pending questions or fall through to a model. Missing/stale native
binding, original private/owner/input/call/voice admission or failed focus means
explicit unavailable, never an unfiltered/latest/source fallback.

Trace correlation is untrusted diagnostic data, not Kora session/task/user
identity, ownership, permission, approval or authority. Preparation cannot select
an authoritative audit source, promote diagnostics to audit, set activity parents,
baggage or host context, copy/export/persist, renew session activity, capture a
source, run retention maintenance or contact a model/provider/network.
See the [Evidence guide](privacy-safety-and-logs.md#read-only-evidence-inspection)
and [native contract](../Design/Information_Display.md#exact-native-evidence-trace-preparation).

## Open an exact Settings tab

Use one complete case-insensitive phrase below, optionally prefixed by the current assistant name when typed. Activated voice requires that current-name prefix. Outer spaces are accepted; punctuation, extra words, control characters and input over 256 characters are not ([exact grammar](../src/Kora.Application/Configuration/SettingsSectionCommand.cs)).

| Exact phrase | Existing tab |
| --- | --- |
| `open appearance settings` | Appearance |
| `open speech settings`, `open audio settings`, `open microphone settings` | Speech & audio |
| `open response settings` | Responses |
| `open session settings` | Sessions |
| `open call settings` | Calls |

These routes open/activate the same singleton Settings window and select a named native tab, retaining unsaved state. Generic `open settings`, setup/readiness and voice recovery remain separate existing routes ([native controller](../src/Kora/SettingsWindowController.cs), [tab selection](../src/Kora/SettingsWindow.axaml.cs)).

Navigation never chooses a microphone or endpoint, changes Windows defaults, starts listening/capture, grants permission, refreshes providers/network, saves a setting or confirms an action.
Calls is not manual-call activation; Responses does not restore retired/private content. Native visibility/lifetime observation remains authoritative ([navigation admission](../src/Kora.Application/ViewModels/MainViewModel.SettingsSectionNavigation.cs), [native tests](../tests/Kora.Windows.IntegrationTests/SettingsSectionNavigationTests.cs)).

Malformed reserved section requests clarify in the transcript before model/question/approval routing. Pending questions, approvals and security previews are not answered or replaced.
Missing/revoked/disposed presenters and stale original host, privacy, ownership or voice generations report unavailable, never a default page or success fallback ([routing](../src/Kora.Application/ViewModels/MainViewModel.cs), [deterministic tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.SettingsSectionNavigation.cs)).

## Open existing workspace surfaces

### Open a conversation by its readable name

Use `open conversation "Exact readable name"` or `read conversation "Exact readable name"`.
Activated voice requires the current assistant-name prefix, for example
`Kora, open conversation "Planning"`. Names are literal, case-sensitive NFC
names, not technical IDs; quotation marks inside a name are not supported by
this command.

Kora searches one bounded permitted metadata page and shows exact numbered
choices with their Active/Done labels. Nothing is selected by default, even
for one match. Select one choice and separately activate **Open this exact
conversation**. The existing interaction window then shows that conversation's
real retained history. This does not send a request, call a model, resume Done
work or grant permission.

Other conversations' unsent input remains in memory, never autosaved. An
already-open unchanged history page keeps its reading snapshot. Cancel, expiry
(60 seconds), input replacement, private/control changes, or changed/deleted
session metadata retire the choice; late confirmation cannot substitute a
different conversation. Questions, approvals, reviews and dictation cannot lend
their input authority to this command. A missing match never creates New or
opens the foreground conversation as a fallback. Further metadata-search pages
remain available in Sessions when the bounded lookup has more results.

| Exact typed phrase | Existing native surface |
|---|---|
| `open all work` | Bounded All work / attention overview |
| `open compact conversation`, `collapse conversation` | Original compact interaction in the primary response window; shared session selection/input remain intact |
| `open sessions`, `show sessions`, `show me the current sessions`, `expand conversation` | Expand that same window into a bounded session list and selected conversation/activity |
| `select the top session`, `select the first session`, `select the third session`, `select the last session` | Select one exact row from the displayed session page; first through twenty-fifth supported |
| `show me the detailed results`, `show detailed results`, `show details` | Accept the exact current-response details offer, or open the selected session's eligible last detail / native chooser |
| `hide details` | Hide Details without closing the conversation or discarding input |
| `show contents`, `view contents`, `show the contents` | Open the read-only files of the most recent open skill, agent, bundled package, instruction or prompt review beside the conversation, with a file tree for multi-file items. Viewing is not approval; the review keeps its own confirmation |
| `show session logs`, `show session audit` | Explicit bounded diagnostic-log / typed committed-audit query for the selected session; original typed or activated-voice input |

Generic Details phrases accept the current response only while its exact offer
is pending. After **Not now**, or in **Link only**, they retain the selected
session route; an older current response does not override that selection.
Use `open current response details` to request that exact current response
manually, independently of the offer preference.

Activated voice requires the current available assistant name, for example `Kora, open all work`. Renaming replaces that prefix in the recognition grammar.
These phrases accept no extra words, body queries or trailing punctuation; malformed reserved navigation input is refused, not sent to a model.

Opening activates the same controller/window as tray and UI. It does not create/select/resume a session, discard a dirty buffer, reload a saved draft, submit work, answer a question or confirm an approval.
No selection means no conversation target, not a new conversation. Expanded Sessions
loads a bounded metadata page when none is present, initially filtered to Active.
It never loads conversation bodies automatically. All work opening still reads
nothing and remains a bounded observer, not an atomic global snapshot or all-clear.

Ordinal selection requires the session list to remain presented. Top/first is
position one; Last is the last item on the loaded page, not in the whole catalogue
or scroll viewport. Background work does not reorder it. Changed/retired pages,
privacy/ownership changes and out-of-range positions refuse rather than selecting
a replacement. Selection preserves unsent input and never resumes a Done session.
Use the named composer for explicitly addressed messages. Untargeted requests use
[reviewed local relatedness](session-routing.md): one permitted metadata page,
local tools-free inference when qualified, exact destination acknowledgment and
separate original-request submission in both modes. Navigation commands do not
disclose the session list to a model.
See [expanded interaction](windows-and-tray.md#expand-and-collapse-the-interaction-window).

Native composition and original/current private ownership, input, call/privacy epochs and compact source must remain admitted through queued opening; otherwise initiate a fresh command. Protected calls refuse these routes.
Model navigation is explicitly unavailable: these window-focus actions are not added to bootstrap or the six read-only model descriptors.
See [native windows](windows-and-tray.md#workspace-surface-navigation) and the [deterministic evidence](../Design/UI_Workspace_And_Windows.md#workspace-surface-command-evidence).

Details reuse the expanded window with a resizable persistent conversation beside
the reader. Exact message/result links never substitute the newest result or run
the task again. With no eligible selected-session details, Show is disabled and
the command explains recovery. Log/audit commands preserve original typed or activated-voice
ownership, never relabel voice as UI. For `Kora, show session logs`, Kora first reads back the selected session and the display-only operation through the speech/privacy policy; forbidden or interrupted readback refuses the route. Log contents are never spoken. Protected calls refuse, and changed selection, input or ownership retires the read before disclosure ([admission](../src/Kora/SessionsWindowController.cs), [query currentness](../src/Kora/SessionsViewModel.Details.cs)). Result links recheck
their original sources; they do not broaden session scope, replay a query or grant
clipboard/model/approval authority.
See [Details controls](windows-and-tray.md#details-beside-the-conversation)
and [brief/full answers](responses-and-calls.md#brief-answers-and-full-details).

## Focus the exact pending native question

Use `open pending question <session-id> <task-id>` with two nonempty canonical
lowercase D-format GUIDs. Typed input may use the current assistant-name prefix;
activated voice requires it. `pending question help` shows constant syntax only,
without reading a question or revealing current IDs.

This focuses only the **same already-open native question window** for the exact
currently host-owned admitted wait matching both IDs. The current production
host owns at most one local-version question; Sessions and All work question
metadata cannot select, recover or create another presenter. Missing, closed,
expired, answered, cancelled, stale, foreign or uncertain targets explicitly
report unavailable. There is no latest-question fallback or historical recovery.

Navigation preserves question/options, saved and unsaved answers, original
expiry, revision and session generation. It does not answer, approve, cancel,
resume, replay, submit work, select a session, replace a dirty composer, read
question bodies from storage, refresh the source, speak or copy. Answer separately
through the existing native one-shot controls. Protected calls refuse focus.
Malformed reserved commands are refused before question-answer/model routing.
The separate navigation status does not replace the transcript, current response,
question status or security preview.

## Read the exact selected retained assistant answer

Use `read selected answer`, optionally with the current assistant-name prefix when typed, or `Kora, read selected answer` through activated voice. First explicitly select a retained ASSISTANT answer in the open Sessions or compact conversation ([exact reserved grammar](../src/Kora.Application/Voice/ResponseReadCommand.cs)).

Missing/stale selection clarifies without using the current response or sending anything to a model. It uses the same one-shot operation as **Read selected ASSISTANT answer once** ([workflow and source checks](../src/Kora.Application/Hosting/SessionAnswerReadWorkflow.cs)).

It does not read USER text, drafts, questions or HOST/audit status, change speech settings, shorten an over-cap answer or bypass Text only/protected calls. Cancel, close or source/channel retirement prevents queued replay ([playback guide](responses-and-calls.md#read-one-retained-assistant-answer)).

## Unsent conversation input and legacy recovery

Sessions are ongoing topic conversations with Active/Done lifecycle. Unsent input stays separately in memory for each exact session while switching topics; Sessions and compact views share the same buffer. There is no ordinary draft Save/Reload/Clear, catalogue, search or saved-buffer comparison workflow ([session buffers](../src/Kora/SessionsViewModel.Unsent.cs)).

After selecting an exact session, **Recover existing legacy text into empty input** reads only that session's existing saved text, independently of ordinary conversation reads. It cannot overwrite nonempty unsent input, write/remove legacy data, submit or renew activity ([admission](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs)).

Legacy data retains existing privacy/retention; no silent migration or purge occurs. Missing or unavailable legacy text leaves history and unsent input unchanged ([regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Unsent.cs)).

Explicit discard and closing the last view/application protect nonempty unsent input with Discard/Cancel, not Save-as-document. Switching topics preserves text without prompting. Privacy/ownership/session retirement clears affected volatile text without saving ([owner](../src/Kora/SessionsPresentationOwner.cs)).

Voice and typed input use the same exact built-in phrases, which always take
precedence. Voice input may use the configured assistant name as a prefix.
Punctuation and capitalization do not matter for built-in phrases. Free-form
requests use the [session conversation route](windows-and-tray.md). Requests
that do not enter that route are rejected immediately; nothing is sent to a
model ([host routing](../src/Kora.Application/ViewModels/MainViewModel.cs)).
The alternatives below are explicit phrases, not fuzzy matching: additional
words beyond the phrase do not trigger a built-in action.

If the assistant is renamed, you can use either the configured name or Kora
as the prefix. Any other previous name is not retained as a hidden alias.

For the full design-defined catalogue, including capabilities not yet shipped,
see [Tools and built-in skills: current and planned](tools-and-built-in-skills.md).
The exact phrases on this page remain the current-release command reference.

Provider-neutral host controls add no new command or qualified model tool loop.
Existing bootstrap reasoning and unavailable messages remain unchanged;
hosted inference is not enabled by this host-only foundation.
Device-local initial provider mode settings are delivered separately below.
Clipboard and file preview/search commands still perform no model submission.

The separate native [exact-session composer](windows-and-tray.md#exact-session-conversation-and-composer)
retains deliberately submitted original user messages and unavailable HOST/task
outcomes through configured provider-neutral admission. It is not a new typed/
voice command, question reply, approval, fixed-read queue profile, model tool or
bootstrap fallback. Draft saves are explicit; reading/restoring never submits.

## Dismiss or inspect the exact current response

Use `dismiss current response`, `open current response details`, or `current response help`.
Typed input accepts the optional current assistant name. Activated voice requires
that current name, for example `Kora, open current response details`. Extra words,
sources, controls and incomplete forms are refused, not sent to a model.

These commands share the compact window's **Dismiss** and **Current response
details** native controllers. They capture the original ordinary response before
command feedback, never choose a later response, and report success only after
the native window acknowledges hiding or opening that exact revision.
Details contain only that ordinary response's title and body as inert native text;
this route does not copy content or open web, clipboard, file or retained sources.

Questions, approvals, security previews, protected calls, missing/hidden/replaced
responses and revoked privacy, input or ownership are refused without cancelling
or replacing a pending decision. A queued action is rechecked through native
completion. Dismissal, replacement, timeout, privacy closure and disposal retire
current-response details; recovery never resurrects them.
There is no per-response pin/unpin, preference write, model or speech action.
Uncomposed native hosts report unavailable; this does not qualify a model route.

## Exact current-sentence captions and dismissal delay

Type `show the current sentence`, or say `Kora, show the current sentence`
using your current assistant name. This saves **CurrentSentence** through the
same native speech-text setting; actual sentence captions remain unavailable
without qualified playback alignment. It never estimates progress or replays text.

`keep speech text visible for ten seconds` saves the exact **10-second**
post-completion dismissal delay. Use canonical numerals 0-30 or English number
words zero through thirty, with `one second` / `1 second` and `seconds` otherwise.
Twenty-one through twenty-nine accept one hyphen or one space (`twenty one`).
Whole commands only: no extra clauses, negatives, fractions, fuzzy values or
clamping. The current-name prefix is optional for typed input; activated voice
keeps its existing channel/privacy/call gates. Native inspect/save/reset remain
equivalent, and neither command enables a provider, speaks, or invokes a model
([settings and unavailable alignment](settings.md#local-speech-text),
[shared grammar](../src/Kora.Application/Configuration/SpeechTextCommand.cs)).

## Read the current response aloud once

Use **Read current response** in the compact response window, `read that aloud`, or `read current response`.
Typed and activated voice input accept the optional current assistant-name prefix, for example `Kora, read that aloud`; extra words are not an exact command ([parser](../src/Kora.Application/Voice/ResponseReadCommand.cs), [native controls](../src/Kora/ResponseWindow.axaml)).
The `read that` and `read current` families are reserved before question/approval and model dispatch. Incomplete, overlong, control-character or extra-argument forms report exact-command recovery without answering/cancelling a pending decision, synthesizing text or invoking inference ([boundary tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ResponseRead.cs)).

All routes invoke the same [one-shot action](../src/Kora.Tools/Speech/SpeechReadOnce.cs) for the exact current ordinary response identity/revision and observed call policy.
This is not arbitrary TTS, history-row playback, raw clipboard/file/web reading, a question/approval readback, or an automatic replay queue ([host admission](../src/Kora.Application/ViewModels/MainViewModel.ResponseRead.cs)).

Normal speech admission still applies, including VisualOnly refusal, protected Active/Suspected/Unknown calls, owner/privacy/lock, voice/provider, both summary caps, Kora volume and the selected unmuted available output.
The full visual answer is retained on length/output failure. Replacement (even identical text), source close, stop/cancellation, call/privacy/owner retirement and disposal invalidate the invocation; it has a two-minute cancellation bound.
Refresh, unlock, call end and output recovery never retry it ([playback](../src/Kora.Application/ViewModels/MainViewModel.cs), [boundary tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ResponseRead.cs)).

Push-to-talk preserves an existing eligible current answer while showing capture progress separately; it does not select an older answer. **Stop speaking** remains available during playback.
Ordinary model tools remain unavailable for speech; the six read-only descriptors and their transport are unchanged ([capture](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs), [action boundary](../src/Kora.Tools/Speech/SpeechReadOnce.cs)).

For a natural-language request such as `please read this answer out loud` or `read this current answer`, Kora captures the eligible current ordinary answer before interpretation and opens a separate review without replacing it ([proposal owner](../src/Kora.Application/ViewModels/MainViewModel.ResponseReadProposal.cs)).
Choose **Interpret read request locally**, then **Confirm captured answer read once** after planning joins. Local interpretation receives only your unchanged request and one opaque target reference, not the answer.

The equivalent typed/current-name activated commands are `interpret current response read`, `confirm current response read` and `cancel current response read`. The planning review explicitly discloses creation of a Local context session with content-free lifecycle receipts; request text, answer and proposal are not saved there. No hosted fallback, tools or playback occurs during planning ([local context lifecycle](../src/Kora.Application/Dependencies/LocalContextTurnWorkflow.cs)).

Both decisions retain the original input channel and exact target. Expiry, replacement (including identical text), privacy/owner/call/output/speech changes or original voice revocation refuse use. Cancel task joins even a cancellation-ignoring planner. A malformed, forged or stale model reference never selects another answer. Playback returns actual Played, Denied, Cancelled, Failed or Unknown; partial output and failed audit are not success or automatic retry ([boundary regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ResponseReadProposal.cs), [terminal contract](../src/Kora.Core/Voice/SpeechReadOutcome.cs)).

## Open existing skill reviews

| Whole typed utterance, or current-name activated voice | Existing native surface |
|---|---|
| `open skill packages` / `show skill package review` | Verified bundled skill-package review |
| `open shared skill sources` / `show shared skill sources` | Registered shared-skill source review |

Use exactly one phrase, ignoring case, optionally prefixed by the current assistant name for typing; activated voice requires that prefix. Outer spaces are accepted; punctuation, extra words, selectors, paths, controls and input over 1,024 UTF-8 bytes are not. Reserved malformed input clarifies, without selecting another surface ([grammar](../src/Kora.Application/Skills/SkillReviewCommand.cs)).

Reopening activates the existing singleton and preserves its unsaved search/filter state. These commands are distinct from artifact `run`/`use` invocation. They do not answer pending questions or replace security previews; unavailable native binding or retired ownership/privacy/call/voice state reports unavailable ([routing](../src/Kora.Application/ViewModels/MainViewModel.SkillReview.cs)).

Shared sources retain registration-metadata refresh with its own status. Register/folder selection, Discover, Verify and Unregister remain separate native gestures. Navigation grants no consent, enablement, reload, execution, agent-profile qualification or model authority ([controllers](../src/Kora/SkillPackagesWindowController.cs), [refresh](../src/Kora/SharedSkillSourcesWindowController.cs)).

Activated voice opens the shared inspector without becoming native `LocalUi` authority. Its automatic metadata refresh is refused by the existing local-input-only admission; use the inspector's separate native Refresh control. No synthetic local-input origin or successful metadata/discovery claim is substituted ([shared admission](../src/Kora.Application/Skills/SharedSkillAdmission.cs)).

## Inspect or change the device-local provider mode

Native Settings > Providers and exact typed/current-name activated commands:

| Syntax | Result |
|---|---|
| `list provider settings` | Discover `providers.default-mode`, choices/default, provenance and revision |
| `get providers.default-mode` / `status providers.default-mode` | Inspect saved/default/unavailable initial mode |
| `set providers.default-mode to LocalOnly` | Privacy-first initial mode |
| `set providers.default-mode to LocalFirst` | Local-first initial mode |
| `set providers.default-mode to HostedPreferred` | Hosted preference only, no adapter/egress admission |
| `reset providers.default-mode` | Save LocalOnly; existing session policies remain unchanged |

Only first policy-bound session initialization consumes this preference.
Protected/Unknown voice writes refuse; corrupt/unconfirmed state is not a
default. See [Models and provider controls](settings.md#models) and
[preference recovery](settings.md#preference-changes-and-recovery).

## Ask about AI services and models

Say or type these phrases, with the assistant name first when speaking. They answer from the current cached model lists without a model or network request, so they work even when a model is broken. They never change settings.

| Phrase | Answer |
|---|---|
| `What AI services can I use?` | Each service's model count, or why it is unavailable, and the default service |
| `What Claude models are available?` / `Which models can I use with Copilot?` | Up to six model names, pinned models first, then how many remain |
| `More Claude models` | The next six names from the same list; a changed list or changed pins start again |
| `What's my default Claude model?` | The saved default model, effort and context size for that service, or why it is unavailable |
| `Which model is this chat using?` | The model, effort and context size the chat in front will use next, and whether it is the app default or set for this chat |

Service names are `Claude`, `Copilot` (or `GitHub Copilot`), `Codex` and `on-device` (or `local` or `Ollama`). "This chat" is the chat in front; a spoken question can also use the last selected chat. With no chat, Kora asks you to select one and does not answer for the app default.

When a model isn't available, the answer says why and how to recover, for example: sign in under **Settings > Providers > Accounts**, refresh the service, or choose another model. Kora never substitutes another model.

## Change models by voice or typing

These phrases change a model only after Kora reads the change back (or shows it, when typed) and you separately say or type `confirm model change`; `cancel model change` discards it. Confirm the same way you asked, while the same chat is in front; otherwise nothing changes.

| Phrase | Change |
|---|---|
| `Use Copilot` / `Use Copilot for this chat` / `Switch this chat to Claude` | This chat uses that service and its default model, effort and context size from Settings. Refused with the reason if that service has no available default |
| `Use Sonnet 5.5 for this chat` | This chat uses that exact model; it keeps this chat's effort and context size when the model offers them |
| `Use Sonnet 5.5 with high effort` (optionally `for this chat`) | The model with that effort level |
| `Use high effort for this chat` / `Use the 1M context for this chat` | One option of this chat's current model |
| `Use the app default for this chat` | Clears this chat's choices |
| `Use Claude by default` | The app default service; each service keeps its own default model |
| `Make Sonnet my default for Claude` | That service's default model; the default service doesn't change |

Model names match the names Kora lists, including spoken numbers ("five point five"), and can omit the service name ("Sonnet 5.5" for "Claude Sonnet 5.5"). If several models match, Kora lists them and asks for the full name. If a model needs an effort or context choice Kora can't keep, it asks you to name the effort or use the chat's model picker; for app defaults, use **Settings > Providers**. Kora never guesses a model or option. A spoken readback that can't be played under your speech settings cancels the change.

### Review a model's suggestion for this chat

When you ask the on-device model about AI service settings (see [the provider tools](#inspect-or-change-app-provider-profiles)), it can suggest a model for the chat you are asking in, but it can't change anything. Kora keeps one suggestion per chat for up to five minutes. The chat's model chip description, the model picker and the answer to `Which model is this chat using?` say when a suggestion is waiting.

| Phrase | Result |
|---|---|
| `Review model suggestion` | Kora checks the suggestion against this chat's current model, your defaults and the model list, then reads it back (or shows it, when typed) like the phrases above |
| `confirm model change` / `cancel model change` | Apply or discard that readback, the same way you reviewed it |

Reviewing uses the suggestion up. If anything it depends on changed, Kora says the suggestion is out of date and changes nothing; ask again for a new one. A suggestion from one chat can only be reviewed while that chat is in front. Ignoring a suggestion lets it expire.

## Pin models

`Pin Sonnet 5.5` keeps a model at the top of its service in the chat window's model picker, **Settings > Providers** and spoken model lists; `Unpin Sonnet 5.5` removes it. Kora acknowledges the change without asking you to confirm, because pins only change the order models are shown in: they never choose a model for a chat or change a default. Names match the same way as model changes; several matches ask for the full name. `Unpin` also accepts the exact model ID of a pinned model that a service no longer offers. Each service holds up to 16 pins, saved on this computer only. If the saved pins can't be read, Kora says so and changes nothing; use **Reset pinned models** in the model picker or in the **Default service and model** actions cog in **Settings > Providers**.

## Inspect or change app provider profiles

Native **Settings > Providers** and exact typed/current-name activated commands share app-scoped configuration, not authentication or model execution:

| Syntax | Result |
|---|---|
| `list app provider settings` | Discover desired/saved/effective service, exact current catalogue and scope |
| `get providers.app.profile` / `status providers.app.profile` | Inspect saved and effective tuple/account/catalogue state |
| `refresh providers.app.profile` | Explicitly refresh the desired service and its available models without changing saved preferences |
| `list providers.app.models [for Local|Copilot|Claude|Codex]` | View the desired or explicitly addressed service's current models without saving a service change |
| `refresh providers.app.profile for Local|Copilot|Claude|Codex` | Refresh one explicitly addressed service without changing saved preferences |
| `set providers.app.default-service to Unset|Local|Copilot|Claude|Codex` | Explicit desired app service only; retain each service's tuple |
| `reset providers.app.default-service` | Local if supported Ollama installation is observed, otherwise Unset; retain tuples |
| `set providers.app.profile to <model-id> <reasoning-id> <context-id> for <account-id> at <catalogue-revision>` | Save the selected service's complete exact advertised tuple, with current opaque account/revision |
| `get/status providers.app.<model|reasoning|context>` | Inspect the same complete app profile and current catalogue |
| `set providers.app.<model|reasoning|context> to <exact-id> for <account-id> at <catalogue-revision>` | Review one field against the current saved complete tuple for the desired app service; retain other exact fields |
| `confirm providers.app.profile <host-issued-confirmation-id>` | Save only that reviewed field and whole complete tuple, with fresh original-user admission |
| `cancel providers.app.profile <host-issued-confirmation-id>` | Discard the review without writing; confirmation cannot be replayed |
| `review providers.app.suggestion` | Review the current unsaved AI service/model tool suggestion under fresh original-user admission |
| `cancel providers.app.suggestion` | Discard an unsaved tool suggestion without writing |
| `reset providers.app.profile` | Clear only the selected service's tuple; no automatic replacement |
| `sign in providers.app.service` | Opens the native sign-in window for the desired Claude or GitHub Copilot service; every sign-in step stays in that window. Other services report Unavailable; no credentials accessed |

IDs are exact, case-sensitive, bounded catalogue values; labels/marketing names are not IDs. The revision is a canonical positive integer. Choose all dependent values explicitly; unsupported/provider-managed values cannot be invented. Complete input is at most 1,024 UTF-8 bytes; discovery output is at most 64 KiB and never truncated.

Individual setters never persist partial profiles or change the desired default service. Model edits preserve saved reasoning/context IDs only when supported by the new model. Missing/incompatible/stale bases require the existing complete tuple draft/save; no default, field reset or silent clearing is offered. Native field review may target another service while retaining the app default. Confirmation IDs are exact lowercase GUIDs issued by this host.

Initially desired Local requires installation observation, not endpoint response, model readiness or generation consent. Missing/unknown installation is Unset. Models appear only from a current admitted catalogue. Shipped unavailable deployment approvals do not enable hosted accounts. Saved desired hosted service does not sign in, enable a provider, approve egress or send an inference request.

In **Settings > Providers**, open the **Default service and model** actions cog and choose **Refresh** (accessible name **Refresh services and models**). It targets the selected service, including an unsaved service choice, without saving it. Reselect the current advertised choices after refresh, then independently review and confirm any field change. The exact refresh command targets the saved/default desired service. Ollama refresh revalidates the independently admitted runtime; it does not scan arbitrary endpoints or download models. Copilot and Claude refresh use their saved native sign-in. Missing, rejected or expired sign-in requires native sign-in, never dictated credentials. Catalogue revision/account/model changes can make the saved tuple unavailable; it remains saved without substitution.

For local model-assisted configuration, submit an original Session request such as `ask about AI service settings: Which models can I select for Claude?`. That exact prefix selects the seven provider tools below and a local-only request; absent local readiness stays unavailable rather than falling back online. Results are lower-trust observations or proposals, never write, sign-in or execution authority. Ordinary conversation, six-observation, hosted, constrained and tools-none turns cannot use these provider tools until a model runtime's tool phase is approved for them. `Ollama` is also accepted as an exact app default-service setter alias for `Local`.

| Tool | Exact input example | Result |
|---|---|---|
| `providers.get_settings` | `{}` | Desired/saved/effective app settings and per-service availability |
| `providers.list_models` | `{"service":"Claude","offset":0,"count":6}` | Current account-bound model IDs/labels, total count and next offset; unavailable services return no invented models |
| `providers.get_model` | `{"service":"Claude","model":"<exact-id>"}` | Exact advertised reasoning/context choices for one current model |
| `providers.refresh` | `{"service":"Claude"}` | Explicit service/catalogue refresh with current availability and model count |
| `providers.propose_settings` | `{"service":"Claude"}` | Unsaved desired-service suggestion |
| `providers.session.get` | `{}` | The asking chat's saved choices, which fields are inherited, its effective model with labels, the service's app default and why it is unavailable |
| `providers.session.propose` | `{"service":"Claude"}`, `{"service":"Claude","model":"<exact-id>","account":"<account-id>","binding":<catalogue-revision>}` or `{"reset":true}` | Unsaved suggestion for the asking chat only; [review it](#review-a-models-suggestion-for-this-chat) with `review model suggestion` |

The session tools have no chat input: they always mean the chat you asked in. A model suggestion may add exact `reasoning` and `context` IDs; omitted ones follow the model picker's rules, and a model needing a choice is refused. Unavailable, out-of-date or mismatched account/catalogue values are refused and nothing is suggested.

A complete model suggestion supplies `service`, `model`, `reasoning`, `context`, `account` and positive `revision` together. `{"service":"Claude","clearModel":true}` suggests clearing only that service's tuple while selecting that desired service. Other service tuples are retained. The response explicitly says no preference was written. Settings offers **Review AI service suggestion** and **Discard AI service suggestion**; exact review/cancel commands above are equivalent. Review shows current/proposed values, then the existing separate confirmation saves through the audited writer. Suggestions expire after five minutes and cannot survive saved/account/catalogue changes. They are volatile, not disk autosave or retained authority.

Tool input is at most 1,024 UTF-8 bytes and the complete tool result at most 4,096 bytes. Oversized results fail explicitly, never truncate. Provider tools do not add provider metadata to the retained six-observation history format.

Unscoped and one-turn directives are not app-scope aliases and remain unavailable. Exact session controls below are separate; existing LocalOnly mode/default is unchanged.
Protected/Unknown voice writes, stale previews, ownership/privacy/session changes, cancelled or unconfirmed evidence fail closed. See [app profile settings](settings.md#app-default-service-and-desired-profiles).

## Inspect or change an exact session provider profile

Use **Sessions > Selected-session provider overrides** or exact typed/current-name activated syntax. Session scope is explicit/default for these new mutations, never the app. `<session-id>` and confirmation IDs are canonical lowercase immutable GUIDs, not names or model-supplied destinations.

| Syntax | Result |
|---|---|
| `get providers.session.profile for <session-id>` / `status providers.session.profile for <session-id>` | Saved sparse fields, inherited app values, effective resolved/unavailable state and catalogue provenance |
| `set providers.session.service for <session-id> to Unset|Local|Copilot|Claude|Codex` | Review desired service override; no authentication or execution |
| `set providers.session.<model|reasoning|context> for <session-id> to <exact-option-id> for <account-id> at <catalogue-revision>` | Review one field from the current effective tuple; only this sparse field becomes explicit |
| `set providers.session.<model|reasoning|context|profile> for <session-id> to <model-id> <reasoning-id> <context-id> for <account-id> at <catalogue-revision>` | Review one sparse field or all three dependent fields, bound to exact current advertised model/options/account/revision |
| `reset providers.session.<service|model|reasoning|context> for <session-id>` | Review inheritance for only that field |
| `reset providers.session.profile for <session-id>` | Review **Use app defaults for this session**, clearing all four overrides |
| `confirm providers.session.profile <host-issued-confirmation-id>` | Separately confirm only the exact still-current original-input review |

No exact eligible session means select one; no app fallback. Service resolution precedes inherited tuple resolution, so an overridden service uses that service's app tuple. App preferences are never written. Later app/session edits affect subsequent turns only; stale original input, session/generation/policy/app revision or catalogue/account invalidate review.

Short setters retain the other effective choices and their exact null/explicit sparse state. Review shows both whole effective tuples before separate confirmation. Missing/unresolved tuples, incompatible models or rebinding previous explicit dependents require reset or the complete-profile route; no defaults, dependent clearing or successful-but-ineffective save. Existing full-triple syntax and resets remain available.

Production has no qualified catalogue models/auth adapters, so model-dependent selection remains unavailable; desired service may be saved unresolved. No sign-in, model call, generation, network/egress or envelope increase occurs. Generic “Use Claude and summarize”, ambiguous labels and one-turn language remain deferred. Unconfirmed outcomes require inspection of exact saved policy and audit/control receipts, never automatic retry/reset or a rollback claim.

## Attach one text file to an exact Session (native only)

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

Open **Sessions**, select the exact Active session, then **Attach text file to this exact Session**. A trusted native picker opens only metadata; review canonical path/native identity, source and host session, bytes/time, fixed limits and local durable retention/copy disclosure. **Confirm: capture and retain this exact file for this Session** is separate persistence consent, not the existing volatile preview confirmation.

One immutable UTF-8 `.txt`/`.md`/`.markdown` file per session; maximum 262,144 original bytes including BOM; sixteen retained files across the private profile; no eviction or silent overwrite. Attach refuses a second file. No typed/voice/model attachment path or confirmation command is delivered.

**Inspect retained attachment / remove Kora copies** reads full inert historical source and same lexical-lines exact citations after restart, including retained Done sessions. Browsing/search never resume a session, renew activity or trigger cleanup. The snapshot does not watch, refresh or re-read the original file.

### Inspect one retained attachment by exact session address

| Exact typed command | Result |
|---|---|
| `session attachment help` | Discover the bounded grammar |
| `session attachment inspect <session-id>` | Open the addressed session's currently admitted retained historical attachment in the same private native inert viewer used by Sessions |

For voice, use the **current** assistant-name prefix, for example
`Kora, session attachment inspect 12345678-1234-1234-1234-123456789012`.
The address must be a complete nonempty canonical lowercase D GUID.
Names (including same-name sessions), selected windows, paths, URIs, digest-only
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
or removal controls/consent are granted. Those remain separate reviewed genuine
native gestures through Sessions. Bytes stay in the native inert viewer, never
the command response, transcript, speech/readback, model, log or clipboard.
Opening does not renew meaningful activity, resume, trigger retention/cleanup,
enqueue work or replay a request. No provider, hardware or installed-native
qualification is claimed. See the [source-bound route and evidence](../Design/File_And_Folder_Ingestion.md#delivered-exact-session-retained-attachment-inspection-command---2026-10-20).

Removal reviews the exact session/generation, source/revision/item/digest, storage revision and all owned copies, then requires **Confirm: Remove attachment and Kora copies**. Native use is revoked before secure SQLite body/free-page removal and committed-journal verification. Live/Unknown work and uninventoried copies hold completion; inspect durable state after uncertainty. Original files and unrelated/kept sessions/Perpetual grants remain unchanged.

For an **Active** session with a retained file, choose **Replace retained attachment** from its historical viewer. A fresh picker selects the source; review old identity/digest/captured time/storage and inventory revisions alongside new metadata, persistence and copy-removal consequences.
Use **Confirm: replace this exact retained attachment with the newly selected file** within two minutes. Picking even the same path creates a new source identity; old consent and citations are never reused.
Replacement swaps only this one slot, even at the sixteen-file limit, and shows the new captured historical revision only after verifying old owned copies. Old views/search results are retired; no original path is reread automatically and neither original is modified.
Failure/cancellation before commit preserves the exact old durable record; explicitly inspect it again. A committed but uncertified swap holds both bodies unavailable. Inspect shows metadata-only reviewed removal of the held new snapshot and Kora copies, not refreshed content or restored history.
Live/Unknown work, unregistered copies, stale reviews or uncertain storage/journal block completion. There is no automatic replay or version history. See the [exact replacement and recovery contract](../Design/File_And_Folder_Ingestion.md#delivered-reviewed-retained-attachment-replacement---2026-10-10).

This is not managed knowledge or model ingestion. No body/query/excerpt enters history, preferences, logs, speech, clipboard or provider context. Folder attachments, multiple versions, model use, OCR/vector/egress and installed acceptance remain deferred. [Canonical limits, known formats and lifecycle](../Design/File_And_Folder_Ingestion.md#delivered-durable-single-file-session-attachment---2026-10-10).

## Create and manage reviewed session memories

Native **Sessions > Session memories** and exact typed/current-name activated commands share the [original-user workflow](../src/Kora.Application/Memory/MemoryManagementService.cs). Select an exact active session, choose an allowed classification, enter the exact value, then choose **New session memory from draft**. No existing memory ID is required; Kora issues the identity, lineage and initial revision.

| Exact syntax | Result |
|---|---|
| `memory help` / `list memories` | Discover exact syntax; no inventory or body |
| `memory propose <session-id> <class> "<exact value>"` | Create only a volatile Proposed/Pending user candidate |
| `memory list <session-id>` | Content-free identity/revision/scope/review/retention/creation metadata |
| `memory inspect/get <session-id> <memory-id> <revision>` | Explicit exact body, classification and lineage inspection |
| `memory review <session-id> <memory-id> <revision> accept|reject` | Review the same inspected revision; accept does not admit |
| `memory admit <session-id> <memory-id> <revision>` | Separately admit only the exact Reviewed/Pending revision |
| `memory edit/set <session-id> <memory-id> <revision> <class> "<exact value>"` | Replace, clear review and redact earlier durable body; new inspect/review/admit required |
| `memory disable/forget <session-id> <memory-id> <revision>` | Disable use, or forget content while retaining a non-reusable tombstone |

Use canonical nonempty D GUIDs and displayed positive revisions. Classes are `ExplicitFact`, `ResponsePreference`, `WorkflowPreference`, or `Decision`; classification is not secrecy detection. Values are bounded to 512 UTF-16 code units, 1,024 strict UTF-8 bytes and 2,048 serialized candidate bytes. Double a quote inside the final quoted value. No normalization, truncation or eviction occurs.

After creation, list/select the metadata row, **Inspect exact memory**, explicitly accept/reject its exact content/classification, then separately **Admit reviewed revision**. Proposals and reviewed unadmitted bodies remain volatile; no body reaches disk before admission. The 128-identity bound includes durable shells/tombstones and current volatile proposals. Drafts and unadmitted bodies clear on native closure, session/ownership/privacy changes or restart.

After **List selected session memories**, native filters narrow only that frozen exact active-session metadata snapshot: a complete nonempty canonical D memory GUID (case-insensitive, empty for Any), **Scope** (Any, Unknown, Session, DeviceProfile, Project, Source), **Review** (Any, Proposed, Reviewed, Admitted, Rejected) and **Retention** (Any, Pending, Enabled, Disabled, Forgotten). Any is visibly selected initially and after Clear. Filters combine with AND; invalid GUIDs or undefined enum values show no results with Clear recovery guidance. Invalid row metadata invalidates the entire result and requires explicit List refresh. Scope is metadata, not permission or provider authority: non-session kinds and Unknown truthfully match no valid rows in the current session-only inventory. There is no content or classification search: classification is available only through explicit inspection, not list metadata.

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

Review is local and volatile, with no content logging/persistence, copy/export or speech. Typed outcomes state that runtime/account/final-request-egress gates are unavailable and nothing was sent or executed. No provider, adapter, account, send, fallback, retry or grant is enabled. LocalOnly defaults and per-turn choices are unchanged.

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

| Exact syntax | Result |
|---|---|
| `event status <event-id> <revision>` | Passive current metadata and explicit delivery/stale/unavailable reason |
| `event review <event-id> <revision>` | Same bounded passive review; not a question answer or maintenance Open |
| `event dismiss <event-id> <revision>` | Reject only that exact event revision |
| `event defer <event-id> <revision>` | Defer fifteen minutes, capped at the original source expiry |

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

| Retained exact syntax | Result |
|---|---|
| `queue help` | Current bounded inspection/cancellation syntax |
| `queue list <session-id>` | Passive bounded exact-session observation |
| `queue status <session-id> <task-id>` | Inspect an existing retained queue receipt; never rerun it |
| `queue pause-status <session-id>` | Inspect current pause/hold metadata; no change |
| `queue cancel` / `queue remove` | Operate only on an exact eligible pending record with displayed generation, queue and entry revisions |

Use `queue help` for the complete exact syntax and existing selected-subset review/confirm/discard operations. IDs and conflict tokens are still validated, not inferred from names or the selected window ([grammar](../src/Kora.Core/Commands/SessionCommand.Queue.cs)).

`session queue cancellation review <session-id> <task-id>[,<task-id>...]` prepares the existing private native review of an explicit bounded pending subset.
It does not commit cancellation; inspect the complete original records and separately confirm **Cancel these pending entries only**.
Missing, stale, previous-run or otherwise ineligible records refuse the whole request without selecting replacements ([preparation](../src/Kora.Application/Hosting/SessionWorkspaceService.QueueCancellationPreparation.cs), [native cancellation](../src/Kora/SessionsViewModel.QueueCancellation.cs)).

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

| Exact command | Result |
|---|---|
| `list call feedback settings` | One admitted descriptor: choices/UI default, scope, saved/default/unavailable provenance, desired/effective/applied mode, revisions, timing, hard gates and recovery |
| `get calls.feedback-mode` | Current preference and independent output policy |
| `status calls.feedback-mode` | Same bounded status |
| `set calls.feedback-mode to Voice` | Save only the in-call feedback preference |
| `set calls.feedback-mode to UI` | Save UI-only preference |
| `set calls.feedback-mode to Both` | Save combined preference |
| `set calls.feedback-mode to Inherit` | Restore ordinary response selection during calls |
| `reset calls.feedback-mode` | Remove only this override; unsaved UI default |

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
See [Settings recovery](settings.md#in-call-feedback-override).

## Explicit local file preview

| Exact command | Result |
|---|---|
| `preview file` | Native picker then metadata-only review of one local UTF-8 text/Markdown file |
| `clear file preview` | Discard volatile review/revision, never the original |
| `search file` / `inspect file` | Focus admitted native query/inspection; no arguments or implicit source |
| `preview folder` | Native picker and complete immediate-file inventory review |
| `search folder` / `inspect folder` | Focus exact admitted folder retrieval |
| `prepare file search for "<query>"` / `prepare folder search for "<query>"` | Prepare the exact current preview's native lexical query only; **REVIEW NEEDED**, then click native Search separately ([raw grammar](../src/Kora.Core/Context/PreparedLocalSearchCommand.cs)) |
| `clear folder preview` | Discard volatile folder review/revision |
| `refresh file` / `refresh folder` | Retire old preview, fresh exact metadata review and separate native confirmation |

Only separate native confirmation authorizes content reads; commands, paths,
IDs and document instructions cannot confirm. Reviews expire after two minutes.
Refresh requires the same original physical identity; unsafe/replaced/missing
sources need the picker again, never silent rebinding.

| Limit | Value |
|---|---|
| File | Fixed drive; strict UTF-8 `.txt`, `.md`, `.markdown`; 256 KiB original bytes including BOM |
| Path | 240 characters / 32 components |
| Folder | 1-32 immediate files, 1 MiB combined; no recursion or partial admission |
| Native query | 256 UTF-16 characters / 512 UTF-8 bytes; 32 unique terms, 64 characters/term |
| Results | Eight exact excerpts / 16 KiB UTF-8; each at most 2,048 UTF-16 characters / 128 lines |

Queries execute only in native search, not conversation. Results carry exact
source/revision/item/digest and end-exclusive line/column/range citations.
Search never rereads the path. Privacy/ownership/call/source/query retirement
suppresses late results; clear/cancel/close never modifies originals.
No clipboard, speech/history, model/egress, watcher, vector index or durable
folder attachment is added. Durable single-file attachments have separate
consent. See [native file workflow](windows-and-tray.md#native-local-file-inspection)
and [privacy](privacy-safety-and-logs.md#local-file-inspection).

Preparation accepts original typed input or exact current-name ACTIVATED voice, before shared normalization. Double `"` in the final quoted literal (`"A ""quote"""` means `A "quote"`); case, punctuation, Unicode and interior spaces stay exact.
Existing lexical/single-line bounds apply; malformed reserved `prepare file/folder` input refuses without question/model/approval fallback ([parser](../src/Kora.Core/Context/PreparedLocalSearchCommand.cs)).

An explicit already-confirmed singleton file or complete folder preview must match the requested kind. Admission freezes its immutable reference, including every folder item, and rechecks source, current name, input, privacy, ownership, call and voice eligibility at queued UI delivery.
No path, name or selected-window guessing occurs; stale/closed/replaced previews refuse ([host handoff](../src/Kora.Application/ViewModels/MainViewModel.PreparedLocalSearch.cs)).

The existing inspection window opens/focuses with **PREPARED / REVIEW NEEDED**, lexical mode and no result claim. Typing, focus and preparation execute nothing. Only the separate native Search button reaches the existing canonical audited executor; ActivatedVoice is never relabelled LocalUi.
No read, metadata capture, refresh, Attach, source-use consent, model/provider, clipboard, retention or query persistence is granted ([native hook](../src/Kora/LocalFilePreviewView.PreparedSearch.cs), [executor guard](../src/Kora.Application/ViewModels/MainViewModel.Files.cs)).

The query is volatile native input, never a response, transcript, speech, log/audit field or Activity tag. Late/reused handoffs expire and repeated preparation clears old citations without searching. Retained attachments, native Literal Find and existing invalid `search file <query>` / `search folder <query>` forms are unchanged
([deterministic host tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.PreparedLocalSearch.cs), [native tests](../tests/Kora.Windows.IntegrationTests/PreparedLocalSearchWindowTests.cs)).

**Literal Find is native-only**, not a typed/PTT command or model tool. In the inspected original file use **Find first / Find next / Find previous / Clear literal Find**. **Match case** defaults checked (ordinal); unchecked uses ordinal ignore case in this original-file Find only. Changing it clears the result without I/O and requires a separate **Find first**. Exact spaces/punctuation, nonoverlapping steps and no wrap apply; only one original-source match is disclosed. Existing inspect/search phrases still focus ranked inspection, without accepting a query or selecting a new file; model retrieval is unchanged.

See [native Find](windows-and-tray.md#find-a-literal-in-the-currently-inspected-original-file). Shared 256 UTF-16 / 512 strict UTF-8 bounds apply without lexical token rules; unsafe controls, malformed Unicode or empty input reject. Retained Find revalidates the stored original, never its filesystem path. Queries remain native-only, not transcripts/history/model/log/clipboard data.

## SQLite diagnostic retention

Native **Settings > Logging** and exact typed/current-name ACTIVATED commands
share one independent host-admitted workflow:

| Exact command | Result |
|---|---|
| `list logging settings` | Both independent diagnostic/audit options' integer schema/default/bounds, saved/effective provenance, revisions, timing, exclusions and recovery |
| `get logging.sqlite-diagnostic-retention-days` | Inspect the confirmed preference or explicit unavailable recovery |
| `status logging.sqlite-diagnostic-retention-days` | Same bounded current status |
| `set logging.sqlite-diagnostic-retention-days to 14` | Canonical integer 1–365; applies only to newly committed ordinary SQLite records after required audit and atomic save/readback/receipt |
| `reset logging.sqlite-diagnostic-retention-days` | Remove only this override; future commits use default 30 |

Use **Kora,** or the current configured prefix, not an old alias. The complete
input is at most 1,024 UTF-8 bytes and output 64 KiB; controls, ambiguous/extra
words, noncanonical integers and unrelated logging targets clarify/reject
locally. No natural-language/model mutation or guessed setting is admitted.
Original-channel host/session/generation/privacy/call/input and expected
revisions are fresh-checked. Pending exact questions/approvals remain intact.
Protected-call original voice mutation is denied, never deferred or relabelled.

**Existing deadlines stay exactly unchanged. Apply-now/immediate deletion is
unavailable.** No set/reset triggers pruning. Independent audit retention,
daily files 30 days/30 files, session/chat/history, grants/approvals and cleanup
schedule are unchanged. Perpetual grants have no time expiry/retention/eviction.
See [settings and explicit recovery](settings.md#sqlite-diagnostic-retention).

## Future-only audit retention

Native **Settings > Logging** and exact typed/current-name ACTIVATED input
share the independent audit workflow:

| Exact command | Result |
|---|---|
| `get logging.audit-retention-days` | Complete saved/default/effective policy, 30–365 bounds/default 90, revision, timing/exclusions and explicit held recovery |
| `status logging.audit-retention-days` | Same bounded current status |
| `set logging.audit-retention-days to 180` | Canonical integer 30–365; changes NEW required authority audit and independent diagnostic audit projections after required prior-policy receipts and atomic save/readback/intent outcome |
| `reset logging.audit-retention-days` | Removes only the audit override; future audit commits use 90 |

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
workflow as **Settings > Speech & audio > Apply name / Reset name to Kora**:

| Exact command | Result |
|---|---|
| `list assistant settings` | Schema/default/bounds/scope/effect/timing/reset and current revision/provenance/recovery for the one admitted setting |
| `get assistant.name` | Current display/PTT prefix and saved/default provenance, or explicit unavailable recovery |
| `set assistant.name to Nova Prime` | Validate with the existing name rules and atomically save one device-local value |
| `reset assistant.name` | Restore Kora only; no durable identity, session-name, grant, approval, data-path or namespace reset |

The [same parser](../src/Kora.Application/Configuration/AssistantNameCommand.cs) also admits these whole-utterance natural commands, case-insensitively with an optional current-name prefix:

| Natural command | Same existing operation |
|---|---|
| `what is your name` or `what is your name?` | Get |
| `call yourself <name>` | Set |
| `change your name to <name>` | Set |
| `reset your name` | Reset |

Use the old **currently configured** prefix for the rename, for example **Kora, call yourself Nova Prime**; only after a successful commit use **Nova Prime, what is your name?**. There is no fuzzy, substring, old-prefix or generic agent-identity rename route ([parser and consumer tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.AssistantNameConfiguration.cs)).

Natural set grammar uses the literal spaces shown above and preserves the entire raw proposed name, including case, Unicode and whitespace, until the [existing service](../src/Kora.Application/Configuration/AssistantNameConfigurationService.cs) applies authoritative normalization/validation.
Empty proposals or malformed recognized grammar clarify locally; invalid domain names are audited denials, never repaired or sent to inference. Extra punctuation is not accepted for get/reset except the one optional query `?` ([grammar tests](../tests/Kora.Application.UnitTests/Configuration/AssistantNameCommandTests.cs)).

The spoken target **assistant name** is equivalent to `assistant.name`.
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

| Exact command | Result |
|---|---|
| `maintenance status` | Cached channel/status, last verification/staleness and review/snooze readiness; missing or failed checks remain Unknown/error, not "up to date" |
| `maintenance review` | Review the exact fresh host-held canonical record/source/architecture/digest/unsigned disclosure and reveal the existing native review window |
| `maintenance snooze` | Snooze only that fresh, reviewed Available notice for 24 hours within this run; no persistent reminder policy or other prompt change |
| `maintenance open` | Voice: read back the exact reviewed version and canonical URL, explicitly outside Kora, then await separate confirmation |
| `maintenance refresh` | Voice: read back one canonical public-metadata check and its network destination, then await separate confirmation; existing network permission and cadence still apply |
| `maintenance checks on` / `maintenance checks off` | Voice: review enabling/disabling startup and periodic public-metadata checks for this run |
| `maintenance channel production` / `maintenance channel preview` | Voice: review stable-only / stable-and-published-beta selection for this run |
| `maintenance interval <1-168> hours` | Voice: review one exact whole-hour interval; existing cadence/backoff is not shortened |
| `maintenance confirm` / `maintenance cancel` | Voice: consume the single pending spoken review, applying or cancelling it; confirmation cannot be replayed |
| `maintenance check [latest\|version]` | Check canonical GitHub releases using already-saved network consent; optional exact version such as `1.2.3-beta7` |
| `maintenance upgrade [latest\|version]` | Check, obtain exact native unsigned-installer approval, then start the verified installer; setup handles Kora shutdown and installation |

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
get calls.activity-source
status calls.activity-source
set calls.activity-source to WindowsCommunicationsAudio
set calls.activity-source to None
reset calls.activity-source
```

The current activation prefix is optional for exact typed commands.
These use the same [source control](../src/Kora.Application/Configuration/CommunicationActivityConfigurationService.cs) as Settings > Calls.
The production Windows profile is **unqualified/unavailable**: enable is denied without a write or native subscription, not a working detector claim.
Protected original voice mutations remain denied; passive status is visual and never opens capture.
See [source availability and limitations](settings.md#optional-communications-audio-observations).

## Exact current-run manual call control

Native **Settings > Calls** and typed/already **activated** voice share:

| Exact command | Result |
|---|---|
| `list call settings` | Complete schema, default-off, run-only scope, timing, reset and cached policy/source revision |
| `get call.manual-active` / `status call.manual-active` | Manual flag, independent automatic observation/availability, effective conservative protection and saved flags |
| `set call.manual-active to on` | Enable only the current-run manual layer |
| `set call.manual-active to off` | Clear only that layer; never assert detector Clear |
| `reset call.manual-active` | Same manual-off effect; no saved preference reset |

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

| Command | Operation |
|---|---|
| `review call speech` | Open the complete exact current ordinary response and destination/output state in native Details; nothing is played. |
| `confirm call speech` | Separately confirm that same single-use review and attempt only its response under mandatory speech gates. |
| `cancel call speech` | Retire the review and join its owned playback; no replay. |
| `call speech status` | Inspect current review/playback status without starting speech. |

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

| Exact command | Result |
|---|---|
| **list capabilities** / **capabilities.list** | Six admitted read-only descriptors with schema version, typed input/output shape, read-only effect, caller lanes, availability and limits |
| **describe capability** followed by a canonical ID / **capabilities.get** followed by that ID | The single admitted descriptor; unknown IDs are denied |
| **show registry version** / **application.get_version** | Actual running version; deployment information is explicitly not observed by the current provider |
| **show dependency readiness** / **readiness.get** | Recorded dependency observations and timestamps; unobserved dependencies are explicit |
| **list runtimes** / **runtime.list** | The existing local inference adapter's recorded status, not a catalogue of planned providers |
| **show local runtime status** / **runtime.get_status** | The same `local.inference` observation; tool-loop qualification remains false |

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

For capture timing, use `get voice.timing`, `set voice.command-start-wait to 7`, `set voice.reply-start-wait to 20`, `set voice.trailing-silence to 2`, or `set voice.maximum-capture to 40`. The maximum supports 10-60 exact decimal seconds, default 60; values have no suffix. Review, then `confirm voice.timing` or `cancel voice.timing`; `reset voice.maximum-capture` reviews restoration to 60 without changing companions. Saving affects the next eligible capture, never in-flight timing or listening/review authority ([bounds and complete operation](voice-and-audio.md#speech-capture-timing)).

Use `get speech.input` or `status speech.input` to inspect saved, desired and effective selection. `set speech.input to windows-activated-v1 WindowsManaged CaptureLifetime` opens review, not an immediate save. Complete the same original-channel operation with `confirm speech.input` or `cancel speech.input` ([parser](../src/Kora.Application/Configuration/SpeechInputCommand.cs)).

Only the existing compatible Windows activated tuple is confirmable. Additional local wake/ASR/resource profiles remain unavailable; old unsupported intent is not silently replaced. Confirmation joins owned runtime retirement before cutover, without enabling listening, downloading or opening capture ([complete workflow](voice-and-audio.md#speech-input-profile-preference)).

`compare speech input` opens the distinct local setup-comparison review; `test speech comparison` explicitly confirms its disclosed microphone use, and `cancel speech comparison` cancels/joins and discards results. Calibration phrases never enter these command routes. Production comparison capabilities are currently unavailable; no installed profile is assumed qualified ([interaction, safety and limits](voice-and-audio.md#local-speech-setup-comparison)).

## Exact input-device preference

Typed input and **activated** voice use:

- **list input settings** — metadata-only discovery with the existing
  five-second single-flight deadline;
- **get speech.input-device** — recorded desired/effective choice, source,
  metadata/call revisions, availability/readiness and recovery;
- **set speech.input-device to {exact listed endpoint ID}** — preference only;
- **reset speech.input-device** — explicitly selects `system-default` (System).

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

| Exact command | Result |
|---|---|
| **preview clipboard** / **preview the clipboard** / **snapshot clipboard** | Require a clipboard read grant, then read one fresh bounded Unicode plain-text snapshot and open its immutable native preview |
| **explain clipboard** / **explain the clipboard** | Review the immutable snapshot in its native preview; inference requires a separate confirmation and clipboard tool permission |
| **reuse clipboard snapshot {exact snapshot ID}** | Reopen/select that same snapshot only; never reread or silently substitute changed clipboard text |
| **clear clipboard preview** / **revoke clipboard snapshot** | Discard Kora's snapshot and preview, not the Windows clipboard |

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

**Literal Find is native-only**, not a typed/voice command or model tool. Use **Find first / Find next / Find previous / Clear literal Find** in the already captured preview; no clipboard reread, reuse/revoke action or activity renewal occurs.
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

## Window and application tasks

**Revoke one inspected exact grant by voice**

Open **Permission grants**, select exactly one active exact operation grant and
choose **Inspect**. Say **Kora, grant revocation review** to hear that inspected
record's identity, action, destination binding, holder, scope and lifetime.
Separately say **Kora, grant revocation confirm** to revoke only that unchanged
record, or **Kora, grant revocation cancel** to discard the spoken review
([review owner](../src/Kora.Application/Interaction/ExactGrantsViewModel.cs)).

Complete permitted speech playback is required. A changed selection, record,
control generation, privacy or owner retires confirmation. Protected calls
require the existing spoken-approval setting. The typed audit retains the voice
channel; revocation denies future consumes, not already-running effects. Batch
revocation remains a separately reviewed native operation
([voice admission](../src/Kora.Application/ViewModels/MainViewModel.GrantVoice.cs),
[authoritative store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ExactGrants.cs)).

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

This is navigation into the existing [singleton native composer](windows-and-tray.md#new-request-with-a-fresh-session), not a new conversation or submission. Reopening preserves its exact memory, reviews, held state and active operation; it never selects a target, transfers text, saves, submits, resumes work or renews session activity ([controller](../src/Kora/NewRequestWindowController.cs)).

Use the exact phrase without punctuation or trailing arguments. Malformed reserved input does not become a question answer or model request. A conflicting assistant name such as **New Request** requires explicit renaming ([parser](../src/Kora.Core/Commands/NewRequestOpenCommand.cs), [admission](../src/Kora.Application/ViewModels/MainViewModel.NewRequest.cs)).

Resolve the current question or approval first. Privacy, ownership, call activation and original-input restrictions apply; stale queued opening is refused. Later Create/Submit require their own native gesture/review. Model-facing opening is unavailable: this event is not a registered model tool ([navigation](../src/Kora.Application/ViewModels/MainViewModel.NewRequest.cs)).

### Inspect existing minimal durable sessions

- **open sessions**

The configured-name prefix is supported. This expands the same primary
[interaction window](windows-and-tray.md#expand-and-collapse-the-interaction-window) as the tray
and compact response's **Ctrl+Shift+S**. It does not change a pending question
or approval target, create a conversation, resume a session or call a model.
Done/resume are explicit selected-ID native actions, not inferred from words
in history or from selecting a row.
The separate **Session management** workspace offers **Create empty Active session** and **Rename
selected ID** with bounded durable names and optimistic revisions. These are
also available through the bounded exact commands below, but not model tools. A name never selects authority,
and the selected window never redirects global commands. Creation grants no
execution permission; rename/browse never resumes or changes approvals.
Native Sessions additionally offers separate
[preview/confirmation for logical disposition](windows-and-tray.md#logical-session-disposition).
It removes addressed live authority rows, not recoverable copies or full
history. No typed/voice `session delete` or model deletion tool is admitted.

### Review one exact session's logical disposition

`review session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` opens the existing private native review for that exact observed identity and revisions. Typed input or voice activated with the **current** assistant name may launch it; names, selected rows and the current question are never selectors ([grammar](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs)).

The complete native preview displays the exact ID, label, generation, metadata revision, inventory counts and the existing logical scope, retained tombstone/provenance and exclusions. Opening the preview speaks no private inventory and sends nothing to a model ([shared preview](../src/Kora/SessionsViewModel.cs), [routing](../src/Kora.Application/ViewModels/MainViewModel.SessionDispositionReview.cs)).

Review removes nothing. Separately choose **Confirm logical disposition**, or use `confirm session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` matching the already-open preview. Original typed input and current-name activated voice share the same single-use confirmation. Before a spoken confirmation commits, Kora reads the conversation name, every inventory count and the logical scope/exclusions through the speech/privacy policy. Forbidden or interrupted readback refuses the spoken route. Protected calls refuse command confirmation; changes to source, selection, preview, name, consent or private ownership prevent stale execution. Typed confirmation uses the already-displayed review without speech. Audit retains the actual input channel, never relabels voice as native UI, and contains no conversation content. `session delete` and model deletion tools remain unavailable ([one-shot confirmation](../src/Kora.Application/Hosting/SessionWorkspaceService.Disposition.cs)).

Stale generations/revisions, lost private/native ownership, busy or unbound presentation, cancellation and replaced previews require a fresh review. Review navigation preserves unsent input; the command never saves, submits or discards it ([native launch](../src/Kora/SessionsWindowController.cs), [tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.DispositionReview.cs)).

For the combined running-work operation, original typed or current-name activated voice can open `review session stop-and-delete <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` for the already selected exact conversation.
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

| Command | Actual bounded result |
|---|---|
| `session list [after <exact-id>] [limit <1-50>]` | Active/Done IDs, names, authorization generations and metadata revisions |
| `session status <exact-id>` | Exact authority and optional durable name; not inferred runtime progress |
| `session inspect <exact-id> [tasks\|questions] [after <exact-id>] [limit <1-50>]` | A page of existing task IDs/request IDs/states/revisions/origins or question IDs/revisions/states |
| `session create "<name>"` | Empty named Active session with a fresh host-owned ID |
| `session rename <exact-id> <generation> <metadata-revision> "<name>"` | Rename only, including a Done session |
| `session done <exact-id> <generation>` | Guarded idle lifecycle transition; not cancellation or proof of success |
| `session resume <exact-id> <generation>` | Explicit Active transition; never reruns work or revives approvals |
| `session history <exact-id> [after <generation>:<snapshot>:<sequence>] [limit <1-50>]` | Passive ordered host interaction history with stable exact citations; no control intent or activity extension |
| `session get <exact-id> <event-id>` | One exact history event belonging to that session, or explicit unknown; never name lookup or replay |
| `session search <exact-id> [after <generation>:<snapshot>:<sequence>:<query-digest>] [limit <1-50>] "<query>"` | Passive lexical search of committed retained fields, exact receipt citations and explicit bounded-scan gaps/omissions |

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

The separate [exact-conversation search](#search-one-explicitly-addressed-retained-conversation) and native [selected-conversation search](windows-and-tray.md#search-one-exact-retained-conversation) search actual retained USER bodies and typed HOST outcomes.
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

For Search/Next, complete answer inspection and Cancel/Clear in the existing role selector, see [native assistant search](windows-and-tray.md#search-retained-assistant-answers). Deterministic coverage includes [grammar/role isolation](../tests/Kora.Core.UnitTests/Conversation/AssistantConversationSearchTests.cs), [continuations/budgets/revocation](../tests/Kora.Application.UnitTests/Hosting/SessionWorkspaceServiceTests.AssistantSearch.cs) and [private restart/native inspection](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AssistantSearch.cs).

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

| Command | Actual bounded result |
|---|---|
| `task help` | Syntax and availability |
| `task status <session-id> <task-id>` | Exact durable state/revision, session generation, source/current-run and pending/terminal question distinctions |
| `task inspect <session-id> <task-id>` | The same complete bounded authoritative record, not inferred progress or remaining steps |
| `task cancel <session-id> <task-id> <task-revision> <generation> <question-id> <question-revision>` | Atomically cancel only admitted current-run local-version work still waiting before dispatch |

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

## Settings and guidance tasks

### Inspect or change an admitted appearance option

- **list appearance settings**
- **get appearance.theme**
- **status appearance.reader-text-scale**
- **set appearance.reader-text-scale to 200**
- **set appearance.theme to dark**
- **reset appearance.theme**

Substitute one of the twelve exact IDs in [Appearance settings](settings.md#appearance).
The configured assistant-name prefix is supported for typed input and activated
voice. Exact spoken names also work: replace dots/hyphens in the ID with
spaces, for example **"Kora, set appearance theme to dark"**.
Capitalization is ignored, but this typed value grammar deliberately
preserves signs and decimal punctuation: `-10` and `1.5` are rejected, never
normalized into valid integers. Use numeric whole numbers without appended
units, `system`/`light`/`dark`, or `true`/`false`. Extra words, invented IDs,
relative changes in this ID grammar and invalid ranges produce local clarification, without
model/network interpretation. Changes and per-option reset share the direct
UI service, domain validation, revision check, atomic persistence, audit and
live notifications. There is no whole-profile reset or undo, model tool
exposure, arbitrary JSON patch or configuration-file editing authority.

### Natural exact app theme and native reader text scale

Original typed input also accepts these whole-utterance commands; voice requires the **current configured assistant-name prefix**, for example **"Kora, use dark mode"** ([parser](../src/Kora.Application/Configuration/NaturalAppearanceCommand.cs)):

- **use dark mode**
- **use light mode**
- **use system theme**
- **use reduced motion**
- **follow system motion**
- **get reader text scale**
- **status reader text scale**
- **reset reader text scale**
- **set reader text scale to &lt;integer&gt; percent**
- **increase reader text scale by &lt;positive integer&gt; percentage points**
- **decrease reader text scale by &lt;positive integer&gt; percentage points**

Reader scale is inclusive 75–200 percent; reset restores 100. An increase from 150 by 25 percentage points requests 175, not 187.5.
Relative resolution reads fresh confirmed state at execution, uses checked arithmetic and the registry's validation, then submits the existing revision-bound proposal.
A concurrent revision refuses instead of overwriting or recalculating ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs), [proposal](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs)).

Capitalization and outer whitespace are ignored. Number words, signs, decimals, vague pronouns, selected-window inference, extra clauses and substring commands are not accepted as changes.
Invalid results clarify without clamping. Missing/corrupt/unconfirmed evidence is never guessed; an absent preference uses only the service-confirmed declared default
([parser](../src/Kora.Application/Configuration/NaturalAppearanceCommand.cs), [confirmed state](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs)).

These aliases use the same admitted service, atomic preference/audit path and live notifications as exact IDs and native controls.
They change only Kora's app theme, bounded native reader content typography or presence particle-motion preference: no OS/global UI scale, new content access, permission, speech/caption enablement or model-derived authority
([executor](../src/Kora.Application/ViewModels/MainViewModel.Appearance.cs), [reader scope](../Design/Information_Display.md#bounded-native-reader-text-scale)).

**Use reduced motion** sets `appearance.reduced-motion` to true; **follow system motion** sets it to false. False/reset follows Windows and cannot enable motion against a Windows reduced-motion request. Both use the same validated, audited preference as the native checkbox. Exact **get/status/set/reset appearance.reduced-motion** and its spoken target **appearance reduced motion** also work ([registry](../src/Kora.Core/Configuration/AppearanceOptionRegistry.cs), [precedence](../src/Kora.Core/Configuration/ReducedMotionSettings.cs)).

### Inspect or change an exact output choice

Audio **output endpoint** preference changes are separate:

- **list output settings**
- **get speech.output-device**
- **status speech.output-device**
- **set speech.output-device to &lt;exact presented endpoint ID&gt;**
- **reset speech.output-device**

Discover first, then use one exact ID; no name/index/fuzzy alias is accepted.
Native Settings uses the same admitted choice/save/reset workflow. System is
`system-default`; reset removes only Kora's output override. These commands never
play audio, change Windows defaults/volume, grant consent or answer an approval.
Protected/unknown calls block original voice-channel mutations. Stale choices,
ownership/privacy changes and failed evidence require explicit refresh/recovery.

### Inspect or change Kora playback volume

- **list volume settings**
- **get speech.playback-volume**
- **status speech.playback-volume**
- **set speech.playback-volume to 30**
- **reset speech.playback-volume**
- **speak louder**
- **speak quieter**

Canonical integer 0-100 (no signs, padding, fractions, percent suffix or leading zeros); default/reset 100. Zero prevents synthesis and retains full visual output. Changes never alter global/call volume, test audio, reopen capture or replay output.
The exact aliases move the freshly admitted desired volume by **up to 10 percentage points** ([domain step](../src/Kora.Core/Configuration/PlaybackVolume.cs#L21)).
A final shorter step explicitly reports `saved-upper-boundary` (100) or `saved-lower-boundary` (0); already at that bound reports `unchanged-upper-boundary` or `unchanged-lower-boundary` without writing or auditing a successful change ([shared action](../src/Kora.Application/Configuration/PlaybackVolumeConfigurationService.cs#L86)).
The complete result includes `adjustment.previousPercent` and `adjustment.currentPercent` alongside exact desired/effective percent and saved source: for example, 95 becomes 100, not 105; 5 becomes 0, not -5. [Boundary-result tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.RelativeAudio.cs) check both old/new values and the unchanged follow-up.
Current-name activated input is supported; protected/Unknown original-voice
writes refuse. Input is at most 1,024 UTF-8 bytes including the prefix and
rejects controls; complete result at most 64 KiB.
See [controls and option-specific recovery](settings.md#kora-playback-volume) and
[shared preference admission](settings.md#preference-changes-and-recovery).

### Review one retained assistant Kora volume suggestion

- **review volume suggestion**
- **confirm volume change**
- **cancel volume review**

Typed and current-name ACTIVATED routes use the pinned exact successful
Active-session answer, not latest-message guessing. The entire answer must be
`set speech.playback-volume to <canonical integer 0-100>`. Review is inert;
confirmation is separate, fresh and expires after 60 seconds. Expanded/compact
Sessions offer the same exact-answer review and confirmation. Original voice
at any stage remains voice-restricted under protected/unknown call policy.
Source/session/privacy/ownership/channel/call/settings changes retire authority;
no replay, audio test, other-setting or system/device/call volume mutation.
See [complete review and recovery](settings.md#review-an-assistant-kora-volume-suggestion).

### Inspect or change Windows-native speech rate

- **list rate settings**
- **get speech.windows-rate**
- **status speech.windows-rate**
- **set speech.windows-rate to -10**
- **set speech.windows-rate to 0**
- **set speech.windows-rate to 10**
- **reset speech.windows-rate**
- **speak faster**
- **speak slower**

Canonical integer **-10..10**, normal/default/reset **0**. Negative nonzero
signs only; no plus, negative zero, padding, fractions or suffix. Windows
provider-native rate, not percentage or words/minute.
**Kokoro is unsupported and unchanged**; no provider switch, trial or replay.
The exact aliases move the freshly admitted desired Windows rate by **1 native unit** ([domain step](../src/Kora.Core/Configuration/WindowsSpeechRate.cs#L21)).
The complete relative result includes `adjustment.previousNativeRate` and `adjustment.currentNativeRate`; no-op and denied results disclose the actual unchanged value, not an uncommitted target ([result](../src/Kora.Application/Configuration/WindowsSpeechRateState.cs)).
Reaching -10/10 explicitly reports `saved-lower-boundary`/`saved-upper-boundary`; already at that bound reports `unchanged-lower-boundary`/`unchanged-upper-boundary`, with no write or successful-change audit ([shared action](../src/Kora.Application/Configuration/WindowsSpeechRateConfigurationService.cs#L118)).
Current-name activated input is supported; protected/Unknown original-voice
writes refuse. Input is at most 1,024 UTF-8 bytes including the prefix and
rejects controls; complete result at most 64 KiB.
See [controls and option-specific recovery](settings.md#windows-native-speech-rate) and
[shared preference admission](settings.md#preference-changes-and-recovery).

### Inspect or change Kora's response-window visibility preferences

- **list response window settings**
- **get response-window.always-show** / **status response window always show**
- **get response-window.topmost** / **status response window topmost**
- **set response-window.always-show to true** / **set response-window.always-show to false**
- **set response-window.topmost to true** / **set response-window.topmost to false**
- **set response-window.topmost to never** / **set response-window.topmost to compact**
- **set response-window.topmost to expanded** / **set response-window.topmost to always**
- **reset response-window.always-show** / **reset response-window.topmost**
- **keep responses visible** / **allow responses to hide**
- **keep response window on top** / **stop keeping response window on top**

These are complete exact utterances, optionally prefixed with the current assistant name: **"Kora, keep responses visible"**. Canonical targets also accept the exact spoken names **response window always show** and **response window topmost**.
Visibility accepts **true** or **false**. Topmost accepts **never**, **compact**, **expanded** or **always**, with **true**/**false** retained as **always**/**never** aliases; relative/fuzzy targets, implicit selected windows and compound instructions are rejected ([grammar](../src/Kora.Application/Configuration/ResponseWindowCommand.cs)).

Results appear in the transcript without speech, reopening a response, replacing a pending question/approval or sending text to a model. Malformed reserved commands clarify before question/approval/model routing.
Changes require the owning unlocked host and no pending question/approval or competing preference write ([dispatcher](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs)).

Only Kora's addressed device-local preference changes. Reset restores **AlwaysShow=false** or **Topmost=CompactOnly**, preserving the companion, saved position and response timeout. AlwaysShow prevents inactivity hiding of an already admitted response; it cannot reveal dismissed, private, revoked or retired content ([workflow](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs)).
Topmost is not a Windows-wide setting or foreground/activation authority ([native window](../src/Kora/ResponseWindow.axaml.cs), [defaults](../src/Kora.Core/Configuration/ResponseWindowSettings.cs)).

Missing preference files use declared defaults without claiming a save. Malformed, externally changed or uncertain saved evidence is explicitly unavailable: inspect the saved state and audit receipts before repair/restart and initiate a fresh request.
No automatic rewrite, default-save, rollback or retry is claimed ([confirmation and commands](../src/Kora.Application/ViewModels/MainViewModel.ResponseWindowCommands.cs), [audited writer](../src/Kora.Application/ViewModels/MainViewModel.Preferences.cs)).

### Review one retained response-timeout suggestion

Use `review response timeout suggestion` to review the exact host-pinned successful answer, then separately `confirm response timeout change` or `cancel response timeout review`. Activated voice requires the current assistant-name prefix. Both conversation windows also offer **Review setting suggestion...** on the exact retained answer ([shared route](../src/Kora.Application/ViewModels/MainViewModel.ResponseTimeoutSuggestions.cs)).

The answer must be one exact `set appearance.response-timeout to <integer>` using canonical digits, 1-60 seconds. It changes only the existing response-window inactivity hide delay, not provider deadlines or Always show. Review saves nothing; original-channel call policy, source, preference, privacy and host checks remain required through commit ([review and recovery](settings.md#review-a-response-timeout-suggestion)).

**Exact per-setting suggestion review**

Use `review setting suggestion <exact registered ID>`, then separately `confirm setting change <exact registered ID>` or `cancel setting review <exact registered ID>` for appearance, detail presentation, quiet hours, capture timings and the ordinary-turn check-in interval. These commands select one member of the fully validated host-pinned successful answer, never all members. Voice uses the current name, complete policy readback and fresh source/host/call/setting admission ([supported IDs and restrictions](setting-proposals.md#exact-per-setting-commands)).

**Check-in interval suggestions**

An original local user can choose **Review setting suggestion...** on an exact
successful retained answer containing `set work.active-deadline-minutes to 10`
(canonical whole minutes 1-60), or `reset work.active-deadline-minutes`.
Review shows actual saved/default, effective and proposed values and future-only
device-local scope; separately confirm or cancel in the same current native
surface within 60 seconds. The model never executes the suggestion.
Confirmed audited atomic write/readback is required before future dispatch
consumes it. Running turns keep the interval they started with. Stale sources,
returned surfaces, changed authority or uncertain saves require inspection,
not retry, rollback, interval undo or default success.
The exact per-setting route above also provides typed/voice review and separate confirmation
([complete review](setting-proposals.md), [direct controls](settings.md#ordinary-turn-check-in-interval)).

### Detail presentation preference

These exact commands share the native reviewed preference workflow. Prefix activated voice with the current assistant name. Set/reset stage a review only; confirmation is separate ([parser](../src/Kora.Application/Configuration/DetailPresentationCommand.cs), [interaction](../src/Kora.Application/ViewModels/MainViewModel.DetailPresentation.cs)).

```text
get responses.detail-presentation
status responses.detail-presentation
set responses.detail-presentation to Offer
set responses.detail-presentation to LinkOnly
set responses.detail-presentation to OpenAutomatically
stop asking about details
offer detailed results
always open detailed results
reset responses.detail-presentation
confirm detail presentation change
cancel detail presentation change
```

Offer remains the default; reset saves Offer. LinkOnly suppresses cues on future publications. OpenAutomatically opts into nonactivating foreground automatic opening, with no new question or background/history replay ([shared policy](../src/Kora.Application/Configuration/DetailPresentationConfigurationService.cs), [bounded native admission](../src/Kora/ResponseWindowController.AutomaticDetails.cs)).

**Open details**, `open current response details` and selected-session detail commands retain their existing source/privacy admission. One-off acceptance or decline never saves a preference; protected-call voice writes remain denied ([manual route](../src/Kora.Application/ViewModels/MainViewModel.CurrentResponse.cs), [detailed boundaries](settings.md#detailed-result-offers)).

#### Future final-answer Markdown display default

These exact original typed commands share **Settings > Responses > Future final-answer Markdown Details**. Activated voice requires the current assistant-name prefix. Set and reset prepare an exact review; Save is separate ([parser](../src/Kora.Application/Configuration/MarkdownDisplayCommand.cs), [reviewed writer](../src/Kora.Application/Configuration/MarkdownDisplayConfigurationService.cs)).

```text
get responses.markdown-display
status responses.markdown-display
set responses.markdown-display to Source
set responses.markdown-display to Rendered
reset responses.markdown-display
review markdown display change
confirm markdown display change
cancel markdown display change
```

**Rendered** is the legacy missing-file default; reset reviews Rendered. The device-local choice applies only to NEW already-admitted final-answer/retained-assistant Markdown Details, in either native reader. Existing exact viewers preserve their mode and Find position. Saving neither opens a result nor changes active viewers. A malformed, unconfirmed or externally changed preference is explicitly unavailable, never implicitly Rendered ([scope and recovery](settings.md#future-final-answer-markdown-details)).

Embedded help, original USER/history/context readers, raw file previews, plain text, HTML, Mermaid and browser renderers remain unchanged. This preference grants no source access, consent, export, clipboard, link or model authority.

### Inspect or change the device-default response mode

- **list response settings**
- **get responses.default-mode**
- **status responses.default-mode**
- **set responses.default-mode to Hybrid**
- **set responses.default-mode to VoiceOnly**
- **set responses.default-mode to VisualOnly**
- **reset responses.default-mode**

Natural exact aliases use the same SET operation, not a toggle or playback command:

| Exact phrase | Equivalent |
|---|---|
| **use visual responses** | `set responses.default-mode to VisualOnly` |
| **use spoken responses** | `set responses.default-mode to VoiceOnly` |
| **use spoken and visual responses** | `set responses.default-mode to Hybrid` |
| **check response mode** | `get responses.default-mode` (desired/effective mode, availability and live output policy) |

Aliases are case-insensitive with an optional current assistant-name prefix, but no extra words, punctuation or internal whitespace repair. Reserved malformed variants clarify locally; they never answer a pending decision or reach the model. **be quiet** and **stop speaking** remain stop-playback commands; **mute** is not a response-mode alias.
These aliases do not claim the separate `speak louder`, `speak quieter`, `speak faster` or `speak slower` controls.
See the [exact parser and conflict tests](../tests/Kora.Application.UnitTests/Configuration/ResponseModeCommandTests.cs).

Exact case-insensitive Hybrid / VoiceOnly / VisualOnly; default/reset Hybrid. Save changes only the device default, not queue/task overrides or mandatory call/privacy/full-visual recovery. No autoplay, replay or capture.
Mode changes affect future eligible responses only: no sample speech, provider/output-device change or global/call volume change. VoiceOnly never overrides call/privacy suppression, speech caps or required visual recovery, and does not establish speaker identity.
Native selection, enum syntax and aliases retain the same fresh choice/revision, original-origin admission, audit and atomic save/readback. Results disclose desired/effective/outcome; stale or unconfirmed state refuses rather than reporting success ([route and refusal tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.NaturalResponseMode.cs)).
Current-name activated input is supported; protected/Unknown original-voice
writes refuse. Input is at most 1,024 UTF-8 bytes including the prefix and
rejects controls; complete result at most 64 KiB.
See [controls and option-specific recovery](settings.md#device-default) and
[shared preference admission](settings.md#preference-changes-and-recovery).

### Inspect or change an installed speech choice

- **list speech settings**
- **get speech.provider**
- **get speech.voice**
- **set speech.provider to windows-sapi**
- **set speech.voice to kokoro / af_heart**
- **reset speech.provider**
- **reset speech.voice**

Use the installed IDs actually listed on your device. Exact spoken option
names, such as **speech provider**, and the configured assistant-name prefix
also work. Voice choices use `provider / ID`, or an unambiguous exact voice ID;
selecting a voice explicitly selects that provider too. IDs are not guessed,
translated or case-normalized, and unknown or unavailable choices do not
trigger a model, download or substitute. The command bound is 320 characters
after the optional name prefix; voice IDs are at most 256 characters.

Provider set/reset also restores that provider's advertised default voice;
provider reset chooses Windows. Voice reset restores only the current
provider's advertised default. An unavailable default requires an explicit
installed voice choice. Status reports saved/desired/effective values,
revision and recovery. Protected calls reject original voice-channel set/reset,
including a later UI confirmation; a new eligible Settings/typed request is
required. Rate and model settings tools are not added; volume uses the
independent exact commands above.
See [the shared native controls](settings.md#speech-provider).

### Inspect or lower spoken summary caps

- **show spoken summary limits**
- **set spoken summary sentence limit to 2**
- **set spoken summary word limit to 40**
- **reset spoken summary sentence limit**
- **reset spoken summary word limit**
- **list speech settings**
- **get speech.summary-sentences**
- **get speech.summary-words**
- **set speech.summary-sentences to 2**
- **set speech.summary-words to 40**
- **reset speech.summary-sentences**
- **reset speech.summary-words**

Natural aliases are exact whole utterances. Typed input accepts an optional current-name prefix; activated voice requires it ([dispatch](../src/Kora.Application/ViewModels/MainViewModel.cs)).

Use canonical decimal integers, without signs, leading zeroes, fractions or word numerals; no relative "be brief" interpretation is added. Malformed reserved aliases clarify locally ([parser](../src/Kora.Application/Configuration/SpeechCommand.cs)).

These commands change future ordinary-speech admission budgets, not the current answer or an instruction to speak now. Pending questions/approvals remain untouched; finish or cancel them first. Discovery and acknowledgements remain visual, with no new speech, regeneration or replay ([shared dispatch](../src/Kora.Application/ViewModels/MainViewModel.SpeechConfiguration.cs)).

The exact spoken names **speech summary sentences** and **speech summary words**
also work, with the configured-name prefix for activated voice.
Values are exact positive integers: sentences **1-3**, words **1-80**.
Defaults are **3 sentences / 80 words**. Reset changes only that cap.
These device-local settings share the installed-speech workflow, original-channel
call/privacy/ownership gate, revisions, audit and live Settings notifications.
Neither command permits a model interpretation, extra model call or asset change.
Ordinary speech includes the title and retained warnings and must fit both caps.
Over-cap results remain fully visual with an explicit refusal status, never
truncated. Exact approval/question readback retains its own mandatory bounds.
See [counting and recovery semantics](settings.md#spoken-summary-limits).

### Review one retained assistant speech limit suggestion

- **review speech limit suggestion**
- **confirm speech limit change**
- **cancel speech limit review**

These exact commands bind only the host-pinned successful answer from your
explicit completed Active-session `session request`, never the newest message,
current selection or model-claimed identity. Activated voice requires the current
assistant-name prefix. Review shows both complete current/proposed caps,
saved/default provenance, unchanged companion, shared device-local scope and
next-ordinary-speech timing; confirmation must be a separate fresh input.
No review, expired/changed source, pending question/approval or denied original
channel means no write. The host retains original voice classification even
after typed/native confirmation. A generic "yes" does not confirm.

Alternatively use **Review setting suggestion...** on an exact answer in
Sessions/compact view and its separate **Confirm exact setting change** or
**Cancel setting review** buttons. This changes only one existing cap through
the shared audited settings service; it never speaks/replays the current answer,
reruns a model, installs a provider or grants model write authority.
See [the full review and recovery rules](settings.md#review-an-assistant-speech-limit-suggestion).

**One retained Reset suggestion**

The complete model answer may be exactly `reset <exact registered ID>`, for example `reset speech.playback-volume`.
It remains inert: choose **Review setting suggestion...**, inspect the host-resolved current/default outcome and scope, then separately **Confirm exact setting change** or **Cancel setting review** ([Reset contract](setting-proposals.md#propose-one-reset)).

Existing speech-limit, volume, Windows-rate and response-mode review/confirm/cancel commands also handle Reset from their exact retained source. The exact per-setting commands above additionally handle supported appearance, detail, quiet-hours, capture and check-in Reset suggestions ([review owner](../src/Kora.Application/ViewModels/MainViewModel.VoiceCaptureTimingSuggestions.cs)).
No model-supplied default, generic setting write, batch, channel override or model undo authority is admitted ([channel and recovery rules](setting-proposals.md#activated-voice-and-mandatory-exceptions)).

#### Reviewed manual startup and microphone commands

Use `review manual startup tray`, `review manual startup workspace` or `review manual startup reset`, then separately `confirm manual startup change` or `cancel manual startup review`. Voice requires the current name and complete policy readback; only future supported manual-launch presentation changes, not a launch, focus, conversation read or listening permission ([startup owner](../src/Kora.Application/ViewModels/MainViewModel.StartupPresentation.cs)).

With existing microphone consent and permitted capture, use `microphone status`, `review microphone selection <exact listed device ID>`, `review microphone consent` or `review listening recovery`. State changes need a separate `confirm microphone change`; `cancel microphone review` changes nothing. First or withdrawn consent still requires the native click. Voice cannot grant missing consent or start capture after withdrawal; changing the device saves only its preference and keeps capture held. A listening-stop hold has no acoustic command channel: use the typed recovery review while capture is closed ([microphone owner](../src/Kora.Application/ViewModels/MainViewModel.MicrophoneVoice.cs), [consent boundary](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).

### Open settings
- **open settings**
- **show Kora settings**
- **show settings**
- **open preferences**
- **change settings**
- **settings**

### Open the user guide
- **open documentation**
- **show documentation**
- **show the user guide**
- **open the user guide**
- **open the manual**
- **show me the instructions**

### Open setup and readiness
- **open setup**
- **configure Kora**
- **show what you need**
- **set up local models**
- **check setup**
- **show readiness**
- **check dependencies**
- **review local model setup**

Opening setup shows readiness; it does not install a model without approval.

### Show supported commands
- **what can you do**
- **help**
- **show supported commands**
- **list commands**
- **what commands do you know**
- **what can I say**
- **show me what you can do**

## Information and task-control tasks

### Show the running version
- **what version are you running**
- **show your version**
- **what version is this**
- **tell me your version**
- **which version of Kora is this**

**Settings > Readiness > Question diagnostics > Review local version (native question)** offers an explicit
mouse/keyboard-only route using the same durable local version-query context.
It does not need voice consent, a microphone, a model or network access.
The native window names the original session/task/question, revision and
expiry. Choose **Show local version**, then **Submit answer** to read the
running version and private-storage disclosure. No choice is preselected.
**Save draft** records the current answer without submitting. **Review exact
record** is passive inspection, not approval or execution. **Cancel question**
is explicit; Close/Escape only closes presentation. Stale, expired or
privacy/ownership-unavailable targets cannot be answered.

**Settings > Readiness > Question diagnostics > Return to local-version question** returns to that same still-live original version wait after Close/Escape, restoring only its committed draft and current revision. Unsaved edits/review clear on close. The original five-minute expiry continues while hidden; return creates no new query/question/grant or dispatch and never extends activity.

An already-open exact card activates; Sessions selection cannot retarget it.

Storage/audit failure never reports a successful query. Recovery becomes Unavailable after expiry, privacy/ownership loss, changed authority, cancellation, original completion or restart: inspect read-only status and start a fresh review after resolving the blocker. Kora never automatically retries or rehydrates old work.
Explicit cancellation atomically commits the original task and question as Cancelled before dispatch. Unfinished intent-only work recovers as Interrupted; dispatched uncertain work remains Unknown, without replay. This bounded route does not
enable general effect approvals, change legacy grants or replace the ordinary
version phrases above. Desktop/screen-reader/speech acceptance is not yet
claimed from the automated tests.

### Show activity and the setup queue
- **what are you currently working on**
- **what are you doing**
- **what do you have left to do**
- **what are you working on**
- **what tasks are left**
- **show the task queue**
- **show setup status**
- **what is your status**

### Show current-task progress
- **what is the current task status**
- **what is the current task progress**
- **how far along is the current task**
- **show task progress**
- **show current task status**
- **how is the current task going**
- **what's the progress of the current task**
- **how much of the current task is done**
- **how is setup progressing**

Current-task status reports the active setup stage and any measured download
percentage, or the next setup item requiring action when nothing is running.
It does not invent a completion percentage when the operation provides only
stage updates.

### Cancel the active task
- **cancel task**
- **cancel current task**
- **stop**
- **cancel the current task**
- **stop the current task**
- **stop current task**
- **cancel the download**
- **stop generating**

While a local model request is generating or any response is being spoken, the
response window also shows a separate **Cancel task** button. It stops the
current model request or speech playback; press **Esc** for the same action
while the button is visible. **Dismiss** hides the response without cancelling
model work or stopping speech. **Stop speaking** is the explicit speech-only
command; spoken interruption requires an eligible original session and a
separately qualified input profile.

### Stop speech playback
- **stop speaking**
- **stop talking**
- **be quiet**
- **stop reading aloud**
- **stop the voice**

Ordinary response and preview playback keep **Stop speaking** available while
the speech provider reports active output, including after its operation returns.
If Stop fails, is cancelled or returns with playback still active, Kora reports
unconfirmed release rather than silence. Native and tray Stop remain available
for recovery; no new speech or automatic replay is started before release.

For a retained-answer reading, typed stop validates the original foreground
conversation and exact playback; native **Cancel reading** is also available.
Spoken stop uses the session and playback captured at explicit PTT activation,
never whichever session is selected later. The shipped Windows input profile
does not yet qualify capture during speech, so this spoken path remains
unavailable without opening capture or stopping playback. See
[exact-session interruption and recovery](voice-and-audio.md#exact-session-speech-interruption).

**Stop** cancels the active task; it does not mean stop speaking. Use one of
the speech-playback phrases to stop the voice instead.

### Answer a running-turn check-in

- **keep going**
- **keep going for 10 minutes** (whole minutes 1-60)
- **keep going until done**
- **stop this turn**

These answer the single check-in shown when an ordinary turn has run for the
[check-in interval](settings.md#check-ins-while-a-turn-runs). Voice needs the
assistant-name prefix; Kora reads back the exact turn first. With no waiting
check-in, or more than one, the reply is refused and every turn keeps running.

### Disable listening for this run

- **stop listening**
- **disable listening**

The current assistant-name prefix is optional for typed/already activated input. These exact phrases reserve a privacy-reducing stop before pending answers/approvals and use the same action as native/tray Disable listening ([stop action](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).
Native release is awaited; uncertain release is explicit. No task is cancelled or decision approved. Saved consent is retained. A new deliberate PTT gesture can capture one command after confirmed release and current gates; native Enable listening restores readiness separately ([stop semantics and evidence](voice-and-audio.md#exact-stop-listening)).

## Windows session task

### Stop all submitted work

- **stop all work**

Review the complete host-produced set across sessions and separately confirm
through the original input channel. Pending originals are withdrawn; running
originals are cancelled and physically joined with retained terminal readback.
Already admitted finite compatibility reads finish and join, rather than being
reported as cancelled. Cancel or stale authority before acceptance requests no
stop. Partial or unconfirmed outcomes remain explicit.

Kora stays open, preserving unsent text, editors, history and grants. Existing
per-conversation cancellation holds still require fresh Resume; stopped work is
never replayed. Model suggestions and reusable grants cannot authorize Stop All.

### Lock Windows
- **lock the machine**
- **lock my computer**
- **lock windows**
- **lock this computer**
- **lock my PC**
- **lock my screen**
- **lock this workstation**

Voluntary lock uses the [same exact bundled gate](skill-and-task-execution-design.md#script-preserving-fixed-action-bridge) as fixed shutdown/restart.
Its installed contained runtime is unqualified, so direct commands and model-proposed Lock open source inspection and report unavailable without calling a legacy native handler. A missing exact host owner also reports unavailable.
When independently qualified, the implementation requires the exact package grant and current Windows authority, joins private resources and reports request acceptance rather than claiming physical lock completion.
This intentionally replaces immediate direct Lock and the separate named model-action approval: intent alone is not permission. Direct typed, activated voice, native UI and model proposals reach the same exact review. Existing named Session/Always preferences cannot authorize it or become exact grants. Fresh script grants still require native controls; that answer preserves a voice request's original channel and call restrictions. Applicable exact grants retain their Once/Session/Always rules. No standalone native-only implementation is enabled.

## Protected power-proposal tasks

### Propose a computer shutdown
- **shut down the computer**
- **shut down this machine**
- **power off the computer**
- **turn off my computer**
- **shut down my PC**
- **power down this computer**

### Propose a computer restart
- **restart the computer**
- **reboot this machine**
- **restart windows**
- **reboot my computer**
- **restart my PC**
- **reboot the computer**

### Cancel a pending power proposal
- **cancel shutdown**
- **cancel that shutdown**
- **cancel computer restart**
- **cancel that reboot**
- **don't shut down the computer**
- **abort shutdown**
- **cancel the reboot**
- **abort restart**

### Show pending power-proposal status
- **what power action is pending**
- **are you about to restart the computer**
- **is a shutdown pending**
- **is a restart pending**
- **show pending power action**

Shutdown and Windows restart open the [exact bundled source review](skill-and-task-execution-design.md#script-preserving-fixed-action-bridge) and report unavailable until the contained runtime is independently qualified. No power operation is sent to Windows.
The implemented boundary requires a package grant, separate original-channel confirmation, a visible cancellable 30-second countdown, physical resource joins and current one-use authority. Named model-action preferences cannot replace these decisions.

## Grant-management tasks

Use **Settings > Approvals > Permission grants...** for
[exact operation grants](settings.md#permission-grants). The legacy named-action
list/edit commands and model grant-change flow are retired; they confer no
authority ([command catalogue](../src/Kora.Core/Commands/BuiltInCommandCatalog.cs)).

## Model execution settings

These exact commands read or change the same device-local choices shown on the
Settings **Models** tab. They work without invoking a model and are available
through typed input or activated voice.

### Show enabled model locations
- **which models are enabled**
- **show model settings**
- **show model configuration**
- **what models can you use**
- **are local models enabled**
- **are hosted models enabled**

### Enable local model execution
- **enable local models**
- **turn on local models**
- **use local models**
- **allow local models**

### Disable local model execution
- **disable local models**
- **turn off local models**
- **stop using local models**
- **block local models**

Disabling local models cancels an in-flight Ollama request. Built-in commands
continue to work.

### Enable hosted model execution
- **enable hosted models**
- **turn on hosted models**
- **use hosted models**
- **allow hosted models**
- **enable cloud models**

### Disable hosted model execution
- **disable hosted models**
- **turn off hosted models**
- **stop using hosted models**
- **block hosted models**
- **disable cloud models**

Hosted execution is disabled by default. Copilot has an explicitly admitted
[live-evaluation setup](copilot-requests.md); this is not production qualification.
Claude is available after you [sign in to Claude](claude-requests.md#sign-in-to-claude).
Enabling hosted models records permission; it neither signs in nor sends a
request, and it does not provide a cloud fallback.

## When a command does not match

An unmatched request first uses the existing session conversation routing.
If that route does not take it, Kora immediately reports **Model request
unavailable. Nothing was sent.** No fallback task, thinking status, speech or
model request starts. Non-prompt artifact commands and legacy clarification
re-entry reject the same way. The unavailable message remains visual even in
voice-only mode ([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs),
[regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ModelActionReview.cs)).

The legacy model action/question/grant/settings-filter proposal workflow is
retired. Existing session conversations, their questions, deterministic commands
and prompt-template artifacts keep their own admission and review
([session routing](../src/Kora.Application/ViewModels/MainViewModel.SessionRouting.cs)).
## Run skills and artifacts

### Edit an owned instruction or literal prompt without a model

Type `instructions editor` or `prompts editor`, or say the same control prefixed
with the current assistant name. Both focus the same native editor with explicit
Instruction/Prompt kind selection. `list`, `create <id>`, `edit <id>`,
`inspect <id>`, `validate`, `compare`, `rebase`, `save`, `copy <new-id>`, `reload`, `discard`, `delete`, `activate`, `disable`, `stop-use` and `cancel`
are the exact controls after either plural kind name. Only create/edit/inspect/copy
accept one canonical file ID; other controls target the open original.
Instructions additionally support `instructions rename <new-id>` and
`instructions recover-rename`. These use the same clean inspected owned source,
complete identity/source/reference review and separate native confirmation for
typed/current-name activated entry. No prompt/profile-original rename, overwrite
or activation transfer is included; see
[owned Instruction rename and recovery](instruction-editor.md#rename-one-owned-instruction).
`instructions validate` / `prompts validate` observes the currently open same-kind supported owned draft/new draft using exact Save preparation, including BOM/native-marker overhead and observed structural/namespace checks. It never opens/switches sources, saves or enables.
The bounded body-free result is historical structural compatibility, not harmlessness, current disk integrity or approval. Source/private/input changes retire it; Save separately revalidates and exactly confirms. No store I/O/reload, revision-preference write/hold, model/network or reference execution is added. See [draft validation](instruction-editor.md#validate-the-open-draft-without-saving).
`instructions rebase` / `prompts rebase` explicitly observes latest for an already open supported same-kind source and reviews complete old/latest/raw bodies. Confirmation rereads the exact observed revision and adopts only that baseline in memory, preserving the raw draft; it neither merges nor saves/enables.
Cancel preserves the prior baseline/draft ([source-preserving Rebase](instruction-editor.md#rebase-the-open-draft-without-saving)).
`instructions restore` (or current-name activated `Kora, instructions restore`) reviews the complete current source versus the previous complete source from the last confirmed changed Save in that same open private owned native-v1 Instruction editor.
A separate normal native Save confirmation creates and reads back a NEW disabled revision. Dirty Save/Discard/Cancel is separate; detected source changes retire restore, never authorize historical overwrite.
No persistent history, profile-original restore, old grants or activation return ([complete interaction and volatile limits](instruction-editor.md#restore-the-last-confirmed-save-in-this-editor)).
**Disable reviewed use** / `instructions disable` or `prompts stop-use` separately confirms the clean inspected canonical native v1 owned source/kind/digest/native revision. It durably withdraws new selections without writing/deleting/unregistering the source.
Disabled files stay inspectable/editable. Dirty drafts remain intact with an explicit Save/Reload prerequisite; current-name activated controls focus the same native confirmation, never voice-only approval.
Already captured reasoning keeps immutable content; pending unadmitted questions/action choices expire without dispatch or retargeting. Mandatory access/privacy/action/egress checks remain. Reload/restart/restored bytes cannot re-enable use: require fresh exact review. Failed audit/state readback reports held/unavailable recovery, not success or rollback.
No paths or body dictation are accepted. Save/Delete and separate exact-use review
remain native; detected conflicts offer Reload/Overwrite/Cancel. See
[native editor and limits](instruction-editor.md).
`copy <new-id>` reviews a same-kind supported native v1 owned original and its current draft, then creates a separate disabled owned file without overwriting. The original source/draft stay open and untouched; independently inspect/review the destination before explicit use. Profile-original editing and profile forks remain unavailable.
`instructions list` / `prompts list` also exposes the selected kind's owned metadata search and observed-use filters in that same native editor. There is no typed/voice search grammar: use the native query/filter controls after List, or the existing exact `inspect <id>` route.
Filters/search/page changes are in-memory and preserve the open original/draft. Row inspection refuses stale snapshot/digest/native identity instead of following a same-name replacement. Observed catalogue use state is not current disk freshness; explicit Refresh/reselect is the recovery path. See [inventory limits and controls](instruction-editor.md#search-observed-owned-metadata).

### Explicitly select a saved revision

Enabled native owned-v2 prompts open the private required-input form through exact typed/current-name activated selection. Values use the displayed fields or **Speak input**, never inline commands. The open form accepts `prompt form preview`, `prompt form target <exact Active session name>`, `prompt form review`, then separately `prompt form confirm` or `prompt form cancel` ([grammar](../src/Kora.Core/Commands/PromptFormVoiceCommand.cs)).

Use the current assistant-name prefix for activated voice, for example `Kora, prompt form target Research`. Names match exactly, including case and punctuation; missing or duplicate Active names refuse without fallback. Voice preview/review reads the complete expanded USER request through the speech/privacy policy; forbidden or incomplete playback refuses the spoken route. Review includes the exact target, expansion digest and retention warning. Command confirmation must use the same channel within 60 seconds; native controls remain available ([controller](../src/Kora/PromptParameterController.cs)).

Preview alone submits nothing. Confirmation repeats the existing source/target freshness checks, retains only the expanded USER body and preserves ActivatedVoice in conversation/audit; it grants no model/tool qualification or authentication. Protected calls refuse this route. See [explicit prompt submission](instruction-editor.md#submit-an-expanded-request-to-one-exact-session) and [submission owner](../src/Kora.Application/Definitions/PromptConversationSubmission.cs).

Prompt-template artifacts retain their existing required-input and exact-session
review workflow. Selecting a non-prompt artifact, including `/lock`, `/restart`,
`/shutdown`, instruction or agent entries, immediately reports **Model request
unavailable. Nothing was sent.** Selection never starts legacy inference,
source preparation or action approval
([selection guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).

**Type a slash command**

Type `/` in a chat's message box to see a list of every available bundled and
disk-backed artifact. Continue typing to filter by command name, or type a
kind such as `/skill `, `/prompt `, `/instruction `, or `/agent `. Select an item
with the pointer, or Tab to it and press Enter, to put its command in the message box.

An unknown,
incomplete, or wrong-kind slash command shows an error and is not sent to the
model as an ordinary question.

**Say an artifact command**

Use the configured assistant name for existing activated artifact selection;
non-prompt selection is unavailable, not an action execution route.
Voice artifact requests without
the activation name are rejected in the same way as other free-form voice
requests.

**Where disk artifacts are loaded from**

In **Settings > Artifacts**, choose the content type to see and edit its complete discovery directory list. Add an absolute folder path, or select a location and use **Remove selected** to stop discovering that location without deleting its files ([Settings controls](../src/Kora/SettingsWindow.axaml#L1327)).
The initial list includes Kora's roaming `Skills`, `Instructions`, `Prompts` and `Agents` folders, personal `.copilot/skills` and `.agents/skills`, and the supported VS Code and VS Code Insiders prompt/profile locations. Editor profile roots retain their bounded two-level search; other added instruction, prompt and agent folders are not recursive ([default locations](../src/Kora.Core/Configuration/ArtifactDirectorySettings.cs), [discovery](../src/Kora.Windows/ArtifactDiscovery/WindowsDiskArtifactDiscovery.cs)).
The complete list is bounded to 32 directories per kind, including defaults; MCP retains its separate 16-file limit. Existing saved additions are combined with defaults without writing until you change a setting. Removed defaults remain removed after restart, including an empty list. Embedded definitions are not directory entries and remain available ([preferences](../src/Kora.Application/Configuration/LocalArtifactDirectoryPreferences.cs)).
These settings are separate from the read-only shared skill source
registrations below; registering a shared source does not add it to the model
artifact catalogue.

Disk skills use `SKILL.md`; prompts use `*.prompt.md`; instructions use
`*.instructions.md`; agents use `*.agent.md`. Default and additional
directories use the same bounded UTF-8, YAML frontmatter, traversal, naming,
digest, and catalogue-conflict rules. Skills marked `user-invocable: false` do
not appear. Conflicting command names, IDs, or spoken names fail closed instead
of choosing one source silently. Kora watches configured locations
and automatically publishes a complete valid replacement catalogue after
changes. Invalid or partially written content reports reload failure; retained
historical catalogue data does not keep managed owned instructions/prompts usable.
New/changed managed revisions require separate current-run exact review and native
freshness before explicit selection; old bytes do not restore withdrawn use.
Managed prompts are literal saved user-request content, not system guidance.
No restart is needed. Discovery of an agent artifact neither starts an autonomous
runtime nor restores the retired non-prompt model selection route
([host guards](../src/Kora.Application/ViewModels/MainViewModel.cs)).

Removing a directory immediately retires disk catalogue entries while the remaining sources reload. If that reload fails, removed content is not kept available through the historical catalogue. Saving a Kora-owned copy does not re-add a removed discovery location. Re-add a removed directory before recovering any interrupted definition transaction there ([reload handling](../src/Kora/ArtifactCatalogueReloadService.cs), [transaction recovery admission](../src/Kora.Windows/ArtifactDiscovery/WindowsCustomizationStore.Transactions.cs)).

Changed prompt-template sources retain their existing current-revision review.
The retired non-prompt proposal route creates no named action grants; exact
skill/task invocation remains separately admitted
([fixed package gate](../src/Kora/BundledFixedActionController.cs)).

**MCP server configuration files**

Choose `McpServerConfiguration` in **Settings > Artifacts** to add an absolute
JSON file rather than a directory. Kora also inspects its roaming
`Mcp\mcp.json`, VS Code/VS Code Insiders `User\mcp.json`, and Claude Desktop
`claude_desktop_config.json` when present. Supported files contain exactly one
`servers` or `mcpServers` object. Each entry must declare either a non-empty
stdio `command` or an HTTP/HTTPS `url`.

The settings page shows only the server name, transport, source file name, and
whether it is included at application level. It never displays or sends
commands, arguments, URLs, headers, environment values, or credentials to a
model. Include/exclude is audited and fail-closed, but does not connect to a
server or authorize any capability.

**MCP model operation:** enter the original task and use ordinary **Submit**.
The admitted Settings-selected Ollama or Claude turn may propose one exact MCP
operation. Reuse a current explicit server/account choice or make the native
source choice before any call. Existing exact-operation and result-use reviews,
grants, audited Approve all and availability checks remain mandatory. Direct
Invoke/Read/Preview actions remain separate; the MCP-only model-submit buttons
are removed ([complete interaction](mcp-transport.md#mcp-through-ordinary-submit)).

Cancel or dismiss the discovered-tool selector to end either the model-assisted
or model-free MCP request as cancelled. The connection is closed without asking
for arguments, invoking a tool or calling a model. No tool result or assistant
answer is produced. Changed source, session or approval authority still fails
closed rather than being hidden as a successful cancellation or rollback.

With that exact conversation in the foreground and explicit choices already
made, typed or activated-voice `use selected mcp tool <task>` retains its legacy
separately reviewed local-only operation. `stop mcp` requests cancellation of
that explicit operation; ordinary Submit uses the running-conversation controls.
Commands never choose a default server, account or session
([legacy owner](../src/Kora.Application/Hosting/SessionConversationService.Mcp.cs)).

The shipped HTTPS account/transport broker remains **unavailable until
qualified**. There is no anonymous or ambient-credential fallback or default
integration. Ordinary Submit does not promote old results or enable missing
profiles; app inclusion still does not connect or authorize execution
([MCP availability and separate stdio path](mcp-transport.md)).

### Search admitted skill package metadata

In **Settings > Custom content > Skill packages...**, type a native metadata query, choose **All / Runtime unavailable / Runtime available**, then click **Search**. Search covers bundled declared names, IDs and descriptions only, across the admitted catalogue (at most eight packages). Runtime availability is not instruction compatibility; every current bundled package remains invocation-unavailable ([bundled controls](../src/Kora/SkillPackagesView.axaml.cs), [bounded catalogue](../src/Kora.Core/Skills/SkillPackageCatalogue.cs)).

In **Shared profile sources (read only)**, first explicitly **List selected source**, then use **Search** with **All / Instruction-compatible / Instruction-incompatible**. Matching covers admitted declared name, metadata-qualified source ID/name/version identity when the name is valid, and valid declared description, across at most 32 snapshots from that exact source. Missing metadata is not guessed; files/roots, path-fallback IDs, SKILL.md bodies, manifests and helpers are not searched ([query policy](../src/Kora.Application/Skills/SkillCatalogueSearch.cs)).

Queries are literal ordinal-ignore-case substrings: spaces are significant, with no trimming, wildcards, ranges or Unicode normalization. The bound is 256 UTF-16 units / 512 strict UTF-8 bytes; malformed Unicode, controls, directional/format characters and line/paragraph separators are explicitly rejected. Rejection empties results/selection rather than falling back to All. Typing or changing the filter only edits the draft; click Search to apply it. **Clear** restores empty/All without opening another result ([shared query validation](../src/Kora.Core/Context/LiteralMetadataQuery.cs), [native search](../src/Kora/SharedSkillSourcesView.axaml.cs)).

All includes incompatible/unavailable rows. Shared compatibility is structural instruction-only, not harmlessness, trust, runtime qualification or invocation availability. Search/filter never performs a read, recheck, registration change or withdrawal. An exact surviving selection can remain open; exclusion clears private source/identity panes with an explanation and requires explicit result selection. Initial open/list still selects the first package; refresh/source replacement/withdrawal/failure/privacy/ownership/call change/close clears navigation and retires late callbacks. Queries are not saved or indexed, and no model/tool/typed/voice search route is added ([controllers](../src/Kora/SharedSkillSourcesWindowController.cs), [native behavior tests](../tests/Kora.Windows.IntegrationTests/SkillMetadataSearchWindowTests.cs)).

### Inspect shared profile skills locally

Open **Settings > Custom content > Skill packages...**, then **Shared profile sources (read only)**.
Choose **Choose and register profile root (read only)** and select an exact
bounded local directory below your Windows profile, such as `.agents\skills`.
Kora resolves the profile through Windows Known Folder APIs, not environment
variables or a typed/model-supplied profile override. It never scans the whole
profile. Select a registered root and choose **List selected source**.

Review every compatible or unavailable package with its source ID/file,
declared name/version, exact SHA-256 byte digest, immutable inert SKILL.md text,
tool references, additional uninspected entries and reasons.
**Recheck selected revision** labels a changed live revision stale without
changing the displayed old snapshot; list again for a new review.

To stop Kora reading one source, select its registered metadata and choose
**Withdraw local read consent**. Review and confirm the exact source ID,
profile-relative root and directory identity in the native **Unregister source**
confirmation. This removes only Kora's registration and local inspection
snapshots, not your shared files. Existing volatile shared-skill reviews,
enablement and pending reference-read consent are retired before saving the
withdrawal, even if its final receipt is unconfirmed. No execution or grants
are created or transferred; other source registrations remain intact. Even a missing original folder can
be unregistered without reading or restoring it. A changed registration list
requires refreshing and confirming again. Re-registering the path requires a
fresh folder selection and receives a new source ID; old snapshots do not
regain consent. Refreshing or restoring saved registration metadata cannot
revive old reviews. After fresh registration, separately consent to any declared
reference reads, review the complete revision and enable it again. A reference
read already in progress is still joined; its late result cannot restore use.

The narrow reader requires flat YAML `name`, `version` (for example `1.0.0`)
and `description`. Unsupported metadata/YAML, scripts or extra package files,
executable/unknown fenced code and unresolved references remain unavailable,
not silently omitted. Invalid UTF-8 is unavailable without lossy conversion.
Limits are four roots, 32 packages/256 entries/four directory levels per source,
64 KiB per SKILL.md and 1 MiB instruction bytes per source. Links/reparse points,
hard links, path escapes and removed/replaced/busy sources fail closed.

Registration persists only root consent and directory identity in device-local
atomic preferences. Corrupt/unknown saved registrations block discovery; restore
a verified registration file or the original source explicitly. No silent reset,
repair or rebinding occurs. Closing privacy cancels reads and clears the view.
Withdrawal cancels in-flight inspection/recheck and clears text/hex snapshots
immediately; late results cannot redisplay a removed source. A write, read-back,
audit or admission failure does not prove rollback: the removal may already be
saved. Read authority and the view remain closed after an unconfirmed mutation
until **Refresh registrations** freshly observes valid saved state (or the
host's audit/session evidence boundary is recovered). No successful receipt is
claimed on failure.
For the attempted source, refreshing does not revive its old identity in the
current host: retry unregistering any remaining saved metadata, then select the
folder afresh to obtain a new source ID if you want to grant local reading again.

Registration and inspection alone grant no invocation, egress, approval or bundled trust.
Kora never writes the shared source, fetches references, installs dependencies or executes its scripts.
This is not a harmlessness or complete dependency-inventory certification
([inspection contract](../src/Kora.Core/Skills/SharedSkillSnapshot.cs)).

### Reviewed instruction-only shared skill invocation

Owned packages use the separate exact `owned skill` command family. Additive native v2 authoring uses `owned skill tool web-page-get` (or `owned skill tool none` for unchanged v1), and invocation adds `owned skill url: <absolute-url>` and `owned skill review-tool` before separate enablement/preview/confirmation. These commands do not publish, approve a web action or bypass native confirmations by themselves; see [the complete owned operation](owned-skill-authoring.md#author-and-use-one-host-webpageget-skill).

Native v6 adds `owned skill tool read-only-mcp` with literal declaration fields
`owned skill mcp-server: <sha256>`, `owned skill mcp-source-revision: <sha256>`,
`owned skill mcp-tool: <exact-name>` and `owned skill mcp-schema-digest: <sha256>`.
Save/Reopen remain disabled. In an open v6 Use window, `owned skill mcp-options`
lists existing permitted choices; `owned skill mcp-server: <displayed-server-id>`,
`owned skill mcp-account: <displayed-account-id>` and
`owned skill mcp-arguments: <json>` select exact original inputs before the
existing review-tool/enable/review-use/invoke sequence. Nothing automatically
connects or installs; separate native account/schema/read-only mapping/egress
and result-use approvals remain mandatory.
[Complete owned MCP operation](owned-skill-authoring.md#author-and-use-one-exact-read-only-mcp-skill).

The separate `owned skill workflow` family supports the [complete native ordered observation operation](owned-skill-authoring.md#author-and-run-an-ordered-host-observation-workflow): `create <id> <version>`, literal `name:`, `description:`, `definition:`, `validate`, `save`, `list`, `reopen <id> <version>`, `targets`, `next-targets`, `target <session-id>`, and literal `request:`.
Then use `review <id> <version>`, separately `enable`, explicitly `invoke`, independent `approve-step`/`deny-step` while an exact native step review is pending, `status`, `cancel`, or `close`.
Native Save still has two distinct confirmations. Only the six original read-only observations are admitted, without a model, implicit steps, scripts, external effects or partial success ([exact command grammar](../src/Kora.Application/Skills/ObservationWorkflowCommand.cs)).

For a compatible single-file skill with no declared tools, select **Review selected instruction-only use**.
Review its complete inert instructions, source and version, then separately choose **Enable exact reviewed revision**.
Refresh and explicitly select one existing Active conversation, enter your original request, choose **Review exact invocation** and confirm the exact skill/request/target.
Only a retained answer or a truthful unavailable/failure/cancelled outcome completes use
([native controller](../src/Kora/SharedSkillInvocationController.cs), [workflow](../src/Kora.Application/Skills/SharedSkillInvocationWorkflow.cs)).

Typed and current-name activated voice can perform the same review, enablement and confirmation:

```text
Kora, review shared skill concise-review
Kora, shared skill enable
Kora, shared skill targets
Kora, shared skill target <exact displayed Active conversation ID>
Kora, shared skill request <original prose>
Kora, shared skill review invocation
Kora, shared skill confirm invocation
Kora, shared skill close
```

Use **shared skill next targets** for the next bounded metadata page.
The exact case-sensitive skill name resolves only within the explicitly listed native source; use `name from source <displayed source ID>` when source qualification is needed.
No fuzzy match, model selection, reserved alias registration or implicit conversation creation is admitted.
Initial root registration and discovery remain native-only
([command parser](../src/Kora.Application/Skills/SharedSkillInvocationCommand.cs), [source selection](../src/Kora/SharedSkillSourcesView.Invocation.cs)).

Enablement is memory-only, exact-revision, single-use and expires after two minutes.
Close, privacy/control/call/ownership changes, changed registration or stale source revoke the review; restored old bytes do not revive an observed revoked review.
The complete serialized context must fit the existing 32768-byte envelope; nothing is truncated.
The unchanged original request is retained separately from typed untrusted local-only skill evidence; all tools and hosted fallback are denied.
Unqualified local providers truthfully report unavailable, without installation, network fallback or replay
([review lifetime](../src/Kora.Application/Skills/SharedSkillUseReview.cs), [workflow](../src/Kora.Application/Skills/SharedSkillInvocationWorkflow.cs), [host regression tests](../tests/Kora.Application.UnitTests/Dependencies/ModelTurnHostTests.SharedSkills.cs)).

### Invoke an instruction-only skill by readable name

Enter `use skill <exact declared readable name>`, optionally prefixed with the current assistant name when typing. Activated voice requires the current-name prefix, for example `Kora, use skill concise-review`. This reserved namespace does not fall through to built-in actions, another source or a model when lookup fails ([parser](../src/Kora.Application/Skills/NamedSkillCommand.cs)).

[Customization metadata discovery](tools-and-built-in-skills.md) remains a separate reviewed operation. Command-like text in a skill name or discovery request does not invoke the other operation or enable a skill. Both routes refuse to replace a pending question or approval; the original question remains visible.

The named-use supporting tab in the expanded workbench initially reads no files and does not open another Kora window ([view](../src/Kora/NamedSkillInvocationView.cs)). Choose **Inspect saved and registered skill files locally (read consent)** to explicitly inspect the bounded owned inventory and every already registered shared source using their existing readers.
This reads complete package files, not reference bodies or unrelated context. Initial shared-root registration remains a separate native operation ([inspection](../src/Kora.Application/Skills/NamedSkillCatalogue.cs)).

Every exact-name match appears as a numbered source-qualified choice, including unavailable kinds or excluded sources. No row is selected automatically, even for a unique match. Choose the readable row and **Review exactly the selected source choice**, or enter `skill choice <displayed number>`.
A number is bound internally to the exact choice set captured when that input arrived; replacement inspection cannot retarget queued input ([choice binding](../src/Kora/NamedSkillInvocationController.cs)).

Names are case-sensitive ordinal text, at most 128 UTF-16 units, without trimming, fuzzy matching or Unicode normalization. Invalid Unicode, control/format characters and line separators are rejected. Owned versions and shared sources never shadow one another.
Tool skills, scripts, executable/native bundled skills and Markdown-reference skills remain on their existing separate routes; selecting an unavailable row never falls back ([candidates](../src/Kora.Application/Skills/NamedSkillCandidates.cs)).

After source selection, review all inert instructions, separately **Enable exact reviewed revision once**, refresh existing Active conversations and explicitly choose one native target. Enter the unchanged original user task, choose **Review exact invocation**, inspect the preview and separately **Confirm exact invocation once**.
Task text is never parsed as another command. A raw source GUID, session GUID or path is not required ([complete controller](../src/Kora/NamedSkillInvocationController.cs)).

The original typed/voice channel survives native choice, task entry and confirmation. Source identity/bytes, read consent, app inclusion, ownership, privacy, call policy and exact Active target remain mandatory. Choices expire after two minutes; canonical source reviews keep their separate one-use expiry.
Changes require fresh inspection/review, never latest-name retargeting ([owned binding](../src/Kora.Application/Skills/NamedSkillChoice.cs)).

Only a genuine retained canonical local-model answer or truthful typed unavailable/failure/cancellation terminal completes use. Lookup/inspection errors invalidate the whole lookup rather than reporting successful empty results; a valid no-match lookup explicitly clarifies.
**Stop, join and close named skill use** or `skill close` cancels and joins actual work. No automatic enablement, grants, hosted fallback or live-provider qualification is added ([native regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NamedSkills.cs)).

Hiding/minimizing the workbench or leaving this review clears its source/confirmation body and retires an unconfirmed choice. Inspect and review again after returning. An already separately confirmed invocation remains owned through physical completion; its actual retained answer stays in the exact original conversation and is not republished into the restored old review. Hiding is not Stop ([hosted regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NamedSkillWorkbench.cs)).

### Reviewed one-tool shared skill invocation

This is a separate operation from instruction-only use. It supports a registered, single-file declarative `SKILL.md` that declares only `allowed-tools: network.get_web_page`. Scripts, additional files, unresolved references and other tool declarations remain unavailable. Kora does not supply a new bundled page skill; choose and review your own compatible source explicitly ([host workflow](../src/Kora.Application/Skills/ReviewedToolSkillInvocationWorkflow.cs)).

In the shared-source inspector, select **Review selected one-tool use**. Refresh existing Active conversations and select exactly one target. Enter the unchanged original request, the first explicit public page URL and optionally a distinct second URL. Choose **Review exact target and tool revision**, inspect the finite sources and budgets, separately enable that revision, then **Review exact invocation** and confirm. Loading instructions or enabling a revision is not page permission ([review controller](../src/Kora/SharedSkillInvocationController.ToolSkills.cs)).

Typed input and current-name activated voice use the distinct `tool skill` commands:

```text
Kora, review tool skill <exact listed declarative skill name>
Kora, tool skill targets
Kora, tool skill target <exact displayed Active conversation ID>
Kora, tool skill address https://example.com/
Kora, tool skill second address https://example.net/
Kora, tool skill request <unchanged original prose>
Kora, tool skill review tool revision
Kora, tool skill enable
Kora, tool skill review invocation
Kora, tool skill confirm invocation
Kora, tool skill close
```

Omit the second-address command for existing one-source use; **tool skill clear second address** removes it. Use **tool skill next targets** for the next metadata page. Typed/current-name activated voice share the exact route; changing input, either URL, target or channel requires fresh review and enablement. Registration and source discovery remain native-only ([routing](../src/Kora.Application/Skills/SharedSkillInvocationCommand.cs), [input revocation](../src/Kora/SharedSkillInvocationController.cs)).

The host admits one call per explicit destination, at most two calls and three serial model rounds. Each call needs a current exact-destination permission grant. A matching This session/Always grant is reused; otherwise review and approve Once, This session or Always, or cancel in the native approval window. A skill or model cannot approve it. Both actual inert page observations are required before a two-source comparison can succeed in the original conversation ([finite scope](../src/Kora.Core/Network/LocalWebPageScope.cs), [canonical action reuse](../src/Kora.Application/Network/LocalWebPageWorkflow.cs)).

The preview shows inclusive cumulative input/output UTF-8 byte limits, the per-page inert result limit and the 15-second turn deadline. There are no extra destinations, third calls or hidden retries. Missing/failed sources produce no comparison answer; expired or revoked terminal authority can leave the exact retained request unconfirmed for inspection. **Stop and close reviewed use** cancels and joins actual owned work; cancellation requested is not immediate resource completion ([retained consumer](../src/Kora.Application/Hosting/SessionConversationService.ToolSkills.cs), [lifecycle](../src/Kora/SharedSkillInvocationController.cs)).

The exact source/revision/digest, original channel, target and enablement must stay current. The review expires after two minutes and is single-use; privacy, ownership, source or target changes revoke it. The existing model byte limits and 15-second turn deadline apply. No script, MCP, agent or hosted disclosure is admitted. An unqualified local model remains explicitly unavailable; no automatic fallback or replay is attempted ([retention boundary](../src/Kora.Application/Hosting/SessionConversationService.ToolSkills.cs)).

**What “run” means**

Kora sends the current request and the exact selected bundled instructions
only to the configured local model. The artifact is source- and
version-qualified, and it remains selected if Kora asks a clarification
question.

Selecting an artifact does **not** run its embedded PowerShell, approve a
protected operation, create a grant, or mean an action succeeded. If the model
proposes a registered action, Kora still applies the ordinary host validation,
approval, privacy, audit, and execution rules. The current embedded
session-control scripts remain inspection-only.
