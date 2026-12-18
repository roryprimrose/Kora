# Voice and typed commands

Type a command without the assistant name. For voice, hold **Push to talk** and
use your configured name, for example **Kora, open settings**. Phrases below are
exact: a similar sentence may not match.

With a foreground conversation selected, every activated-voice utterance that
does not match an existing command first gets one tools-off interpretation by
that session's current admitted model. Typed messages are unchanged. Kora does
not switch models or route this interpretation to another conversation.

An interpretation can currently propose only complete existing Find-control
aliases or settings-review requests. Kora speaks the action alias, not your
request text, then waits for **Kora, confirm interpreted request** or
**Kora, cancel interpreted request** (use your configured assistant name).
With **Automatic voice replies** enabled, the one reply window accepts exactly
**confirm interpreted request** or **cancel interpreted request**.
Confirmation runs the existing command; any separate review or confirmation
that command requires still applies. Interpretation cannot answer questions,
approve actions, confirm changes, disclose metadata or change providers.

Ambiguous, low-confidence or malformed interpretations ask you to clarify
without sending the message or running an action. A `none` result or an
unavailable model keeps the ordinary message path unchanged. Required spoken
readback must be available; otherwise no interpreted action runs. A changed
target, model, privacy/ownership state, intervening input or expired readback
requires a fresh request.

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

In the Chat window's session message box, an exact built-in command runs even
without `/` or your assistant name, with or without an AI model. For example,
`help`, `stop`, `stop listening`, `open setup` and `lock the machine` run their
existing commands. Commands with effects keep their existing reviews and
confirmations; type ordinary messages carefully. `/` and assistant-name commands
still work. Kora keeps command replies in that session.

Only the complete phrase or alias matches; words inside a longer message do not
become commands. Other text is sent to the session's model. If no model is on or
available for that session, Kora keeps your unsent text and offers
**Open Settings > Models** in the message. Settings opens in the Workbench.

`run Rewrite for clarity` opens the built-in prompt's review form without an
assistant-name prefix. Selection alone does not call a model: enter the text,
preview the request, choose a session and confirm separately. Other prompts,
skills, agents, instructions and MCP keep their existing prefix routes.

