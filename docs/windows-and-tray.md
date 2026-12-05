# Windows, tray, and appearance

Use the tray to show Kora, open Sessions or Settings, recover voice access, or
exit. Closing a window usually leaves the app running.

**Start here:** [tray controls](#tray-icon), [show and choose conversations](#expand-and-collapse-the-interaction-window),
[unsent messages](#exact-session-conversation-and-composer),
[find a saved message](#find-a-message-across-conversations),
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

In the chat, write your message, open the chat's **...** menu and choose **Review message before sending...**. In Session management or the compact view, choose **Review unsent message once**.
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

Reviews for shared and owned skills, bundled skill packages, agent runs, owned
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

Open **Settings > Custom content > Owned instructions and prompts...**. Choose Instruction
or Prompt in one model-free text editor, then list/inspect or create an exact ID.
Save/Delete use native exact-source/diff review; Save does not enable use.
Changed/missing/replaced bases offer Reload/Overwrite/Cancel, including the
disclosed narrow optimistic post-comparison content race. Dirty close/shutdown
offers Save/Discard/Cancel; privacy closure clears drafts and retires reviews.
Prompt bodies are literal saved user requests, not parameters or system guidance.
See [native editor commands, bounds and recovery](instruction-editor.md).

## Authoritative Sessions work

### Optional local model answer about remaining work

In the full or compact conversation, expand **Optional local model answer about this conversation's remaining work**. Enable the optional operation for this private view; it starts off in each new view. The selected conversation is the source. Enter your question and choose a different existing Active idle answer conversation ([native controls](../src/Kora/ManagementAnswerPanel.axaml)).

Choose **Review exact local ledger disclosure**. Read the complete question, policy, body-free work facts, local catalogue selection, destination and retention disclosure. Review alone neither calls a model nor saves a message.
Choose **Confirm one local answer and retention** once, or **Cancel / clear management review** ([review owner](../src/Kora.Application/Hosting/RemainingWorkManagement.cs)).

Disabling the operation, editing the question/destination, changing the source, closing the view or losing private access retires the review. No submitted message bodies or unsent composer text are read. It cannot change work or approve effects. Source work continues; manual status and stop remain available ([presentation owner](../src/Kora/SessionsViewModel.ManagementAnswer.cs)).

Production management inference is unqualified and unavailable. If a separately qualified local host is provided, the complete input/output are bounded to 32/4 KiB and one attempt has at most fifteen seconds.
Source observations expire after ten seconds; changed or expired facts refuse an answer. Missing/omitted or diagnostic-queue records require manual status instead ([operation contract](../Design/Work_Management.md#reviewed-local-remaining-work-answer)).

Inspect the reported HOST outcome and actual retained answer in the destination. An unavailable or unconfirmed result is not an answer; do not retry automatically. The evidence is not saved as history, although the retained answer may repeat its metadata.
No remote fallback, work mutation or provider enablement is introduced ([retained-answer adapter](../src/Kora.Application/Hosting/SessionConversationService.ManagementAnswer.cs)).

### Stop all submitted work without exiting

Open **All Work**, then deliberately choose **Stop all work…**. Opening,
Refresh/Search, Find, filtering and selection never stop work. This separate
control reviews the complete host-owned affected set across conversations,
including work outside the loaded overview. Confirm the exact review separately,
or cancel without requesting a stop. A voice-origin review still needs its
original voice channel; native input cannot silently substitute for it.

The status remains reviewing/stopping/joining until the actual operation returns.
Closing a view before confirmation cancels its review; closing after acceptance
does not abandon resource joins. Completed, partial-unconfirmed, stale, cancelled
and nothing-to-stop outcomes are distinct. An empty overview is never evidence
that there is nothing to stop.

Kora remains open. Unsent composers and editors, history and grants are untouched.
Existing per-conversation cancellation/failure holds remain; use fresh Resume
where required. See [the exact command and exceptions](commands.md#stop-all-submitted-work).

### Expand and collapse the interaction window

Use **Expand view** in the compact chat/response header ([button](../src/Kora/ResponseWindow.axaml)), **Tray > Show sessions**,
**Ctrl+Shift+S**, or type `show me the current sessions`. With voice, use the
current assistant name, for example `Kora, show me the current sessions`.
The existing response window expands rather than opening another conversation window.
It is resizable and stays open while you read; ordinary response timeout does not hide it.
Drag the assistant name in the header to move it. **Hide** dismisses presentation
without answering or rejecting anything; tray/Show sessions brings it back.

The left pane lists a bounded page of sessions, Active by default. Select **+**
(New chat) to start a chat in place: Kora creates an empty Active session named
"New chat" and opens it, ready to type. Your other sessions' unsent messages are
kept. The search button shows the lifecycle filter (Active,
All or Done) and name search. The **...** menu has **Refresh list**, **Next page**,
**Permission grants...** and **Session management...**. Background progress does
not rearrange this page. No session is selected automatically.

A dot marks another session that needs you: a question or approval is waiting,
or a reply finished while you were in a different session. The chat, including the
compact view, shows **N other sessions need you**; select it to open the next one.
Opening a session clears its finished-reply mark; a waiting question stays marked
until it is answered or cancelled. The mark records only which session, not content.

To find a conversation here, enter part of its name in the search box, then use
**Search** or Enter. This is a case-sensitive ordinal name substring search within the
chosen lifecycle filter, not a transcript search. Editing alone reads nothing.
Enter the exact text you want to match: names must be nonblank, single-line NFC
text without control/format characters or surrounding whitespace, at most 120
Unicode scalars / 480 UTF-8 bytes. Invalid input stays visible without truncation
or normalization; Search is unavailable.

**More** continues the bounded metadata scan, even when a page has no
matches but more rows remain. **Cancel** cancels an in-flight scan;
late results cannot replace the page. **Clear** or Escape retires the search
without reading; **Refresh list** returns to ordinary browsing. Changing the
query retires captured spoken positions, and replacing a search page retires
its old selection when it is no longer present. No matching session is selected
or resumed automatically, and searching never reads conversation bodies.
Separate memory-only unsent buffers remain attached to their original conversations.

Click a session to open it: Kora loads its latest messages, permission level and
model ([decision](../Design/Decision_Register.md#simplified-session-chat-workbench---2026-11-27)).
You can also say/type `select the top session`, `select the last session`
or `select the third session`; these commands select without reading.
Spoken commands require the current name prefix.
First through twenty-fifth are supported. Positions count from the top of the
loaded page, not the current scroll position; Last means the last row on that
page, not the last saved session. Keep the session list displayed when using
these commands. A missing or changed target is refused rather than replaced.

The right pane is the selected session's chat: its messages, then the message box
with the permission level, model and Send. Each reply is shown in full, with
Markdown formatting. A push-to-talk microphone (hold while speaking) appears only
while wake-word listening is off.

To run a Kora command from the chat, start the message with `/` or the assistant
name, for example **Kora, what version are you running**. Kora runs the command
and keeps your command and its reply in that chat, in the order you sent it.
Replies to built-in commands are kept in full; other replies are kept only as
"Kora handled this command." so private results aren't stored. Text starting with
the assistant name that isn't a Kora command is sent to the chat's model as a
normal message. A chat keeps up to 200 Kora replies; start a new chat when it is
full. Hover over or focus a message
for its actions, such as **Reply**, **Full answer**, **Remember...**, **Export...**,
**Context**, **Details** and **Audit**. **Load older messages** at the top reads further back,
and **Read latest messages** under the conversation reads new updates without moving your input.
The chat's **...** menu has **Reload conversation**, **Activity**,
**Session logs**, **Session audit**, answer review flags, reviewing a message before
sending, output for the next message, the message queue and **Discard unsent message...**.
User input, any genuine assistant answer and native action outcomes are distinct.
Activity contains the existing task/question/answer/decision records; it is not
a complete tool trace or exact-grant-change feed. Historical records and their
Details are read-only, never live answer or approval buttons.

Returning to a conversation does not replay delayed submission notifications.
Use **Reload conversation** for its retained result or the message queue
for current pending requests. Your unsent text stays in its original conversation;
refreshing does not submit it or renew the original request's permission.

The composer explicitly sends to the selected conversation. Switching topics
preserves each topic's separate memory-only unsent text. **Collapse** (or
`collapse conversation`) returns to the original compact interaction without
saving, submitting, cancelling work or transferring input. Re-expansion keeps
the same selection, unsent text and mounted reader. Closing the last view
protects unsent text with Discard/Cancel. Privacy or ownership retirement clears
private presentation without saving it.

**Questions and permission prompts** appear in the chat, just above the message
box. If you switch to another view, such as Settings, Kora doesn't switch back:
the **Sessions** icon shows a dot while any question or permission prompt is
waiting. A question hidden this way is withdrawn and any partly typed answer is
cleared; return to the chat and choose **Reopen question** to continue.
Selection does not retarget them. Authoritative native
question windows and **Return to current question** remain independent.
**Session management** opens the existing advanced workspace for additional search,
providers, retention, evidence and lifecycle operations.

### Expanded window controls and remembered placement

The expanded title bar has **Collapse**, **Minimize**, **Maximize/Restore** and
**Close**, in that order. Collapse returns to compact mode; Restore is the
standard Windows window-size operation, not Collapse. Close uses the existing
unsent-message protection and leaves Kora running in the tray.

Compact and expanded position/size are remembered separately across hiding,
minimizing, reopening and restart. A minimized/maximized window keeps its normal
restore rectangle. If a display or work area changes, placement is fitted to the
available area. Saved geometry never restores a question approval, sends input
or enables capture. A saved-placement error is reported instead of being treated
as a successful default.

**Dismiss** and otherwise unhandled **Escape** hide the response without
cancelling the task, rejecting an operation or discarding unsent input. Use the
explicit cancellation/rejection controls for those operations. Focused controls
retain their own Escape behavior, such as closing a command chooser.

### Narrow conversation and Details layout

In a narrow expanded window, **Sessions** opens navigation without selecting a
conversation. Its **Chat** control returns to the conversation.
An explicitly opened Details reader uses the main reading area rather than
placing two unreadable panes side by side. **Chat** releases Details and returns
to the same unsent composer; **Show details** explicitly reopens an eligible
source. Resizing and switching views never submit text or read another session.

The expanded window has a vertical activity rail of icons with tooltips. From the top:
**Sessions**, **Work**, **Permissions**, **Audit and diagnostics** and
**Customizations**; **Settings** and **Help** sit at the bottom. The current view's icon is
highlighted. A dot on **Sessions** shows that a question or permission prompt is waiting in any session,
and a **Pending reviews** icon appears only while hidden review tabs exist. The normal Settings, Help,
permission inventory, evidence, shared customization editor and Work overview routes use this same window. The existing
specialist setup/account and native question/review workflows still have
separate surfaces; dedicated editors are not yet fully consolidated. **Session management** now opens its complete controls inside this same window, sharing the selected session and unsent message with Chat ([management view](../src/Kora/SessionsManagementView.axaml)).

Collapse keeps the selected conversation as the compact chat. If no chat is
selected, the compact window opens your most recently used Active chat. Expand
returns to the same conversation ([mode switching](../src/Kora/ResponseWindow.Sessions.cs)).

### Kora's replies and status line

When you run a command from a chat (start with `/` or the assistant name) or by
voice, Kora's reply is kept in the chat as a **Kora** entry. Other Kora messages,
such as a failure or background status, appear on a status line just above the
message box. **Dismiss** (×) hides the current message; a new message shows the
line again. The status line also holds a reply's offers and controls, such as
actions, web results, **Read aloud**, **Show details**, **Cancel** and **Stop
speaking** ([status line](../src/Kora/ResponseWindow.KoraActivity.cs)).
Type `/` in the message box to see matching commands.

Typed input and activated voice support these bounded operations ([routes](../src/Kora.Core/Commands/WorkspaceSurfaceCommand.cs)):

- **show me the conversation history for this session** reads the selected conversation's bounded page; no selection means an explicit refusal, not a guessed session.
- **show me the settings for the Kora presence** selects Appearance and scrolls/focuses Presence, without changing settings.
- **show me the MCP servers** displays registered metadata, including disabled entries; no endpoint or credential fields are opened.
- **Is there an MCP server for WorkIQ?** checks the current registered metadata and states that scope. It does not search the internet or establish connector readiness.
- **show me the audit history** reads a bounded application-wide committed **AuthorityAudit** snapshot in the Audit view. **show session audit** reads only the selected session.
- **show session logs** opens the selected session's bounded diagnostic log page. Activated voice first reads back that exact session and the display-only operation; log contents are never spoken. Forbidden/incomplete speech readback, protected calls or changed selection/input/private ownership refuse the voice route. The audit retains the voice channel and selected target ([controller](../src/Kora/SessionsWindowController.cs), [readback and audit](../src/Kora.Application/ViewModels/MainViewModel.WorkspaceSurfaces.cs)).

The audit prompts preserve the original typed/activated-voice channel and do not automatically speak results, send them to a model or approve an operation ([channel contract](../Design/Security_Data_Flows.md)).

Questions owned by the response window now appear as original-question cards in the same window ([controls](../src/Kora/QuestionView.axaml)). They retain their original source and expiry, independently of the selected conversation. Hide/minimize does not answer or cancel them; use **Return to this original question** for a fresh presentation. **Submit answer** and **Cancel question** remain separate actions.

Complete question, MCP schema, policy and clipboard-snapshot reviews now use supporting native tabs ([review pane](../src/Kora/NativeReviewTabsView.cs)). Hiding or switching a review clears its private displayed text and retires review acknowledgement; it does not answer or approve. **Return to main view** closes the pane, and the **Pending reviews** rail icon returns to the headers without renewing retired consent.

Earlier-message, original model-advisory and mixed-context selections also open in this supporting area from session management. They still require whole-source selection and separate confirmation; leaving a context review releases its selection and consent ([context presentation](../src/Kora/SessionContextReviewPresentation.cs)). Remaining specialist migrations are unfinished; this is not the complete consolidated workbench.

Details supports up to eight exact document tabs. Only the selected conversation's
tabs are shown. Selecting a tab revalidates its original source; hidden bodies
are released, not restored from a cache. Close a tab to release its descriptor.
Embedded guide and current-response tabs stay distinct from conversation authority.
A replaced response is unavailable rather than being silently replaced with the latest one.
Tabs and reading positions are not saved to disk and privacy closure clears them.

Hiding or leaving Permissions/Evidence clears private inspection/results and
retires confirmations. Return and explicitly Refresh/Search for a new page;
view navigation never revokes grants, deletes audit or renews authority.
Work likewise clears its private overview and retires the original Stop All
presentation when hidden, minimized or left. Reopening requires explicit Refresh
and a new review; it never repeats a stop action.
This is not the complete consolidated workbench.

In the open Permissions view, **Inspect** one selected active exact operation
grant, then say **Kora, grant revocation review**. After its complete permitted
readback, separately say **Kora, grant revocation confirm** or **Kora, grant
revocation cancel**. Confirmation revalidates that same record; it cannot
select another grant, perform a batch revoke, stop running effects or increase
authority ([single-grant voice control](../src/Kora.Application/ViewModels/MainViewModel.GrantVoice.cs)).

Untargeted requests use [reviewed local relatedness](session-routing.md), not
automatic destination submission. The session list is not supplied to a model by
these navigation commands.
The approved design uses relatedness routing in both window modes: selection
supplies context, not a lock for unrelated general voice requests. Exact composers
and the fresh-target **New conversation** workflow remain available independently;
expansion does not add model availability or permissions.

### Review a failed request for a new attempt

With the conversation open, select the exact failed USER request and choose
**Review selected failed request for a NEW attempt**. Review its complete
immutable input, recorded original provider, terminal task/message revisions,
original conversation/channel, current account/profile and review expiry.
**Decline failed-request review** changes neither history nor unsent input.
**Confirm one NEW attempt** consumes that review once and uses ordinary
new-request admission; it never resets or replays the original task.

A held queue still requires its existing separate explicit **Resume** control.
FIFO, queue bounds, original expiry, cancellation and physical resource joins
are unchanged. Hosted requests are sent automatically against the current
provider authority. Changing source, provider/profile/account, session, privacy or
authority requires fresh review or refusal, never a provider fallback.

Legacy/pre-dispatch failures without a recorded original provider are explicitly
unavailable for retry. Successful, cancelled, timed-out, uncertain or still-active
work is not a confirmed failed source. No provider is inferred from error text,
history or current defaults. Review/decline never overwrites unsent input or
saves it to disk, and no tools/effects are replayed automatically.
Retained voice content also cannot acquire fresh activated-voice authority from
a native button: a retry review needs current admission of the original channel.

### Review a confirmed failure with an alternate local profile

With the conversation open, select one confirmed failed USER request.
**Refresh providers**, choose **Local** in the **This request only** service picker,
explicitly choose all three advertised local values, then choose
**Review selected failure with this LOCAL profile**. Review the unchanged failed
input, original provider/channel, exact conversation, complete new local tuple
and expiry ([native review](../src/Kora/SessionsViewModel.LocalRequestProfile.cs)).

Copilot and Claude selections remain available for ordinary request-only review,
not selected-failure recovery. Changing the service retires the pending review
([service fence](../src/Kora/SessionsViewModel.LocalRequestProfile.cs)).

**Confirm this request only once** submits one fresh local attempt through ordinary
queue and model admission; it does not replay or reset the old task.
**Cancel this request-only review** submits nothing. Original failure and unrelated
unsent input remain unchanged, even when the original provider is no longer
available. Held queues still require their existing separate **Resume**
([host route](../src/Kora.Application/Hosting/SessionConversationService.FailedRetry.cs)).

The selected local tuple must remain advertised and admitted. Missing qualification
returns a truthful HOST/task Unavailable without an answer or provider call.
Source/task, selection, profile/account, session, expiry and private authority remain
live fences; cancellation retains ownership until physical work joins. Existing
instruction-scope review remains required. No preference write, acquisition, new
hosted channel, fallback or renewed voice authority is added
([admission](../src/Kora.Application/Dependencies/ModelTurnHost.LocalRequestProfile.cs)).

### Review expired local text as a new ordinary request

In expanded **Sessions**, choose **Read exact conversation**, select the original
expired USER row, then **Review expired local text as a NEW ordinary request**.
Read its complete unchanged body, host no-dispatch evidence, original channel,
current Active destination and current local provider/profile. Separately choose
**Confirm one NEW ordinary LOCAL request**, or **Decline fresh request review**.
This completes a new ordinary request, not composer preparation or an old-task retry
([operation](../src/Kora/SessionsViewModel.ExpiredOrdinary.cs)).

Only retained bare sources recorded through the former **Answer locally (no tools)** route with confirmed
pre-dispatch **Denied / ContextExpired** in the current Active session generation
are supported. History from before Done/Resume remains readable but cannot supply
this fresh review. Old records without this
provenance, ordinary tool-capable Send, interrupted/uncertain/dispatched work,
hosted, clipboard, files, MCP and reviewed evidence need their independent existing
fresh routes. An applying session instruction is refused here rather than silently
reused or omitted. No model/account/profile is guessed when the original never
recorded it ([source boundary](../Design/Work_Management.md#fresh-review-of-expired-ordinary-local-text)).

Confirmation retains a distinct USER/task at the normal FIFO tail with new IDs and
a fifteen-second context from this new confirmation, including time spent validating
it; validation does not restart the clock. The original task, denied
outcome, history and unrelated unsent input remain unchanged. The new record keeps
historical source attribution separate from its fresh native initiator; clicking
cannot renew a voice operation. A qualified runtime can retain its actual answer;
unqualified runtime admission remains unavailable, never fallback
([admission](../src/Kora.Application/Hosting/SessionConversationService.ExpiredOrdinary.cs)).

Review/decline writes nothing and invokes no provider. New work, source/input/capture,
session, provider/default/profile, privacy, ownership or call changes require fresh
review. Confirm once within sixty seconds; expired/consumed reviews cannot replay.
If dispatch is held, use **Release manual dispatch hold** and/or the independent
**Resume held dispatch** as applicable first, then review again. Confirmation may
join a held FIFO but cannot clear either hold or renew old authority. The accepted
request remains eligible after its acceptance receipt replaces the selected
historical row. Actual input/capture, private authority, stored source, session,
provider or deadline changes still prevent dispatch; receipt presentation does
not renew any authority. This source
review cannot be combined with a one-task output choice; use that separate new-request
review for its own original input.
If the new request is still pending, **Clear queue - review all pending** can
cancel it after its separate confirmation. The historical expired source stays
unchanged; pending-only clear neither renews nor replays it.
Normal capacity, message, byte, budget and resource limits still apply
([review fences](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)).

### Answers not marked reviewed

Return to the exact conversation in the expanded, Sessions or compact view. Expand **Answers not marked reviewed**, then:

1. Choose **Read answers not marked reviewed**. The status shows how many retained answers have no explicit review flag at that read, with bounded rows and **Next answer-review page** when more matches are omitted.
2. Select one metadata row and choose **Open this exact answer Details**. This opens the retained ASSISTANT answer through the existing private Details reader; selection and opening mark nothing.
3. Deliberately choose **Mark this answer reviewed**. Only that exact answer changes. The list and count refresh after confirmed durable readback; other conversations, unseen pages and later answers are not marked.
4. To undo, choose **Read all answer review flags (including undo)**, select the exact answer, open its Details, then choose **Unmark this answer reviewed**.

**Not marked reviewed** does not mean unread: Kora cannot prove that a person read or understood an answer. Opening, rendering, polling, browsing and paging never mark anything automatically. Read again for new background answers. Flags survive restart only while the source history remains retained ([operation owner](../src/Kora/SessionsViewModel.AnswerReviews.cs)).

Changed or removed sources, privacy/ownership loss, cancellation, malformed saved state or uncertain readback report **Unavailable**, not a zero remaining count or successful mark. Read again explicitly after recovery; no automatic retry or rollback is inferred. Confirmed older history with no acknowledgement starts as not marked ([authoritative store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.AnswerReviews.cs)).

With the same single answer selected and its current canonical Details open in private Sessions, original typed input or current-name activated voice can also use **mark answer reviewed** / **unmark answer reviewed**. Voice reads the conversation name and answer sequence before the same audited mutation; it refuses forbidden speech, protected calls and stale source, selection or presentation. Voice never becomes LocalUi in the audit. After a voice change, explicitly **Read again**; no refreshed or zero count is assumed.

This metadata choice does not Resume a Done conversation, renew retention, send model input, change grants, dispatch work, copy an answer body or save unsent text. Deleting source history also removes its owned review metadata under the existing deletion policy ([lifecycle contract](../Design/Interaction_And_Sessions.md#explicit-retained-answer-review-acknowledgement)).

### Details beside the conversation

After explicitly reading a conversation or selecting an activity receipt, use
**Message details**, **Open full detailed answer** or **Activity details**.
The expanded window opens a Details pane beside the conversation and composer;
it does not open another session-result window or repeat the task.
Each message link opens that exact original or answer, including earlier results.

Drag the divider to resize both panes, or focus it and use the arrow keys.
**Expand details** gives the result more reading width while keeping the
conversation and composer visible. **Restore split** returns to the previous
split, even after adjusting the divider while expanded. These native buttons
also work with Enter/Space. They keep the same source, selection and Find
without rereading or rerunning anything, and do not resize the window.
Hiding, replacing the result or switching sessions discards the temporary
expansion and keeps the ordinary split.

**Hide details** or the reader's Escape
closes the content, not the conversation or unsent text. **Show details** restores
the last explicitly chosen available item after fresh admission, or offers a
chooser. It is disabled until the selected session has observed available details;
selecting metadata alone does not read result bodies. Reading positions and the
split are memory-only. The minimum side-by-side window width is 1040; a smaller
display work area reports Details unavailable rather than hiding the composer.

Use the native **Back to conversation** button to return keyboard focus to the
exact original-message or full-answer link that owns the open result. It reveals
the Conversation tab and scrolls that link into view, leaving Details and its
Find state open. **Hide details** (also `hide details` through the existing typed
or current-name-activated route) returns focus to that same link when it is still
on the observed page, otherwise to **Show details**. Escape retains the existing
Show-details focus recovery. None of these controls sends input or reruns work.
Back is unavailable with an explanation for the chooser, activity, evidence,
current-response details or an origin no longer on the observed message page;
it never selects another session, reads history or substitutes a newer message.

**Session logs** and **Session audit** explicitly query only this session through
the existing read-only Evidence owners. They create separately labelled HOST
result links, not assistant answers. Up to eight bounded pages stay available on
the observed page; opening an earlier link does not rerun its query. Source
revalidation may retire changed, removed, due or unavailable content. Switching
sessions or privacy retirement clears these evidence pages.

Current-response details also use this pane and name their own source; they are
labelled as separate from the selected conversation and do not retarget its input.
Supported Markdown renders natively. Mermaid remains labelled source fallback;
this change does not enable HTML or browser capabilities.

### Read the audit for one original message

After explicitly reading a conversation, choose **Read this request's audit** beside one original message.
Kora reads only committed **AuthorityAudit** records for that exact original session, request and task, then opens the existing Details pane. It does not read other requests, replay the operation or call a model ([native action](../src/Kora/SessionsViewModel.RequestEvidence.cs)).

**Next request-audit snapshot page** continues the same bounded signed snapshot; it does not refresh or widen the query.
Missing records or terminal evidence do not prove that work is running, succeeded or had an effect. The page labels its availability and whether more bounded evidence remains.
This native-only inspection retains the existing local-UI evidence admission, not a new voice or model route ([shared reader](../src/Kora.Application/Diagnostics/DurableEvidenceQuery.cs)).

The original retained message is revalidated before and after the read and during passive page revalidation. Message/source, selection, private-control or native-presenter retirement blocks late publication and old Next controls ([source fences](../src/Kora/SessionsViewModel.RequestEvidence.cs)).
Reading leaves unsent input, session lifecycle, meaningful activity, grants and independent audit retention unchanged; no clipboard, export, speech or context-use authority is added ([page validation](../src/Kora/SessionsViewModel.Details.cs)).

### Workspace surface navigation

Type `open all work` or `open compact conversation`, or use the current assistant-name activated prefix. These exact routes activate the existing tray/UI singleton controllers. `open sessions` now expands the primary interaction window, as do `show sessions`, `show me the current sessions` and `expand conversation`. No model window-focus route is available.

Opening the overview reads nothing. Opening compact retains the shared Sessions selection and memory buffer, showing the original response controls; it does not reload saved content or create a session when no target is selected. Show sessions loads a bounded metadata page if none is present, never conversation bodies. Unsent text and pending questions/approvals remain with their original target. No opening submits, resumes, dispatches or supplies an all-clear claim.

Missing native composition or changed original/current ownership, private/call/input epochs or compact source refuses late opening/focus; issue a fresh command after recovery. See [exact syntax](commands.md#open-existing-workspace-surfaces) and [deterministic evidence](../Design/UI_Workspace_And_Windows.md#workspace-surface-command-evidence).

### Compact selected-session conversation

Open **Sessions > Compact conversation**.
This production entry now collapses/activates the primary interaction window.
Expand it to use the selected-conversation composer. The legacy compact surface
described below remains a compatibility projection, not a second normal primary window.
All projections share the exact selected session and memory composer, not a copied
buffer or inferred recent target ([adaptive surface](../src/Kora/SessionInteractionView.axaml)).

With no selected target, open **Sessions / explicit selection**. Selecting metadata does not automatically read conversation bodies or reload a saved draft.
Use **Read exact conversation**, bounded Next, and **Refresh observed work** explicitly. History reads do not read legacy saved text. Original USER, any separately retained genuine ASSISTANT answer and typed HOST status have distinct roles ([shared actions](../src/Kora/SessionsViewModel.Conversation.cs)).

Unsent text is memory-only and separately retained per session while switching topics. Both windows display edits to the same buffer; only explicit Submit retains a new message ([buffer ownership](../src/Kora/SessionsViewModel.Unsent.cs)).
New request remains a separate fresh-target workflow; opening it never transfers the shared text ([shared controller](../src/Kora/SessionsWindowController.cs)).

In the Sessions management and legacy compact conversation composers, **Ctrl+Enter**
invokes the same currently enabled **Submit exact message** action as the button.
Plain **Enter** remains a newline; adding Shift, Alt or Windows to Ctrl+Enter does
not submit. The shortcut is local to the focused composer, not a global hotkey
or a shortcut for other fields. Existing reply review, admission and in-progress
checks remain unchanged; refused or cancelled admission preserves unsent input.

Closing one view leaves the other view and unsent text intact. Closing the last view protects nonempty input across all topics with Discard/Cancel, even if the selected input is empty. Application exit uses the same protection. No Save-as-document is offered.
Privacy, ownership or session retirement revokes both views without saving or stopping unrelated work ([presentation owner](../src/Kora/SessionsPresentationOwner.cs)).

Questions, approvals, voice focus and legacy response presentation remain in their existing surfaces. Explicit Submit uses the same qualified local host execution as Sessions, not legacy inference. No relatedness, voice routing, history assembly, clipboard or export authority is added.
Installed accessibility, physical storage and provider qualification remain separate ([delivery boundary](../Design/UI_Workspace_And_Windows.md#delivered-compact-selected-session-projection)).

### Wrap editable draft text

**Wrap draft text** is a native keyboard-focusable checkbox beside the editable
draft in New request, Sessions and compact Sessions. Each starts checked, as
before. Uncheck it to scroll long lines horizontally; check it to soft-wrap to
the available width. Only visual rows change, not logical lines or token counts.

The choice is transient and independent in each view. Sessions and compact
still edit the same authoritative body; changing wrapping in one does not change
the other's choice. Closing a view or retiring its private source resets the
choice; changing the selected Sessions source starts with wrapping again.
It is not a saved preference.

Wrapping, resizing and existing reader scaling do not change exact text,
newlines, caret/selection offsets, undo history, dirty state or Save/Submit
reviews. They do not save, read, submit, answer a question or run a model.
Invalid or oversized drafts remain editable with the same limits and rejection
policy. Reviewed bodies, comparisons, ASSISTANT answers, questions, approvals
and source Details are unaffected.

### Open an original observed tool result

With the conversation open, a successful local answer that actually used a permitted host observation shows **Open observed result** links. Each names its tool, message and result position ([links](../src/Kora/SessionInteractionView.axaml)).
Choose the exact link to inspect its original JSON in Details, including after restart; it is an observation from the displayed original time, not a fresh status query ([exact resolver](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs)).

With the expanded conversation page in the foreground, type `open observed result application.get_version message 1 result 1`, using the actual presented name, or say it with your current assistant-name prefix ([command](../src/Kora.Core/Commands/WorkspaceSurfaceCommand.cs)).
A tool name matching several results asks you to choose the full message/result name or a native link; it never chooses the newest result or intercepts generic Yes ([choice handling](../src/Kora/SessionsViewModel.Observations.cs)).

Opening does not rerun a tool, contact a model/network, resume Done, extend retention or grant speech, clipboard, export or model-context use ([privacy and restart tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Observations.cs)).
Source/private loss clears the reader; deleted results are unavailable, not reconstructed ([reader regression](../tests/Kora.Windows.IntegrationTests/DetailWindowControllerTests.Observations.cs)).
Only the six built-in local observation tools are supported; hosted, MCP, file, web and customization results are excluded, and unqualified real runtimes remain unavailable ([capture](../src/Kora.Application/Dependencies/ModelTurn.cs)).

### Exact retained original message Details

After **Read exact conversation** or explicit conversation Search, choose **Details - exact original USER / separate HOST** on one row. The shared row uses the same action in Sessions and compact projections; selecting a session or opening either window does not read/open Details automatically ([shared action](../src/Kora/ConversationPresentation.axaml)).

The separate native window shows the complete unchanged **USER** body as inert plain text. Original session/request/task/sequence, revision, generation/time and USER-source SHA-256 identify that exact retained record. Any genuine finalized **ASSISTANT** answer appears separately with its host turn identity. **HOST** outcome, reason and task state are separate observations, not assistant prose or permission to execute anything ([native chrome](../src/Kora/DetailWindow.axaml.cs)).

Find and exact-source viewing stay passive. Reopening the same unchanged record activates its viewer; eight viewers are allowed. Stale selection/body/source refuses with Refresh rather than opening a newer message. Done reading does not Resume or renew activity. Privacy, owner/source/selection loss, deletion, retention or closure clears private viewer state ([controller](../src/Kora/DetailWindowController.cs)).

These conversation Details grant **no clipboard/export disclosure authority**. Copy exact source, selection, Ctrl+C and automatic copy remain blocked, even after disclosure confirmation; other admitted viewer origins retain their existing policy. Opening Details never generates content, invokes a provider/tool or accesses the network. Exact source, literal USER Find and original-text reuse remain USER-only; they do not silently include assistant output ([copy policy](../src/Kora.Application/Presentation/DetailViewerState.cs)).

### Find a literal in open Details

Type a query in **Literal Find** (`Ctrl+F`), then choose **Find first** or press Enter. **Next** (`F3`) starts after the match end; **Previous** (`Shift+F3`) returns to the previous match in that same nonoverlapping sequence. Find is case-sensitive with unchanged spaces and **does not wrap**. The count status shows the selected match and complete nonoverlapping count, for example **Match 2 of 5**. At a direction boundary the match hides but its ordinal remains; you can reverse direction using the retained cursor. **0 matches** means a completed search found none, not an unavailable or rejected query.

Queries must wholly fit 256 UTF-16 characters / 512 UTF-8 bytes: nonempty well-formed one-line text without unsafe controls. Nothing is normalized or truncated. Only one inert match with an exact end-exclusive UTF-16 location is focused; the complete displayed text and origin stay unchanged.

With the Find query focused, **Ctrl+A** selects the query so you can type its replacement; it does not select the result or switch the reader projection. Outside Find and native code readers, **Ctrl+A** still selects the continuous result text. Clipboard/paste restrictions are unchanged.

Find counts only the current frozen, bounded in-memory reader projection, never another source read or the complete source/corpus/history. **Exact source** switches to the admitted source and resets Find. In retained conversation Details, **Find separate typed HOST observation** counts only the separate already-displayed HOST chrome, not the original USER body or ASSISTANT answer. No targets or hidden fields are combined. Switching targets resets Find.

**Cancel Find** releases the match/cursor, count and ordinal and retains the query; **Clear literal Find** also releases the query. Both return focus to the query. Query edits and rendering changes reset navigation and make the count unavailable until an explicit Find. Escape closes Details; private/source loss, replacement or closure clears text and prevents old controls from publishing a match or stale count. Failed match focus retires the result. The match follows the reader text scale; the separate accessible count status is not a live region repeatedly announcing query edits.

There is no Find clipboard/paste/export, logging, persistence, provider or network operation, broader Detail opening authority or installed/accessibility/hardware qualification. See the [admitted-text contract](../Design/Information_Display.md#native-admitted-text-literal-find).

### New request with a fresh session

Open **Tray > New request** or **Sessions > New request (fresh target)**. The [isolated composer](../src/Kora/NewRequestView.axaml) now opens in the shared workbench and preserves its own memory draft. This entry never continues the selected, named, recent or Done session or becomes a question/approval input.

Without a mouse, type **open new request** or use activated voice **Kora, open new request** with the current configured name. This opens/activates the same composer only. Reopening an already-visible composer retains its current state; Hide or leaving the view retires review/dictation while preserving unsent memory ([native controller](../src/Kora/NewRequestWindowController.cs)).

No body or target arguments are accepted. Resolve pending questions/approvals first; input, privacy, ownership and call restrictions remain. Opening conveys no Create/Save/Submit authority or delayed opening after closure ([admission](../src/Kora.Application/ViewModels/MainViewModel.NewRequest.cs), [syntax](commands.md#open-the-existing-new-request-composer)).

1. Type the original request; typing saves nothing.
2. Choose **Create new empty target**. Inspect the accepted **New conversation** ID, name, generation and metadata revision. This commits only an empty Active session, not the body.
3. Choose **Review frozen body for this target**, inspect the exact body/target, then separately **Submit reviewed exact body**. Edits or Cancel retire that review, even if the edited bytes later match.

**Hold to dictate literal draft text** is an explicit native gesture on this
same buffer (left mouse button, Space or Enter; release to finish). It never
opens New request through voice or infers a target from focus. Literal dictation
is **currently unavailable in production** until the capture/transcriber is
qualified; an installed recognizer alone is not qualification. The gesture
cannot enable listening, grant consent or select a microphone.

When qualified and admitted through current consented PTT readiness, one
transcription is inert draft text, including words such as "stop listening",
"approve" or "submit". Capture must be released before insertion. An empty
buffer is never filled by a late open: releasing before capture opens cancels
that activation, and opening has a five-second deadline. An empty
buffer receives the exact literal text; any nonempty buffer first shows complete
original/transcribed text and requires separate **Append**, **Replace** or
**Cancel**. Append adds no separator. Neither choice creates, saves, submits,
attaches or executes anything. Cancel preserves the original memory.
Edits (even identical bytes), target rename/lifecycle changes, changed private,
call/input/device/ownership epochs, Escape, loss of the native arm or closing
discard stale results. Close/revocation awaits capture release; failed release
is explicit and prevents another activation. Pending questions and approvals,
ordinary PTT and separate saved-draft/submission review keep their own authority.

Submit uses the same body bounds, best-effort credential rejection, exact USER retention and admitted execution as the [named-session composer](#exact-session-conversation-and-composer). A separately qualified local host turn may use admitted read-only tools and retain its genuine bounded ASSISTANT answer, displayed separately from HOST/task status. Production profiles remain unqualified and explicitly unavailable; no provider setup, hosted egress, fallback or implicit routing is performed. Cancellation or uncertain commit/readback holds the original attempt without retry; no answer is inferred from admission alone.

Unsent input is memory-only. Creation and Submit remain separate operations; Cancel or close does not roll back the disclosed session or mark it Done. Nonempty close and application exit offer Discard/Cancel. There is no ordinary draft Save/Reload, autosave, catalogue or automatic transfer ([composer](../src/Kora.Application/Hosting/NewRequestComposer.cs), [native close](../src/Kora/NewRequestView.axaml.cs)).

**Open this exact session** is explicit navigation only. Other sessions' unsent buffers are preserved without a Save/Discard decision, and this New request body is not transferred.
**Inspect exact attempt (no retry)** reads the disclosed original session/request/task identity without renewing activity. Storage/audit/admission uncertainty keeps the recoverable draft and exact hold; do not blindly create another target or resubmit.

#### Find in the current memory draft

In New request, **Ctrl+F** focuses **Find in current memory DRAFT BODY only**.
Enter a case-sensitive one-line literal, then **Find first in draft** (Enter).
**Find next** (F3) and **Find previous** (Shift+F3) follow the complete forward
nonoverlapping sequence without wrapping. Total and ordinal describe only this
exact current editable buffer, including dirty or invalid drafts. A match selects
and focuses its exact UTF-16 span in the native editable source; unavailable
focus is reported explicitly.

The whole query must fit 256 UTF-16 characters / 512 UTF-8 bytes and be
well-formed, nonempty one-line text without unsafe controls. Spaces and Unicode
are not normalized or truncated. This does not search reviewed text, the
assistant answer, saved drafts, Sessions buffers or hidden sources.

**Clear draft Find**, query edits, body edits (including any future dictation
insertion), reset, review/target/source changes, host input/control changes and
closure retire navigation/count. Private closure clears the volatile query.
Retirement never restores or collapses a potentially user-owned selection.
Find does not edit, save/reload, create, review, submit, capture, invoke a model,
copy or grant new clipboard authority. Existing native editing/copy/paste is unchanged.

### Search one exact retained conversation

Select a session, enter lexical words and choose **Search this conversation** in Sessions or its compact projection.
Both views share query, role, submitted-date bounds, observed task state, results and continuation ([shared search](../src/Kora/SessionsViewModel.ConversationSearch.cs)).
**All**, **USER** and **HOST** select the fields to search. Optional submitted **from** and **through** UTC bounds are inclusive; empty means Any. Use `yyyy-MM-ddTHH:mm:ss.fffffff+00:00` without repair or truncation.
Task state has explicit **Any**; an exact state matches typed HOST outcomes, so USER-only with a state yields zero ([validated predicates](../src/Kora.Core/Conversation/ConversationSearch.cs)).
Editing any predicate retires results and requires explicit Search. Generation/revision/sequence bounds, request/task IDs and terminal outcome/reason predicates remain retired from normal browsing ([shared search](../src/Kora/SessionsViewModel.ConversationSearch.cs)).

Search returns chronological retained messages, not generated summaries. Enter searches; Cancel, Clear or Escape in the query retires search without changing the composer. Changing the exact source or private ownership rejects late results. Opening a view performs no search ([native tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.CompactSearch.cs)).

The bounded reader validates original identity, revision and snapshot continuity. Queries use whole lexical words, not executable instructions; results never add model context, resume work or establish execution authority ([reader](../src/Kora.Application/Hosting/SessionWorkspaceService.ConversationSearch.cs)).

### Find a message across conversations

In **Sessions / Session management**, expand **Search conversation content**.
Enter ordinary words and choose **Search content** (or Enter). Typing alone
reads nothing. The existing lexical matching rules search original USER text
and separately retained ASSISTANT answers, not names, drafts or HOST metadata.
Results show the observed conversation name, source role and retained text.
Duplicate names do not choose identity.

Choose a result and press Enter or **Open exact selected message**. Kora
rechecks the original conversation, retained message and sequence snapshot,
opens its owning conversation at that exact message, and scrolls/focuses the
matching USER or ASSISTANT text. It never substitutes the current last message.
The complete original text and existing deliberate Details, reply, read and
reuse actions remain available under their original permissions; opening a
match does not execute, speak, copy, submit or resume anything.

Each page returns at most 25 matches from at most eight bounded source reads.
**Next content matches** continues across messages and conversations; an empty
page can still have Next. This is a bounded observation of retained sources,
not an atomic global snapshot or semantic ranking. New messages appear only
after a fresh search. Stale, deleted, expired, renamed or privacy-revoked
matches cannot open a replacement. No retention clock or stored history changes.

**Cancel / clear content search** or Escape clears the transient query,
matches and continuation and cancels pending search/navigation. Closing or
private-ownership loss clears them too. Query text and matches are not saved,
logged, added to model context or sent to a provider/network.

### Search retained assistant answers

Select the exact retained Active or Done session. In the existing conversation role selector choose **ASSISTANT**, enter lexical words unchanged and choose **Search this conversation**. **All** still searches only USER/HOST fields; **ASSISTANT** searches only complete saved answer bodies, never provider/provenance metadata or an absent answer's USER/HOST text ([role policy](../src/Kora.Core/Conversation/ConversationSearch.cs)).

Use **Next conversation matches** for the original bounded snapshot. Each row displays the complete inert saved answer separately from USER and HOST; its existing **Details - exact original USER / separate HOST** action opens the complete record with the ASSISTANT answer shown separately. It does not run, speak or reuse the answer ([shared row](../src/Kora/ConversationPresentation.axaml), [detail action](../src/Kora/SessionsViewModel.Conversation.cs)).

In Sessions and compact view, **Enter** in the query starts the existing search.
**Tab** enters the matches, arrow keys select a row, and **Tab** continues through
that row's controls to **Details - exact original USER / separate HOST**.
Activate it with **Space** to read that exact kept record. The answer's accessible
name includes its complete displayed text both in the match and in Details,
separately from USER/HOST. **Escape** closes Details without changing the selected
conversation or either conversation's unsent input.

**Cancel conversation search** cancels an in-flight search; **Clear private conversation search** clears query, role, results and continuation. Query/role edits and Next retire match Details; source/privacy loss and close discard late results. Unsent input remains independent. Passive Done search never resumes work or renews retention, and search creates no new persisted content/index or model/provider call ([search lifetime](../src/Kora/SessionsViewModel.ConversationSearch.cs), [restart/native coverage](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AssistantSearch.cs)).

The existing lexical query and complete-page byte bounds apply unchanged. Submitted-date and typed task-state predicates still AND-compose with the selected field role. [Typed/current-name activated voice](commands.md#search-retained-assistant-answers-explicitly) selects the same ASSISTANT role through the exact addressed host route, without implicit session navigation.

### Exact-session conversation and composer

Open **Sessions**, select the exact session and use **Exact-session conversation and composer**. Its header shows the readable conversation name (or **Unnamed conversation**) and full stable session ID to distinguish identical names. Sessions and compact share this label; internal generations, revisions and private-control epochs are not ordinary chat chrome ([target label](../src/Kora/SessionsViewModel.Conversation.cs)).

Read/Next show bounded chronological **USER** messages and separate **HOST** statuses; no model answer is invented. Done history stays readable, but new work requires explicit Resume. Exact authority checks and target/effect disclosures for consequential reviews remain unchanged ([submission admission](../src/Kora.Application/Hosting/SessionConversationService.cs), [disposition review](../src/Kora/SessionsViewModel.cs)).

Typing writes nothing. Switching topics preserves a separate memory-only unsent message per exact session, shared by Sessions and compact views. No ordinary Save/Reload/Clear or saved-draft management exists ([buffers](../src/Kora/SessionsViewModel.Unsent.cs)).

#### Choose this chat's model

The model chip beside the permission chip shows **Service · Model · Effort** for the chat's next message, or **Model unavailable** with the reason in its tooltip. Choose it to see every AI service with its models. Search filters by name. Each service shows an **App default** row, and models show cost multipliers, the provider's notices (such as retirement), **App default** and **Current**. A service that can't list models says why, for example that you need to sign in.

Choosing a row changes this chat immediately; there is no separate confirmation. **App default** uses that service's default model from Settings. A model keeps this chat's effort and context size when it offers the same options, and uses its only option when it has one. Otherwise the detail view opens: choose **Effort level** and **Context size**, then **Apply**. The **›** button opens the same view for any model. **Use app defaults for this chat** clears this chat's choices, and **Refresh** rereads the model lists. Kora never chooses an option for you or substitutes another model.

Use the pin button on a model to keep it under **Pinned** at the top of its service; the remaining models are under **Other models**, which you can expand or collapse (it stays open while you search). Pins are saved on this computer only, are shared with **Settings > Providers** and the `Pin`/`Unpin` phrases, and never change which model a chat uses. A pinned model that a service no longer offers stays under **Pinned** as **Unavailable**, can't be chosen, and can be unpinned. If the saved pins can't be read, the picker says so and offers **Reset pinned models**; nothing else changes ([pin owner](../src/Kora.Application/Configuration/PinnedModelService.cs)).

The change is recorded in the audit log, applies to the next message, and never changes app defaults. A running answer keeps the model it started with. If this chat's model is unavailable, **Send** keeps your message and shows why instead of sending it; `/` commands still work ([chip owner](../src/Kora/SessionsViewModel.ChatChoices.cs), [pick rules](../src/Kora.Application/Configuration/SessionProviderProfileConfigurationService.NativePick.cs)).

#### Continue another conversation while answering an original question

Use ordinary **Submit** with an admitted local or Claude model and `ask_user`
enabled; there is no separate clarification submit button. Ollama can also ask a
bounded multi-field form; Claude forms remain unavailable
([admission](../src/Kora.Core/Dependencies/ModelToolProtocol.Forms.cs),
[ordinary binding](../src/Kora.Application/Hosting/SessionConversationService.cs)).
When the original
dispatched task asks its question, its retained request leaves the input box and
you may select another conversation and write independent unsent text.

Use the still-open original question window to **Review exact record**, edit or,
for single-question shapes, **Save draft**, and separately **Submit** or **Cancel question**.
Form edits, including spoken field entry, remain volatile until complete explicit
submission ([form controls](../src/Kora/QuestionWindow.axaml.cs)). Selecting another
conversation changes neither the question's target nor its original expiry.
Submitting an answer does not submit the active conversation's composer or grant
approval.

Return to the original conversation and choose **Reload conversation** to inspect
its genuine retained ASSISTANT answer or truthful HOST outcome. The other
conversation's input and any newer original-conversation input remain unchanged.
Privacy, source loss, expiry and exact-task cancellation still retire the original
wait; no closed or terminal question is recreated ([question owner](../src/Kora/SessionsViewModel.QuestionContinuation.cs)).

If work refresh observes a changed lifecycle or generation, all conversation
views retain the unsent text but disable stale composer and Send controls.
An Active observation alone does not restore eligibility. Use **Reload conversation**
for that exact session to recover its current source; other topics' unsent text
remains independent. Submission uncertainty still requires exact receipt
inspection and is not cleared by reading.

**Recover existing legacy text into empty input** is a separate read-only action for the selected exact session. It verifies stable source/revision before importing, refuses nonempty input and never saves, deletes or submits. Missing/unavailable legacy text leaves history and unsent input unchanged. Retention and private authority checks remain; no migration or purge occurs ([recovery](../src/Kora/SessionsViewModel.Unsent.cs)).

**Discard this unsent message...** requires confirmation and affects only that session's memory input. Last-view/application close protects all nonempty topic buffers with Discard/Cancel. Privacy/ownership/session retirement revokes affected private text without saving ([presentation owner](../src/Kora/SessionsPresentationOwner.cs)).

Deliberate Kora **Exit** and **Restart** protect all topic/New request input with Discard/Cancel and retain definition-editor guards. A separate affected-work review includes submitted running and pending requests in **every conversation**, even when the foreground composer is empty. **Cancel** leaves submitted requests unchanged and releases that review's dispatch hold. A fresh **Confirm** using the original input channel withdraws pending requests, stops running originals and waits for their actual resources before closing or restarting Kora. Uncertain release, failed audit/readback or changed input/private source prevents clean shutdown and shows a recovery message; stopped requests are not replayed and retained history/grants are not deleted ([lifecycle operation](../Design/Interaction_And_Sessions.md#reviewed-voluntary-application-exit-and-restart)).

Mandatory privacy/ownership/session-lock retirement and application/OS-required shutdown do not wait for discard review. Unsent text is volatile: no disk autosave, restart restoration or protection against forced termination is promised ([native lifetime policy](../src/Kora/NativeShutdownPolicy.cs), [native retirement](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Shutdown.cs)).

**Submit exact message — unavailable provider** retains your original exact
text and fresh request/task receipt privately. Today the configured production
catalogue has no qualified model: you receive truthful **HOST Unavailable /
UnregisteredModel** and a terminal **Unavailable task**, not an AI answer.
No rejected-local-runtime fallback, HTTP/provider/authentication, automatic
retry, history context or tools run. Only a known receipt clears its unchanged
memory buffer; saved drafts remain independently stored. Failure/uncertainty
holds the buffer and requires exact conversation/task inspection, not retry.

Bodies must fit 4096 UTF-16 characters **and** 16384 UTF-8 bytes, with exact
valid Unicode/whitespace/newlines. Invalid, empty or oversized submissions are
rejected, never normalized/truncated. Each session admits 100 submitted user
messages; there is no aggregate retained-session, draft-bearing-session or
message storage quota and no automatic eviction. Read pages have at most
50 records/64 KiB complete output. These are predictable work/UI bounds,
not a total database-size or unlimited physical-disk promise.

With an already qualified provider, ordinary **Submit** can accept another original request while the
previous request in that exact Active conversation runs. Real acceptance clears
only the submitted input; you can immediately compose another message.
**Refresh submitted work** shows the actual waiting requests in arrival order
and their positions (at most ten pending). Select one and deliberately choose
**Cancel selected pending request** to cancel only that request before any
provider dispatch. Its submitted history remains; running work and your next
unsent input are unchanged. Both conversation windows use the same controls.

For a tool-free local stream, select **Local only** in Settings and disable the conversation tools through **Manage MCP capabilities**, including the built-in Kora server. Then use the same **Submit**; it no longer has a separate local-answer button. Tool-enabled turns remain buffered, and no unavailable provider is enabled ([display contract](../Design/Information_Display.md#bounded-provisional-local-answers), [capability controls](../src/Kora.Application/Configuration/McpCapabilityPreferences.cs)).

**Clear queue - review all pending** reviews every current never-dispatched request in this one Active conversation. Inspect the complete body-free identities, positions, count, expiry and impact, then independently choose **Confirm clear pending only** or **Cancel pending-only review**. Review/cancel has no execution effects; separate confirmation retains original USER/task/audit history while running work continues ([native operation](../src/Kora/SessionsViewModel.PendingConversation.cs)).

New arrivals, dispatch or changed source/authority require fresh review. Results enumerate actual per-entry known/unconfirmed outcomes and remaining host-lane work; an unknown receipt is not a durable all-clear or rollback. Existing dispatch holds remain independent. [Exact typed/activated review](commands.md#clear-one-ordinary-conversations-pending-work) uses the same cancellation owner; the displayed native confirmation can preserve the original voice source without a new capture.

Next dispatch requires the previous request's successful confirmed completion
and physical resource closure, then current original session/source/provider/
privacy/expiry admission. Failure, cancellation or uncertainty holds automatic
dispatch. **Resume held dispatch** is deliberate, not consent renewal, replay,
provider switching or permission to send later unseen history. The original
context lifetime is unchanged (ordinary local requests currently expire after
fifteen seconds), even though the pending domain's default upper bound is
thirty minutes. Expired/changed authority is denied or held for fresh review;
it is never silently extended. Unqualified providers still report unavailable,
not queued success. Questions and approvals
keep their existing fences. Switching sessions after acceptance does not move
the submitted request or its eventual result. Restart never replays it.

**Current draft size and shape** updates beside the editable buffer in New
request, Sessions and the expanded conversation window. It shows actual UTF-8
bytes, Unicode scalars and UTF-16 code units, with the same submission bounds
above. There is no separate scalar-count maximum: an astral character counts as
one scalar but two UTF-16 units. Empty/whitespace input cannot
be submitted. Malformed Unicode has no byte/scalar total; the display reports it
explicitly rather than counting replacement characters. Unsupported control
content and over-limit drafts remain editable, never shortened or repaired.
This is size/Unicode feedback only, not credential clearance, model readiness
or permission to submit. It measures only the current buffer, not saved or
reviewed bodies, questions, approvals or assistant answers. Reading it does not
save, submit, renew activity, log content or start any model/device/network work.
Private presentation revocation removes the metrics along with private content.

### Ordinary conversation dispatch hold

In Sessions or the expanded conversation, select one Active conversation and
choose **Refresh submitted work**, then **Pause ordinary dispatch**. You can do
this while a turn is running or before the next request. A turn already
dispatching or running continues; this is not Stop, suspension or cancellation.
Pending requests remain in arrival order with their original expiry displayed.
You may submit more ordinary requests under the same qualification and limits.
The [host control](../src/Kora.Application/Hosting/SessionConversationService.Pending.cs)
suppresses new start decisions until a deliberate release.

Choose **Release manual dispatch hold** to remove only your manual hold.
If failure, cancellation or uncertainty also held the lane, its separate
**Resume held dispatch** remains necessary. Neither control grants action
approval or clears source, privacy, permission, storage or expiry requirements.
Original authorization deadlines keep running while held. Expired requests
are denied, not renewed or replayed; submit and review a fresh request.
Other conversations and unsent text are unaffected, Done is not resumed and
pause/release does not renew session activity or change history/context.
The manual holder is current-run only; restarting never restores permission or
replays pending originals. Existing recovery remains unchanged.

The equivalent command-box controls are `session dispatch status <session-id>`,
`session dispatch pause <session-id>` and `session dispatch resume <session-id>`.
For activated voice, prefix the exact command with the current assistant name.
They target one existing Active conversation and use the same host operation,
without a model. Current editor/dictation, question and approval handling keeps
precedence. See the [command guide](commands.md#pause-one-ordinary-conversations-dispatch).
This is not a global pause, scheduler, queue setting or reorder operation.
Retired public diagnostic `queue pause`/`queue resume` remain unavailable.

Submit also performs bounded **local best-effort credential-like checks**:
private-key PEM blocks/candidates, Authorization Bearer/Basic values, explicit
password/client_secret/api_key assignments, declared GitHub token shapes and
JWT-like strings. No model/network/credential verification occurs. Clear
placeholders and inert parameter references are not evaluated; discussion is
not rejected just for mentioning passwords/tokens. Arbitrary passwords,
short values and undeclared formats can be missed; this is not DLP or a
secret-free guarantee. Detected material is refused without persisting a body
or reusable body hash. Correct the memory-only draft or use supported secure
credential flows; there is no Save anyway or silent redaction.

Saved input never auto-submits after restart. Original incomplete intent
recovers as Interrupted without replay. Existing Keep/ordinary retention and
exact disposition include these database cells/journal; uninventoried copies
and Unknown/live work still hold deletion. No new export/clipboard/rich content
action or forensic-erasure claim is supplied. Full generation/global routing
and installed/native/provider qualification remain separate.

The selected work surface shows trusted local events with ordinary **category** and **delivery reason** filters. Editing or clearing a filter retires exact event selection; Review, Dismiss and Defer require a fresh visible selection. Engineering source/profile/target/ID/revision/time queries are not normal Sessions controls ([event presentation](../src/Kora/SessionsViewModel.Events.cs)).

**Quiet routine notices for this run** affects Work and Maintenance notice deliveries/rows only, not failures, required questions, work status or recovery. It does not dispatch, change deadlines or create consent. Clear permits future notices, never backlog replay ([quiet controls](../src/Kora/SessionsViewModel.Events.cs)).

With Sessions management already open, [exact typed/current-name voice notice commands](conversation-notices.md#exact-typed-and-spoken-notice-choices) can read the single selected terminal result (display only), review run-wide routine quiet, or review completion speech consent for the exact active voice session. Voice reads back the session and complete effect before same-channel **confirm notice choice**; forbidden speech, protected calls, changed selection/choice or expiry refuse. No notice or answer body is spoken ([shared target](../src/Kora/ConversationNotices/SessionsViewModel.ConversationNotices.cs)).

Selected work retains exact task and queue records, explicit unavailable/Unknown states, captured deadlines and omission markers.
**Refresh selected work**, **Inspect selected work ID**, eligible **Cancel**, **Remove pending ID** and **Confirm clear displayed pending queue** remain deliberate exact-source operations.
Existing queued records are not dropped or automatically replayed ([work actions](../src/Kora/SessionsViewModel.Work.cs), [queue controls](../src/Kora/SessionsViewModel.Queue.cs)).

Diagnostic-only enqueue, capacity, prerequisite, reorder, expired replacement and dispatch product controls are retired.
Direct version, capability, readiness and runtime observations remain separate useful queries.
This retirement does not qualify a general worker/provider scheduler or change actual task lifecycle/cancellation authority ([command boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.Commands.cs), [read-only capabilities](../src/Kora.Core/Tools/ReadOnlyCapabilityCatalog.cs)).

## All work / attention overview

Open **All work / attention overview**, then explicitly Refresh.
Browse by saved session name or exact ID, stored **All / Active / Done**, ordinary task state or **Observed needs answer**.
Opening grants nothing; unavailable observations remain explicit rather than an empty success.
Authority/queue/count ranges and retained task/request-ID query machinery are retired ([overview](../src/Kora/AllWorkViewModel.cs)).

Each read consumes a bounded session page, preserving complete-record byte limits, omissions and continuation.
Order affects only the loaded page; Find searches only selected displayed metadata.
Neither grants navigation or execution authority.
Select an observed exact row before explicit navigation; source/private changes retire selection and late callbacks ([overview service](../src/Kora.Application/Hosting/SessionWorkspaceService.WorkOverview.cs), [Find](../src/Kora/AllWorkViewModel.Find.cs)).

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
volatile and host-only. The exact `preview folder` command reviews all 1–32 immediate text/Markdown files (1 MiB combined, 256 KiB per file); any subdirectory or inadmissible item rejects the whole selection ([commands](commands.md#explicit-local-file-preview)).

Use native **Refresh this file preview** / **Refresh this folder preview**, or exact typed/current-name ACTIVATED `refresh file` / `refresh folder`, for a fresh complete metadata review of that exact admitted canonical physical source. **Confirm again** before new content reads; an old confirmation cannot be reused. Folder additions/removals/metadata changes are visible in review. Starting refresh retires the old immutable preview/citations. Failure/cancel leaves no admitted preview; missing/replaced/aliased roots require a new native picker selection. Original files are never changed.

There is no automatic refresh, watcher, recursion, registry, durable attachment, knowledge/persistent-index/reasoning authority. Same privacy/ownership/call/control/lifetime and native release fences apply; unverified release blocks clean handoff/exit until recovery.
See [commands and limits](commands.md#explicit-local-file-preview).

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

Retained Find validates the exact private historical Session/storage source after original-file removal, without rereading that path or renewing session activity. No clipboard, export, links, speech, history, query persistence, model or new read permission is added. Native-only Find is separate from existing inspect/search focus routes and unchanged ranked lexical/Markdown search.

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

Find cannot change filters/selection, open/resume a session, read files/bodies/paths or copy/paste/export metadata. Hidden and tombstone-suppressed metadata are excluded. Selection/filter/page/refresh/operation/cancellation, privacy/control/source revocation and close erase old Find state; each row needs a new Find ([lifecycle](../src/Kora/AttachmentCatalogueViewModel.cs)).

### Catalogue reading and filters

Open **Retained session attachments**, then explicitly **Search / refresh metadata**.
Browse or prepare one canonical exact session ID; opening and typing perform no read.
The catalogue opens within the expanded workbench. Its list and details stack when narrow; leaving, hiding or minimizing clears loaded metadata and Find without reading on return ([catalogue view](../src/Kora/AttachmentCatalogueView.axaml.cs)).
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

**Settings > Approvals > Permission grants...** and **Settings > Network > Permission grants...** open the same shared inventory for active Always grants and device-local URI permission rules. **Permission grants...** in a selected session additionally includes only that session's grants. **Show retained history** explicitly includes terminal records and selected-session Once records. Optional grouping is None, Artefact type or Artefact scope (Built-in/Kora/User; missing metadata is Unknown). Grouping affects only the displayed inventory, clears confirmations and never selects a whole group. Exact-ID inspection, history, one-ID revocation and reviewed bounded batch revocation retain their existing authority checks. URI rules use their existing matching/audit policy and cannot join exact batches. This is not the legacy Approvals list and creates no execution authority. [Instructions and limits](settings.md#permission-grants) cover each grant kind.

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
- **New request** (a separate fresh-session composer)
- **Sessions**
- **Kora Customizations** (skills, instructions, agents, MCP servers and prompts)
- **Disable listening** (close input for this run, not Stop speaking)
- **Voice & audio**
  - **Enable listening (push-to-talk readiness)**
  - **Choose microphone**
  - **Speech & audio settings**
- **Settings**
- **Help**
  - **Documentation**
  - **Evidence & diagnostics** (read-only)
- **Exit Kora**

These ten root rows are separated into navigation, input, settings/help and exit groups. Show/Exit and the tooltip use the configured assistant name ([tray implementation](../src/Kora/SystemTrayController.cs)).
Kora Customizations sits immediately below Sessions and opens the existing shared management window. Tray command labels have no trailing ellipses ([menu construction](../src/Kora/SystemTrayController.cs), [customization workflow](customizations.md)).
Show Kora is bold as the default action for both single- and double-click. Settings opens only through its explicit menu entry or existing commands ([default-action styling and click routing](../src/Kora/SystemTrayController.cs)).
There is no Stop speaking entry. Use the existing [speech controls or exact command](commands.md#stop-speech-playback) instead.

Specialist links live in their owning screens: **Settings > Custom content** opens the instruction/prompt editor and skill-package inspection; **Settings > Approvals** opens the distinct exact-grant inventory; **Sessions > Retained attachments...** opens the cross-session metadata catalogue ([Settings](../src/Kora/SettingsWindow.axaml), [Sessions](../src/Kora/SessionsWindow.axaml)).
Compact conversation remains inside Sessions. Update review remains in **Settings > Maintenance**. Clipboard/file/folder previews retain their [explicit commands](commands.md#explicit-local-clipboard-preview), not tray shortcuts.
The local-version question exercise and its exact recovery live under **Settings > Readiness > Question diagnostics**, separate from normal conversation navigation ([diagnostics](../src/Kora/SettingsWindow.axaml)).

For manual call protection use **Settings > Calls** from the tray. The
native **I'm in a call**, **Clear manual call mode**, **Reset manual off** and
passive **Cached call status** share the [exact current-run commands](commands.md#exact-current-run-manual-call-control).
This adds no ambient detector or separate tray mutation authority. Manual
state is not restored across restart; clearing never clears automatic Unknown/
Active evidence, changes saved flags, speaks, replays output or opens capture.

**Release maintenance (notify-only)** shares the existing native cached
review/snooze workflow with exact typed/activated **maintenance status**,
**maintenance review** and **maintenance snooze**. These cached commands never check,
refresh, grant/renew network consent or silently open a browser. Review
reveals only the exact fresh native record; snooze affects only its eligible
notice in this run, not pending questions/approvals or security prompts.
Unknown/stale/error state stays explicit. [Command bounds and exclusions](commands.md#exact-cached-release-maintenance)
apply; this is not a general notification broker or installed acceptance.

The separate activated-voice **maintenance open**, **maintenance refresh**, public-check on/off, channel and interval commands read back one exact action and require a separate **maintenance confirm** within 60 seconds.
Open names the version, canonical URL and external browser; checks name the network destination. Speech/privacy refusal, changed ownership, target or call admission leaves the action unavailable; native controls remain available ([voice maintenance](../src/Kora.Application/Maintenance/MaintenanceCommands.cs)).

Selection does not release a privacy/manual-disable recovery hold. Tray clicks
never implicitly activate capture. Windows privacy events hide sensitive
Kora surfaces; unlocking alone does not reveal them or reopen input. Use the
launcher/tray to return to native status and recovery.

### Microphone and listening recovery

The native selections share the same audited preference seam as the bounded
[`speech.input-device` commands](commands.md#exact-input-device-preference).
Commands do not combine selection with Enable or renew consent/permission;
reset explicitly selects System without releasing manual/run holds.

**Voice & audio > Choose microphone** opens a non-topmost card with real current
endpoint names/IDs, System/default availability and the retained unavailable pin.
**Refresh devices** is metadata only. Highlight a current endpoint, then choose
**Save preference only**; highlighting/closing is not consent or enablement.
Use a separate fresh **Enable listening (PTT readiness only)** for the displayed
saved endpoint after all current host gates pass. No model, network, working
microphone, test capture or durable question bridge is required or claimed.
Close/Escape does not cancel a task or mark a session Done. Speech Settings
opens the same card and retains its separate consent and held PTT controls.

Open **Voice & audio > Choose microphone**, then **Refresh devices**, to refresh microphone metadata without recording.
Refresh is single-flight and has a five-second caller deadline. If Windows
enumeration is still finishing after a timeout, retry later; repeated clicks
do not start more workers. Failure reports **Microphone recovery needs
attention** with Refresh/Settings recovery, and capture stays closed.

The tooltip distinguishes PTT-ready (**microphone closed; wake unavailable**)
from actual PTT capture, disabled input, unavailable selection and denied/
unknown Windows privacy. It contains no device identity or private content.
The microphone chooser shows **System** and active named endpoints. Its saved
preference is not recording. A missing saved pin
remains marked **unavailable; preference retained**, not replaced. System can
explicitly clear an unavailable pin even when Windows has no usable default.

Choosing an endpoint saves only that current revision's preference. Changed
selection closes input and requires explicit **Enable listening** afterwards;
it does not test the device, record audio or grant consent. A stale menu click,
changed Windows topology, lost ownership, locked/disconnected/unknown privacy
or a failed save reports refusal/recovery. Refresh and choose again.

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
A new deliberate **Push to talk** can capture one command after confirmed release and current gates; native **Enable listening** restores readiness separately. Opening the recovery card alone does neither ([deterministic tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ListeningStop.cs)).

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
the chat message box, and never resume. **Mark selected ID Done** and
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

Original typed/current-name activated voice may open this **same preview** with `review session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>`. Separately, `confirm session disposition <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>` confirms only the matching open preview. The equivalent `review session stop-and-delete ...` / `confirm session stop-and-delete ...` pair addresses the already-selected exact running conversation. Neither route follows newer observed revisions or infers a selected ID.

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

Assistant-name commands in a chat and activated voice also expose bounded
[exact-ID session commands](commands.md#bounded-exact-id-session-commands).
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

The exact snapshot is shown in a supporting tab of the expanded workbench. Its source, Find, wrapping, local explanation and same-snapshot question controls share that owner; displaying the tab does not grant use permission ([clipboard view](../src/Kora/ClipboardPreviewView.cs)).
Leaving, hiding or minimizing retires the volatile snapshot and its review; returning does not recapture or replay clipboard text. Exact clipboard permission questions remain inline under the real owner ([hosted regression](../tests/Kora.Windows.IntegrationTests/ClipboardLiteralFindWindowTests.cs)).

The separate [clipboard preview](commands.md#explicit-local-clipboard-preview)
uses inert native plain text, not Markdown/HTML parsing or the document viewer's
copy controls. It has exact-ID reuse, revoke/clear and native literal Find. Closing it revokes
the selected snapshot. It does not authorize explanation or model transmission.

A separate [read permission question](commands.md#explicit-local-clipboard-preview)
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

The separate **Settings > Readiness > Question diagnostics > Review local version (native question)** control opens one
owned native card bound to the original durable host question, not whichever
window is focused. It shows exact target/revision/expiry, an unselected choice,
Review exact record, Save draft, Submit answer, Cancel question and Close.
Editing is not submission; closing/Escape is not approval or grant use.
Expiry, revised/closed targets and unknown privacy/ownership disable the
affected card. Query/audit failures report recovery without a success receipt.
See [the bounded version route](commands.md#show-the-running-version).
This question card is separate from passive Sessions/history and is not a
new side effect or general approval dispatcher.

### Return to the current version question

For focus **without recovery**, use
[`open pending question <session-id> <task-id>`](commands.md#focus-the-exact-pending-native-question).
Both IDs must match the original currently host-owned wait and its still-open
native window. This command preserves unsaved answers and never reloads source
content, selects a session or resurrects a closed/historical question.
`pending question help` is constant syntax, not a list of questions or IDs.
Navigation status is separate; answer or cancel only through the existing
explicit controls. The diagnostic recovery control below retains its distinct behavior.

Use **Settings > Readiness > Question diagnostics > Return to local-version question** after closing/Escape on the native local-version card. This returns to the **same still-live original request, session, task and question**, not a replacement version check. If its exact window is already open, the route activates it; selecting another Session does not retarget it.

Close clears the window's text, unsaved choices and review. Only **Save draft** preserves an answer for return; it does not submit it. A saved draft returns at its current revision; otherwise no affirmative option is selected. **Submit answer** and **Cancel question** remain separate deliberate actions. Cancel commits the original task and question as Cancelled before dispatch, not termination of a running effect.

The original five-minute expiry keeps running while hidden. Reopening does not extend expiry or inactivity, and never creates another intent/question, approval, grant or dispatch. Privacy/ownership loss, changed authority, expiry, cancellation, completed/Unknown work, storage/audit failure and host disposal withdraw recovery and end that wait.

The live foreground card also offers **Answer by voice** and the separately
chosen **Hear question, then answer by voice**. These require existing voice
consent/readiness and do not enable listening. The accessible status/countdown
and **Cancel reply** remain visible during the one-question turn. The microphone
stays closed during playback; 15 seconds are allowed to begin speech afterwards.
Timeout/Cancel reply leave native answer controls available. Closing, hiding,
editing, duplicate presentation or changing the admitted target retires capture;
returning never resumes it. Only **Show local version** or its schema option
number answers this card. See [bounded voice reply behavior](voice-and-audio.md#answer-one-native-question-by-voice).

After restart or completion, this route reports **Unavailable**. Inspect retained read-only status and start a fresh review; Kora never replays the old task or resumes Done. Pending/history metadata cannot turn another saved question into active controls. General question recovery, approvals, provider handoff and full composer remain separate. Headless checks are not installed screen-reader/DPI acceptance.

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