**Find a task:** [open a window](#open-existing-workspace-surfaces),
[conversation input](#unsent-conversation-input),
[settings](commands-settings-tasks.md#settings-and-guidance-tasks), [voice and devices](voice-and-audio.md),
[files](commands-records-and-devices.md#explicit-local-file-preview), [clipboard](commands-records-and-devices.md#explicit-local-clipboard-preview),
[web pages](commands-window-tasks.md#retrieve-an-explicit-web-page), or [reusable guidance](commands-tasks.md#run-skills-and-artifacts).
Full identifiers are needed only where the exact command syntax asks for them;
use native lists or readable-name routes elsewhere.

**More command pages:** [files, records, calls and devices](commands-records-and-devices.md),
[window and application tasks](commands-window-tasks.md),
[settings and guidance tasks](commands-settings-tasks.md), and
[information, system, model and skill tasks](commands-tasks.md).

## Find a setting

Open **Settings** in the Workbench. Use **Search settings** to match
setting IDs, titles, descriptions or displayed values. Search ignores case;
multiple words must all match. Choose a page or subsection in the hierarchy to
narrow the results, or **All settings** to search everywhere. Clearing the search
restores settings in the selected section. Categories without search matches are
hidden; **All settings** remains available when nothing matches. Clearing search
restores the categories. Filtering preserves unsaved edits and
does not apply settings or start any setup operation.

Choose a setting's cog, then **Copy Setting ID**, to copy its row's ID directly.
A row with related inputs still has one ID. A collection-valued
setting has its own ID; you do not need to choose an item inside the collection.
Category-only refresh menus have no individual setting ID.

Paste a copied ID into **Search settings** to show just that setting result.
Exact IDs ignore case and surrounding spaces, clear a conflicting category
selection and do not match similarly named IDs or mentions in other descriptions.
Capture timings, summary limits and caption options have separate rows.
Routing times and archive/deletion limits each share one row and one row ID.
Old UI IDs no longer navigate; exact input commands keep their own identifiers.
The default model and session mode cogs offer refresh and Copy Setting ID, not Reset.

In a session's message box, start with your assistant name, for example `Kora, show setting settings.speech-audio.output.windows-rate`:

- `show setting settings.speech-audio.output.windows-rate`
- `show settings.appearance.presence.show`
- `show settings for Reduced motion`
- `view setting reading text size`
- `open setting playback volume`

For activated voice, use the same command after your current assistant name.
These commands open the pane, choose All settings and prefill the search field.
They do not require a model. Existing commands such as `open speech settings`
instead select that page and clear any previous search.
`settings.appearance.presence.show` identifies **Show presence**; the older
`settings.appearance.presence.show` still resolves to that same setting.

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

## Address an exact session by name

Use `Kora, in Build plan, check the next step` with your current assistant name in a session's message box or during **Push to talk**. The comma after the session name is optional, so `Kora in Build plan check the next step` also works ([parser](../src/Kora.Core/Commands/SessionCommand.SpokenNameRoute.cs)).

Names match exactly, including case. Kora resolves the longest unique Active session name at the start of the addressed request. For sessions named **Build** and **Build plan**, the example targets **Build plan**. Duplicate longest names, absent names, incomplete inventory or an empty body refuse without choosing another destination or creating a session ([resolution](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)).

Review the exact destination, complete message, original channel and 60-second expiry, then separately use `session request confirm` or `session request cancel`. Native confirmation preserves a voice request's original channel; it does not bypass privacy, call, ownership or hosted final-send checks ([review owner](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)).

After the wake word, you can say `in Build plan, check the next step` without repeating the assistant name. Only the current trusted wake capture admits this bare form; typed and push-to-talk input still require the literal assistant-name prefix. Wake bodies not starting with `in ` keep their existing routing. The same exact-name review, separate confirmation, original voice channel and expiry apply. The quoted `session request review "<exact readable name>" -- <original body>` form remains available ([activation boundary](../src/Kora.Application/ViewModels/MainViewModel.SpokenNameWake.cs)).

## Ask once about this request's Details

Use `Kora, ask this conversation with details offer <original message>` (with the current assistant name) in a session's message box or during deliberate push-to-talk.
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
`Kora, stop all work` using your current assistant name. **Sessions > Stop all
work...** starts the same operation. The host shows all affected submitted work
across conversations, not merely the selected session or visible page.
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

Select a session in Sessions or the Chat window, then expand **Session metrics**. Opening it reads a fresh observation; **Refresh session metrics** updates it without a model call or network request ([native reader](../src/Kora/SessionsViewModel.Metrics.cs), [session admission](../src/Kora.Application/Hosting/SessionConversationService.Metrics.cs)).

In a session's message box or by activated voice, start with your assistant name and use `show session metrics`, `show token usage`, `how many tokens have I used in this session?` or `what is my context usage`, for example `Kora, show session metrics`. These require an exact current foreground conversation; otherwise use `session metrics <session-id>`. Existing private, call, question, approval and editor restrictions still apply ([grammar](../src/Kora.Core/Commands/SessionCommand.Metrics.cs), [presentation](../src/Kora.Application/ViewModels/MainViewModel.Metrics.cs)).

Session totals add reported input/output tokens across all models. Separate provider/model rows show their own totals, finished execution counts, elapsed time and latest request context. Context percentages are never added across models. A missing provider report is **not reported**, not zero; partial coverage is labelled. Context means the latest finished request's input, not a live conversation window or guaranteed remaining capacity ([metrics contract](../src/Kora.Core/Dependencies/SessionModelMetrics.cs), [per-model presentation](../src/Kora.Core/Dependencies/ModelUsageSummary.cs)).

With an independently qualified tool-capable model, questions in the conversation can use the read-only `session.get_metrics` tool. It accepts no session identifier and reads only the host-bound current session. Its bounded result includes up to four model rows and explicitly counts omitted rows; session totals still cover every model. The native panel shows all rows. Existing hosted disclosure approval remains required; this feature enables no provider ([host route](../src/Kora.Application/Dependencies/ModelTurnHost.cs), [tool projection](../src/Kora.Tools/Sessions/SessionMetricsGet.cs)).

Usage observations are retained with the conversation and survive restarting Kora. Earlier uninstrumented calls and in-flight/interrupted calls may lack reports; this is not a billing statement. Cost/credits are not reported or estimated. Inspection does not renew activity or retention. Only model identity, counts and timing are recorded, not message bodies or credentials ([ledger](../src/Kora.Application/Dependencies/SessionModelMetricsLedger.cs), [record contract](../src/Kora.Core/Dependencies/SessionModelUsage.cs)).

## Ask what remains in one conversation

Select one conversation in Sessions or the Chat window, then choose **What work remains?** The button completes a factual host answer without opening All Work, submitting a message or stopping execution ([native action](../src/Kora/SessionsViewModel.RemainingWork.cs)).

In a session's message box or by activated voice, start with your assistant name and use `session remaining "<exact readable name>"` or `what work remains in "<exact readable name>"`, for example `Kora, what work remains in "Build"`.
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

Use the [ordinary dispatch controls](sessions-window.md#ordinary-conversation-dispatch-hold)
for one exact existing Active conversation:

```text
session dispatch status <session-id>
session dispatch pause <session-id>
session dispatch resume <session-id>
```

With one conversation selected in Sessions, replace `<session-id>` with
`selected`, for example `Kora, session dispatch pause selected`. Kora reads
the selected conversation's name before acting. Names are labels, not selectors;
missing or changed selection refuses the command. Voice also requires private
speech and the existing call/channel permissions
([selected command owner](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs)).

Activated voice requires the current assistant-name prefix, for example
`Kora, session dispatch pause <session-id>`. No model is needed. Native
**Refresh submitted work > Pause ordinary dispatch / Release manual dispatch
hold** performs the same operation. A turn already dispatching or running
continues unchanged; pending requests are neither cancelled nor discarded.
Original FIFO and source/context authorization expiry remain in force.
Resume clears only the deliberate manual hold; failure/cancellation recovery
has its separate **Resume after a problem** control. Neither is action approval,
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

This opens **Activity history**, focuses the search box and shows **Prepared trace**.
The trace ID stays out of the search box. The selected source and other filters
still apply. If Activity history wasn't open, this searches saved diagnostics
and audit copies, not committed audit decisions. The **X** in the search box removes the
trace and returns that combined database search to **Logs**.
Old rows, Details/selection, Find, actions and next-page cursors retire,
including a pending page; preparation does not search, scan, read or count.
Click **Search** separately to query the existing bounded retained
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

- `open appearance settings` - Appearance
- `open speech settings`, `open audio settings`, `open microphone settings` - Speech & audio
- `open response settings` - Responses
- `open session settings` - Sessions
- `open call settings` - Calls

These routes open/activate the same singleton Settings window and select a named native tab, retaining unsaved state. Generic `open settings`, setup/readiness and voice recovery remain separate existing routes ([native controller](../src/Kora/SettingsWindowController.cs), [tab selection](../src/Kora/SettingsWindow.axaml.cs)).

Navigation never chooses a microphone or endpoint, changes Windows defaults, starts listening/capture, grants permission, saves a setting or confirms an action.
Opening **Models**, its service picker, or a session's model picker reads the
cached AI service and model lists. Kora checks enabled services in the background
every 15 minutes while private access and model settings allow it. Opening a menu
does not refresh models, sign in, change a saved choice or send a model request.
The provider cog retains **Refresh** for an explicit check.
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

Alternatively, say `Kora, conversation choice 2` using the exact displayed
number (1-25), or `Kora, conversation choice cancel`. The number selects and
opens that exact presented choice; there is no second confirmation because
this is navigation only. Kora first speaks the conversation name, Active/Done
state and the retained-history-only effect. A forbidden or unavailable spoken
readback refuses opening ([voice decision](../src/Kora.Application/ViewModels/MainViewModel.WorkspaceSurfaces.cs),
[page binding](../src/Kora/SessionsWindowController.NamedConversation.cs)).

A voice-started chooser reads the numbered page and opens one automatic reply
capture when **Automatic voice replies** is On. Say `conversation choice 2`
or `conversation choice cancel` in that exact reply window. When Off, use
push-to-talk with the current assistant-name prefix. Only that one scoped reply
capture can inherit the chooser; other capture replacement retires it.
Out-of-page numbers, stale pages and withdrawn choices refuse without looking
up another target. An unrecognised automatic reply closes the chooser without
opening history. Native selection and **Open this exact conversation** stay
unchanged ([capture admission](../src/Kora.Application/ViewModels/MainViewModel.WorkspaceSurfaces.cs),
[native controls](../src/Kora/NamedConversationChoiceView.cs)).

Other conversations' unsent input is kept unchanged. An
already-open unchanged history page keeps its reading snapshot. Cancel, expiry
(60 seconds), input replacement, private/control changes, or changed/deleted
session metadata retire the choice; late confirmation cannot substitute a
different conversation. Questions, approvals, reviews and dictation cannot lend
their input authority to this command. A missing match never creates New or
opens the foreground conversation as a fallback. Further metadata-search pages
remain available in Sessions when the bounded lookup has more results.

- `open all work` - Compatibility route to Sessions management; the separate overview has been removed
- `open next request` - Open the exact current question or permission request in another conversation; never answer or approve it
- `open compact conversation`, `collapse conversation` - Original compact interaction in the primary response window; shared session selection/input remain intact
- `open sessions`, `show sessions`, `show me the current sessions`, `expand conversation` - Expand that same window into a bounded session list and selected conversation/activity
- `select the top session`, `select the first session`, `select the third session`, `select the last session` - Select one exact row from the displayed session page; first through twenty-fifth supported
- `show me the detailed results`, `show detailed results`, `show details` - Accept the exact current-response details offer, or open the selected session's eligible last detail / native chooser
- `hide details` - Hide Details without closing the conversation or discarding input
- `show contents`, `view contents`, `show the contents` - Open the read-only files of the most recent open skill, agent, bundled package, instruction or prompt review beside the conversation, with a file tree for multi-file items. Viewing is not approval; the review keeps its own confirmation
- `show session logs`, `show session audit` - Explicit bounded diagnostic-log / typed committed-audit query for the selected session; original typed or activated-voice input

Generic Details phrases accept the current response only while its exact offer
is pending. After **Not now**, or in **Link only**, they retain the selected
session route; an older current response does not override that selection.
Use `open current response details` to request that exact current response
manually, independently of the offer preference.

Activated voice requires the current available assistant name, for example `Kora, open next request`. Renaming replaces that prefix in the recognition grammar.
These phrases accept no extra words, body queries or trailing punctuation; malformed reserved navigation input is refused, not sent to a model.

Opening activates the same controller/window as tray and UI. The explicit next-request command selects its original session; other opening commands do not implicitly choose one. None creates/resumes a session, discards unsent text, submits work, answers a question or confirms an approval.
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
See [expanded interaction](sessions-window.md#expand-and-collapse-the-interaction-window).

Native composition and original/current private ownership, input, call/privacy epochs and compact source must remain admitted through queued opening; otherwise initiate a fresh command. Protected calls refuse these routes.
The workbench has separate **Audit** and **Logs** destinations. `open audit` opens Audit;
`open logs` opens Logs. The existing `open activity history` and `show activity history`
aliases continue to open Audit. Explicit manual opening reads the destination's bounded
defaults (Audit: 24 hours; Logs: one hour, Information or above). Passive restoration
never starts a read. Existing protected-call, private-presentation and voice admission
checks still apply. During a protected call the compatible typed `open activity history`
route only opens the pane; it does not search records.
Model navigation is explicitly unavailable: these window-focus actions are not added to bootstrap or the six read-only model descriptors.
See [native windows](sessions-window.md#workspace-surface-navigation) and the [deterministic evidence](../Design/UI_Workspace_And_Windows.md#workspace-surface-command-evidence).

Details reuse the Workbench with a resizable persistent conversation beside
the reader. Exact message/result links never substitute the newest result or run
the task again. With no eligible selected-session details, Show is disabled and
the command explains recovery. Log/audit commands preserve original typed or activated-voice
ownership, never relabel voice as UI. For `Kora, show session logs`, Kora first reads back the selected session and the display-only operation through the speech/privacy policy; forbidden or interrupted readback refuses the route. Log contents are never spoken. Protected calls refuse, and changed selection, input or ownership retires the read before disclosure ([admission](../src/Kora/SessionsWindowController.cs), [query currentness](../src/Kora/SessionsViewModel.Details.cs)). Result links recheck
their original sources; they do not broaden session scope, replay a query or grant
clipboard/model/approval authority.
See [Details controls](sessions-window.md#details-beside-the-conversation)
and [brief/full answers](responses-and-calls.md#brief-answers-and-full-details).

## Focus the exact pending native question

Use `open pending question <session-id> <task-id>` with two nonempty canonical
lowercase D-format GUIDs. Typed input may use the current assistant-name prefix;
activated voice requires it. `pending question help` shows constant syntax only,
without reading a question or revealing current IDs.

`open pending question selected` uses the exact conversation selected in Sessions, never a name match.
With one pending question it focuses that question's existing native presenter; with several it reads a content-free numbered list, and `open pending question <number>` uses only that unchanged list.
No selection, no question, an incomplete list or a changed selection/question refuses ([selected navigation](../src/Kora.Application/ViewModels/MainViewModel.PendingQuestionNavigation.cs)).

For voice, prefix either form with the configured assistant name. Kora speaks the selected conversation's name before acting, never the question or its answers. Forbidden private speech refuses the spoken route.
Selection/window/model replacement, privacy, ownership or presenter changes retire the numbered list; request `open pending question selected` again ([selection binding](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedTarget.cs), [navigation](../src/Kora.Application/ViewModels/MainViewModel.PendingQuestionNavigation.cs)).

This focuses only the **same already-open native question window** for the exact
currently host-owned admitted wait matching both IDs. The current production
host owns at most one local-version question; Sessions and All work question
metadata cannot select, recover or create another presenter. Missing, closed,
expired, answered, cancelled, stale, foreign or uncertain targets explicitly
report unavailable. There is no latest-question fallback or historical recovery.

Navigation preserves question/options, saved and unsaved answers, original
expiry, revision and session generation. It does not answer, approve, cancel,
resume, replay, submit work, select a session, replace a dirty composer, read
question bodies from storage, refresh the source or copy. The GUID form adds no spoken readback. Answer separately
through the existing native one-shot controls. Protected calls refuse focus.
Malformed reserved commands are refused before question-answer/model routing.
The separate navigation status does not replace the transcript, current response,
question status or security preview.

## Read the exact selected retained assistant answer

Use `read selected answer`, optionally with the current assistant-name prefix when typed, or `Kora, read selected answer` through activated voice. First explicitly select a retained ASSISTANT answer in the open Sessions or compact conversation ([exact reserved grammar](../src/Kora.Application/Voice/ResponseReadCommand.cs)).

Missing/stale selection clarifies without using the current response or sending anything to a model. It uses the same one-shot operation as **Read selected answer aloud** ([workflow and source checks](../src/Kora.Application/Hosting/SessionAnswerReadWorkflow.cs)).

It does not read USER text, drafts, questions or HOST/audit status, change speech settings, shorten an over-cap answer or bypass Text only/protected calls. Cancel, close or source/channel retirement prevents queued replay ([playback guide](responses-and-calls.md#read-one-retained-assistant-answer)).

## Unsent conversation input

Sessions are ongoing topic conversations with Active/Done lifecycle. Unsent input stays separately for each exact session while switching topics; Workbench and Chat window share the same buffer. There is no draft Save/Reload/Clear, catalogue, search or comparison workflow ([session buffers](../src/Kora/SessionsViewModel.Unsent.cs)).

Closing the last conversation window or exiting Kora saves each conversation's unsent text in that session's private storage, without asking. Opening the conversation later puts the text back into its empty message box; it never sends it or replaces text you're writing ([save and restore](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs), [regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Shutdown.cs)).

Kora asks before closing only when it couldn't save some text, for example text that looks like a password or key, which is never saved. **Discard this unsent message...** still asks first. Privacy/ownership/session retirement clears affected text without saving ([owner](../src/Kora/SessionsPresentationOwner.cs)).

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

The separate native [exact-session composer](sessions-window.md#exact-session-conversation-and-composer)
retains deliberately submitted original user messages and unavailable HOST/task
outcomes through configured provider-neutral admission. It is not a new typed/
voice command, question reply, approval, fixed-read queue profile, model tool or
bootstrap fallback. Draft saves are explicit; reading/restoring never submits.

## Dismiss or inspect the exact current response

Use `dismiss current response`, `open current response details`, or `current response help`.
Typed input accepts the optional current assistant name. Activated voice requires
that current name, for example `Kora, open current response details`. Extra words,
sources, controls and incomplete forms are refused, not sent to a model.

These commands share the Chat window's **Dismiss** and **Current response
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
([settings and unavailable alignment](settings-appearance-and-voice.md#local-speech-text),
[shared grammar](../src/Kora.Application/Configuration/SpeechTextCommand.cs)).

## Read the current response aloud once

Use **Read current response** in the Chat window, `read that aloud`, or `read current response`.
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

- `open skill packages` / `show skill package review` - **Customizations**, on the **Skills** type, where built-in skills are listed
- `open shared skill sources` / `show shared skill sources` - **Shared skills** review

Use exactly one phrase, ignoring case, optionally prefixed by the current assistant name for typing; activated voice requires that prefix. Outer spaces are accepted; punctuation, extra words, selectors, paths, controls and input over 1,024 UTF-8 bytes are not. Reserved malformed input clarifies, without selecting another surface ([grammar](../src/Kora.Application/Skills/SkillReviewCommand.cs)).

Reopening activates the existing singleton and preserves its unsaved search/filter state. These commands are distinct from artifact `run`/`use` invocation. They do not answer pending questions or replace security previews; unavailable native binding or retired ownership/privacy/call/voice state reports unavailable ([routing](../src/Kora.Application/ViewModels/MainViewModel.SkillReview.cs)).

Navigation grants no consent, enablement, execution or model authority. Registering a shared source still needs a fresh native folder selection. The native inspector buttons remain available ([controllers](../src/Kora/CustomizationWindowController.BuiltInSkills.cs), [shared controls](../src/Kora/SharedSkillSourcesWindowController.cs)).

After opening the inspector, use these exact typed or current-name activated voice commands. Numbers refer only to the displayed list captured when the input arrives, never a name or path ([grammar](../src/Kora.Application/Skills/SkillReviewCommand.cs), [captured list](../src/Kora.Application/ViewModels/MainViewModel.SkillReview.cs)):

- `refresh shared skill sources` loads registration metadata without reading skill files.
- `discover shared skill source <number>` lists bounded local snapshots for that registered source.
- `verify shared skill package <number>` rechecks the displayed package's source and revision. A stale result needs a new discovery.
- `review shared skill source unregister <number>` opens the withdrawal review. Voice reads the numbered source label and effects, without a path or skill content.
- After that spoken readback, `confirm shared skill source unregister` withdraws only that exact registration. `cancel shared skill source unregister` cancels it. A typed review uses the existing native confirmation.

Unregister removes Kora's registration and local inspection snapshots, not your skill files, enablement or grants. Reading again requires a fresh folder selection. Generic `yes`, a changed list or selection, a retired owner, privacy/call changes or forbidden speech cannot confirm a spoken withdrawal ([withdrawal](../src/Kora/SharedSkillSourcesView.Withdrawal.cs), [control owner](../src/Kora/SharedSkillSourcesWindowController.cs)).

Every spoken operation needs its short readback to complete under the normal speech/privacy policy. During protected calls, spoken approvals must be allowed. Voice refresh, discovery, verification and withdrawal retain the voice audit channel; they are never relabelled as native input. Automatic refresh on voice opening remains refused; explicitly request refresh instead ([source service](../src/Kora.Application/Skills/SharedSkillDiscoveryService.cs)).

## Inspect or change the device-local provider mode

Native Settings > Models and exact typed/current-name activated commands:

- `list provider settings` - Discover `settings.providers.default-mode`, choices/default, provenance and revision
- `get settings.providers.default-mode` / `status settings.providers.default-mode` - Inspect saved/default/unavailable initial mode
- `set settings.providers.default-mode to LocalOnly` - Privacy-first initial mode
- `set settings.providers.default-mode to LocalFirst` - Local-first initial mode
- `set settings.providers.default-mode to HostedPreferred` - Hosted preference only, no adapter/egress admission
- `reset settings.providers.default-mode` - Save LocalOnly; existing session policies remain unchanged

Only first policy-bound session initialization consumes this preference.
Protected/Unknown voice writes refuse; corrupt/unconfirmed state is not a
default. See [Models and provider controls](settings.md#models) and
[preference recovery](settings.md#preference-changes-and-recovery).

## Ask about AI services and models

Say or type these phrases, with the assistant name first when speaking. They answer from the current cached model lists without a model or network request, so they work even when a model is broken. They never change settings.

- `What AI services can I use?` - Each service's model count, or why it is unavailable, and the default service
- `What Claude models are available?` / `Which models can I use with Copilot?` - Up to six model names, pinned models first, then how many remain
- `More Claude models` - The next six names from the same list; a changed list or changed pins start again
- `What's my default Claude model?` - The saved default model, effort and context size for that service, or why it is unavailable
- `Which model is this session using?` - The model, effort and context size the session in front will use next, and whether it is the app default or set for this session

Service names are `Claude`, `Copilot` (or `GitHub Copilot`), `Codex` and `on-device` (or `local` or `Ollama`). "This session" is the session in front; a spoken question can also use the last selected session. With no session, Kora asks you to select one and does not answer for the app default.

When a model isn't available, the answer says why and how to recover, for example: sign in under **Settings > Models**, refresh the service, or choose another model. Kora never substitutes another model. If the session in front uses on-device models only, the service and model lists also say that it can't use online services.

## Choose a model for one unsent message

Enter your message in the conversation in front, then say or type:

- `Use Sonnet 5.5 for this request only`
- `Use Sonnet 5.5 from Claude with high effort and 1M context for this request only`
- `confirm request model` / `cancel request model`

Use the model and option names shown in the model picker. Supported services are
on-device, Copilot and Claude. If a name matches several models, name the service
and use a fuller model name. If the model offers several effort or context
choices, name both explicitly; Kora does not guess. The command uses the current
model lists without refreshing them or signing in.

Review the complete unchanged message, destination and model on screen before
confirming. A spoken request also needs a complete spoken readback of the model,
destination and options; the message itself stays on screen. Confirm separately
within one minute, or cancel to keep editing. Changing the message or conversation,
hiding its window, or losing the original permissions invalidates the review.

Confirmation sends this message once through the ordinary request checks. It
does not change app defaults or this session's model settings. The next message
uses the normal settings. On-device-only sessions cannot select an online model.
This command does not also dictate a new message or execute a combined
“choose a model and summarize” instruction.

## Change models by voice or typing

These phrases change a model only after Kora reads the change back (or shows it, when typed) and you separately say or type `confirm model change`; `cancel model change` discards it. Confirm the same way you asked, while the same session is in front; otherwise nothing changes.

- `Use Copilot` / `Use Copilot for this session` / `switch this session to Claude` - This session uses that service and its default model, effort and context size from Settings. Refused with the reason if that service has no available default
- `Use Sonnet 5.5 for this session` - This session uses that exact model; it keeps this session's effort and context size when the model offers them
- `Use Sonnet 5.5 with high effort` (optionally `for this session`) - The model with that effort level
- `Use high effort for this session` / `Use the 1M context for this session` - One option of this session's current model
- `Use the app default for this session` - Clears this session's choices
- `Use Claude by default` - The app default service; each service keeps its own default model
- `Make Sonnet my default for Claude` - That service's default model; the default service doesn't change
- `number 2` / `option two` - Choose that entry from a numbered model list Kora just read back

Model names match the names Kora lists, including spoken numbers ("five point five"), and can omit the service name ("Sonnet 5.5" for "Claude Sonnet 5.5"). If several models match, Kora reads back a numbered list of up to six, pinned models first, and says how many more match. Answer with `number 2` or `option 2` (spoken numbers work too), or say the change again with a fuller name, which Kora resolves against every model again; Kora then reads back that exact model as above, and you still confirm it separately. Answer the same way you asked, while the same session is in front, within two minutes. Otherwise, or if that model changed in the meantime, Kora changes nothing and asks you to say the model name again. A number outside the list asks for one in range. `cancel model change` discards the list. `number` and `option` phrases only answer a model list that is still waiting. If a model needs an effort or context choice Kora can't keep, it asks you to name the effort or use the session's model picker; for app defaults, use **Settings > Models**. Kora never guesses a model or option. A spoken readback or list that can't be played under your speech settings cancels the change.

In a session that uses on-device models only, `Use Copilot` and online model names are refused with that reason, and model names match only on-device models. A change you reviewed before the session became on-device only isn't applied when you confirm it. `Use the app default for this session` still works, and says when the app default is an online service the session can't use.

### Review a model's suggestion for this session

When you ask the on-device model about AI service settings (see [the provider tools](#inspect-or-change-app-provider-profiles)), it can suggest a model for the session you are asking in, but it can't change anything. Kora keeps one suggestion per session for up to five minutes. The session's model chip description, the model picker and the answer to `Which model is this session using?` say when a suggestion is waiting.

- `Review model suggestion` - Kora checks the suggestion against this session's current model, your defaults and the model list, then reads it back (or shows it, when typed) like the phrases above
- `confirm model change` / `cancel model change` - Apply or discard that readback, the same way you reviewed it

Reviewing uses the suggestion up. If anything it depends on changed, Kora says the suggestion is out of date and changes nothing; ask again for a new one. A suggestion from one session can only be reviewed while that session is in front. Ignoring a suggestion lets it expire.

## Pin models

Earlier conversation-worded model commands remain accepted as aliases; the session phrases above are preferred.

`Pin Sonnet 5.5` keeps a model at the top of its service in the chat window's model picker, **Settings > Models** and spoken model lists; `Unpin Sonnet 5.5` removes it. Kora acknowledges the change without asking you to confirm, because pins only change the order models are shown in: they never choose a model for a session or change a default. Names match the same way as model changes; several matches ask for the full name. `Unpin` also accepts the exact model ID of a pinned model that a service no longer offers. Each service holds up to 16 pins, saved on this computer only. If the saved pins can't be read, Kora says so and changes nothing; use **Reset pinned models** in the model picker or in the **Default model** actions cog in **Settings > Models**.

## Inspect or change app provider profiles

Native **Settings > Models** and exact typed/current-name activated commands share app-scoped configuration, not authentication or model execution:

- `list app provider settings` - Discover desired/saved/effective service, exact current catalogue and scope
- `get settings.providers.profile` / `status settings.providers.profile` - Inspect saved and effective tuple/account/catalogue state
- `refresh settings.providers.profile` - Explicitly refresh the desired service and its available models without changing saved preferences
- `list settings.providers.models [for Local|Copilot|Claude|Codex]` - View the desired or explicitly addressed service's current models without saving a service change
- `refresh settings.providers.profile for Local|Copilot|Claude|Codex` - Refresh one explicitly addressed service without changing saved preferences
- `set settings.providers.default-service to Unset|Local|Copilot|Claude|Codex` - Explicit desired app service only; retain each service's tuple
- `reset settings.providers.default-service` - Local if supported Ollama installation is observed, otherwise Unset; retain tuples
- `set settings.providers.profile to <model-id> <reasoning-id> <context-id> for <account-id> at <catalogue-revision>` - Save the selected service's complete exact advertised tuple, with current opaque account/revision
- `get/status settings.providers.<model|reasoning|context>` - Inspect the same complete app profile and current catalogue
- `set settings.providers.<model|reasoning|context> to <exact-id> for <account-id> at <catalogue-revision>` - Review one field against the current saved complete tuple for the desired app service; retain other exact fields
- `confirm settings.providers.profile <host-issued-confirmation-id>` - Save only that reviewed field and whole complete tuple, with fresh original-user admission
- `cancel settings.providers.profile <host-issued-confirmation-id>` - Discard the review without writing; confirmation cannot be replayed
- `review settings.providers.suggestion` - Review the current unsaved AI service/model tool suggestion under fresh original-user admission
- `cancel settings.providers.suggestion` - Discard an unsaved tool suggestion without writing
- `reset settings.providers.profile` - Clear only the selected service's tuple; no automatic replacement
- `sign in settings.providers.default-service` - Opens the native sign-in window for the desired Claude or GitHub Copilot service; every sign-in step stays in that window. Other services report Unavailable; no credentials accessed

IDs are exact, case-sensitive, bounded catalogue values; labels/marketing names are not IDs. The revision is a canonical positive integer. Choose all dependent values explicitly; unsupported/provider-managed values cannot be invented. Complete input is at most 1,024 UTF-8 bytes; discovery output is at most 64 KiB and never truncated.

Individual setters never persist partial profiles or change the desired default service. Model edits preserve saved reasoning/context IDs only when supported by the new model. Missing/incompatible/stale bases require the existing complete tuple draft/save; no default, field reset or silent clearing is offered. Native field review may target another service while retaining the app default. Confirmation IDs are exact lowercase GUIDs issued by this host.

Initially desired Local requires installation observation, not endpoint response, model readiness or generation consent. Missing/unknown installation is Unset. Models appear only from a current admitted catalogue. Shipped unavailable deployment approvals do not enable hosted accounts. Saved desired hosted service does not sign in, enable a provider, approve egress or send an inference request.

In **Settings > Models**, open the **Default model** actions cog and choose **Refresh selected service**. You can also choose a service in the sidebar and refresh just that service from its cog. It targets the selected service, including an unsaved service choice, without saving it. Reselect the current advertised choices after refresh, then independently review and confirm any field change. The exact refresh command targets the saved/default desired service. Ollama refresh revalidates the independently admitted runtime; it does not scan arbitrary endpoints or download models. Copilot and Claude refresh use their saved native sign-in. Missing, rejected or expired sign-in requires native sign-in, never dictated credentials. Catalogue revision/account/model changes can make the saved tuple unavailable; it remains saved without substitution.

For local model-assisted configuration, submit an original Session request such as `ask about AI service settings: Which models can I select for Claude?`. That exact prefix selects the seven provider tools below and a local-only request; absent local readiness stays unavailable rather than falling back online. Results are lower-trust observations or proposals, never write, sign-in or execution authority. Ordinary conversation, six-observation, hosted, constrained and tools-none turns cannot use these provider tools until a model runtime's tool phase is approved for them. `Ollama` is also accepted as an exact app default-service setter alias for `Local`.

- `providers.get_settings` - Exact input example: `{}`. Result: Desired/saved/effective app settings and per-service availability
- `providers.list_models` - Exact input example: `{"service":"Claude","offset":0,"count":6}`. Result: Current account-bound model IDs/labels, total count and next offset; unavailable services return no invented models
- `providers.get_model` - Exact input example: `{"service":"Claude","model":"<exact-id>"}`. Result: Exact advertised reasoning/context choices for one current model
- `providers.refresh` - Exact input example: `{"service":"Claude"}`. Result: Explicit service/catalogue refresh with current availability and model count
- `providers.propose_settings` - Exact input example: `{"service":"Claude"}`. Result: Unsaved desired-service suggestion
- `providers.session.get` - Exact input example: `{}`. Result: The asking session's saved choices, which fields are inherited, its effective model with labels, the service's app default and why it is unavailable
- `providers.session.propose` - Exact input examples: `{"service":"Claude"}`, `{"service":"Claude","model":"<exact-id>","account":"<account-id>","binding":<catalogue-revision>}` or `{"reset":true}`. Result: Unsaved suggestion for the asking session only; [review it](#review-a-models-suggestion-for-this-session) with `review model suggestion`

The session tools have no session input: they always mean the session you asked in. A model suggestion may add exact `reasoning` and `context` IDs; omitted ones follow the model picker's rules, and a model needing a choice is refused. Unavailable, out-of-date or mismatched account/catalogue values are refused and nothing is suggested.

A complete model suggestion supplies `service`, `model`, `reasoning`, `context`, `account` and positive `revision` together. `{"service":"Claude","clearModel":true}` suggests clearing only that service's tuple while selecting that desired service. Other service tuples are retained. The response explicitly says no preference was written. Settings offers **Review AI service suggestion** and **Discard AI service suggestion**; exact review/cancel commands above are equivalent. Review shows current/proposed values, then the existing separate confirmation saves through the audited writer. Suggestions expire after five minutes and cannot survive saved/account/catalogue changes. They are volatile, not disk autosave or retained authority.

Tool input is at most 1,024 UTF-8 bytes and the complete tool result at most 4,096 bytes. Oversized results fail explicitly, never truncate. Provider tools do not add provider metadata to the retained six-observation history format.

Unscoped and one-turn directives are not app-scope aliases and remain unavailable. Exact session controls below are separate; existing LocalOnly mode/default is unchanged.
Protected/Unknown voice writes, stale previews, ownership/privacy/session changes, cancelled or unconfirmed evidence fail closed. See [app profile settings](settings.md#app-default-service-and-desired-profiles).

## Inspect or change an exact session provider profile

Use **Sessions > Selected-session provider overrides** or exact typed/current-name activated syntax. Session scope is explicit/default for these new mutations, never the app. `<session-id>` and confirmation IDs are canonical lowercase immutable GUIDs, not names or model-supplied destinations.

- `get providers.session.profile for <session-id>` / `status providers.session.profile for <session-id>` - Saved sparse fields, inherited app values, effective resolved/unavailable state and catalogue provenance
- `set providers.session.service for <session-id> to Unset|Local|Copilot|Claude|Codex` - Review desired service override; no authentication or execution
- `set providers.session.<model|reasoning|context> for <session-id> to <exact-option-id> for <account-id> at <catalogue-revision>` - Review one field from the current effective tuple; only this sparse field becomes explicit
- `set providers.session.<model|reasoning|context|profile> for <session-id> to <model-id> <reasoning-id> <context-id> for <account-id> at <catalogue-revision>` - Review one sparse field or all three dependent fields, bound to exact current advertised model/options/account/revision
- `reset providers.session.<service|model|reasoning|context> for <session-id>` - Review inheritance for only that field
- `reset providers.session.profile for <session-id>` - Review **Use app defaults for this session**, clearing all four overrides
- `confirm providers.session.profile <host-issued-confirmation-id>` - Separately confirm only the exact still-current original-input review

No exact eligible session means select one; no app fallback. Service resolution precedes inherited tuple resolution, so an overridden service uses that service's app tuple. App preferences are never written. Later app/session edits affect subsequent turns only; stale original input, session/generation/policy/app revision or catalogue/account invalidate review.

Short setters retain the other effective choices and their exact null/explicit sparse state. Review shows both whole effective tuples before separate confirmation. Missing/unresolved tuples, incompatible models or rebinding previous explicit dependents require reset or the complete-profile route; no defaults, dependent clearing or successful-but-ineffective save. Existing full-triple syntax and resets remain available.

Production has no qualified catalogue models/auth adapters, so model-dependent selection remains unavailable; desired service may be saved unresolved. No sign-in, model call, generation, network/egress or envelope increase occurs. Generic “Use Claude and summarize”, ambiguous labels and one-turn language remain deferred. Unconfirmed outcomes require inspection of exact saved policy and audit/control receipts, never automatic retry/reset or a rollback claim.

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