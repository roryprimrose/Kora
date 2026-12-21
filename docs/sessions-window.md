# Sessions and conversations

Use the expanded Sessions window or the compact conversation to choose a
conversation, send messages, review results and manage submitted work. For
the tray, presence, themes and other windows, see
[Windows, tray, and appearance](windows-and-tray.md).

## Disable or forget selected session memories by voice

Select one conversation in Sessions, then say `Kora, memory list selected` using the current assistant name. Say `Kora, memory disable 3,1` or `Kora, memory forget 3,1` to choose that exact numbered subset in that order. Numbers refer only to the last unchanged list; they never select all memories ([command grammar](../src/Kora.Core/Commands/MemoryCommand.cs)).

Kora reads back the conversation, action and count without speaking memory values. The actions run sequentially, stop at the first failure and leave earlier changes applied. Forget removes application content irreversibly; it does not promise physical erasure. Separately say `Kora, confirm memory choice` within two minutes, or `Kora, cancel memory choice`. Either original typed input or activated voice can answer a batch review ([review and confirmation](../src/Kora.Application/ViewModels/MainViewModel.MemorySelectedVoice.cs)).

Voice requires private speech output outside a protected call. Changing the conversation, memory list, privacy or control admission retires the review. The result reports each selected item's outcome; an uncertain result needs inspection, not an automatic retry. Native **Confirm sequential** controls retain the same stop-on-first-failure behavior ([shared workflow](../src/Kora.Application/Memory/MemoryBatchWorkflow.cs), [native controls](../src/Kora/SessionsViewModel.MemoryBatch.cs)).

## Optional local model answer about remaining work

In the full or compact conversation, expand **Optional local model answer about this conversation's remaining work**. Enable the optional operation for this private view; it starts off in each new view. The selected conversation is the source. Enter your question and choose a different existing Active idle answer conversation ([native controls](../src/Kora/ManagementAnswerPanel.axaml)).

Choose **Review what will be shared**. Read the complete question, policy, body-free work facts, local catalogue selection, destination and retention disclosure. Review alone neither calls a model nor saves a message.
Choose **Get answer** once, or **Cancel / clear management review** ([review owner](../src/Kora.Application/Hosting/RemainingWorkManagement.cs)).

Disabling the operation, editing the question/destination, changing the source, closing the view or losing private access retires the review. No submitted message bodies or unsent composer text are read. It cannot change work or approve effects. Source work continues; manual status and stop remain available ([presentation owner](../src/Kora/SessionsViewModel.ManagementAnswer.cs)).

Production management inference is unqualified and unavailable. If a separately qualified local host is provided, the complete input/output are bounded to 32/4 KiB and one attempt has at most fifteen seconds.
Source observations expire after ten seconds; changed or expired facts refuse an answer. Missing/omitted or diagnostic-queue records require manual status instead ([operation contract](../Design/Work_Management.md#reviewed-local-remaining-work-answer)).

Inspect the reported HOST outcome and actual retained answer in the destination. An unavailable or unconfirmed result is not an answer; do not retry automatically. The evidence is not saved as history, although the retained answer may repeat its metadata.
No remote fallback, work mutation or provider enablement is introduced ([retained-answer adapter](../src/Kora.Application/Hosting/SessionConversationService.ManagementAnswer.cs)).

## Stop all submitted work without exiting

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

## Expand and collapse the interaction window

Use **Open the workbench** in the Chat window header ([button](../src/Kora/ResponseWindow.axaml)), **Tray > Show sessions**,
**Ctrl+Shift+S**, or type `show me the current sessions`. With voice, use the
current assistant name, for example `Kora, show me the current sessions`.
The existing response window expands rather than opening another conversation window.
It is resizable and stays open while you read; ordinary response timeout does not hide it.
Drag the assistant name in the header to move it. **Hide** dismisses presentation
without answering or rejecting anything; tray/Show sessions brings it back.

The left pane lists a bounded page of Active and Done sessions. Select **+**
(New session) to start a session in place: Kora creates an empty Active session named
"New session" and opens it, ready to type. Your other sessions' unsent messages are
kept. Separate **Active** and **Done** headings replace the sidebar's lifecycle
dropdown. The groups
apply to this bounded page, not all saved sessions. The smaller, muted group
headings have their own chevrons and hover areas, separate from session rows.
Choose a heading to collapse or expand that group. Both start expanded and
work independently; collapsing does not close or switch your conversation or
discard unsent text. Expanding restores the current session's highlight.
Tab to a heading and use Space or Enter to toggle it, or Left/Right to collapse
or expand it. Kora saves each choice on this device, including when both groups
are closed, across window changes and app restarts. These choices do not change
search results or the page. Headings are not sessions and do not count in spoken
session numbers. Opening a session still works when its group is closed;
automatic selection, refresh and private-access changes do not reopen it or
overwrite your choices. Session management keeps its separate lifecycle filter.
The search button shows
name search. The **...** menu has **Mark selected session done**,
**Restore selected session**, **Delete selected session...**, **Next page**,
**Permissions...** and **Session management...**. The list updates itself
when any session is added, renamed, finished, resumed or removed, including by
voice or another window, and the open session stays in it. Background progress
does not rearrange this page. A session that accepts messages is always open:
showing Sessions or refreshing opens the most recently used
Active session on the page. When there is none, Kora starts a "New session",
unless you are browsing Done sessions in Session management. Name search
results are never chosen for you
([selection](../src/Kora/SessionsViewModel.RecentChat.cs#L43)).

Right-click a session, or focus it and press **Shift+F10** or the **Menu** key.
Opening the menu leaves your current conversation open. Choose an action to
work with that row's session, even if another session has the same name.
The menu also offers **Permissions...** and **Session management...**.

To change a title, choose **Rename**, enter the new name and choose **Rename**
to save it. Renaming a Done session leaves it Done.

### Finish, resume or delete a session

Hover over a session or focus it with the keyboard. Choose the **Mark done**
tick to move an Active session to Done, or **Restore session** to move it back
to Active. You can also use the row menu or the selected session's **...** menu.
Each action takes one click. You don't have to open the session first.

Marking a session done keeps its history and ends its session permissions.
You can still read it without restarting its retention clock. Restoring it
lets you send messages again. It doesn't rerun work or restore approvals.

If the session has an unsent message, check it first. Send it if appropriate
or choose **Discard this unsent message...** in **Session management** if
you no longer need it. Other sessions' input is kept. Finish running work,
answer pending questions or check uncertain outcomes in **Session management**
first. Kora won't stop work automatically.

To delete a Done conversation, choose its **Delete session** icon. For the
selected conversation, **Delete session...** is also available. Kora opens
that conversation and asks before deleting it. Check the name and what you'll
lose. Expand **What will be deleted and kept** for the full inventory.
Choose **Delete session** to confirm. **Cancel** or **Escape** keeps the
conversation and unsent message.
Deletion cannot be undone. Kora removes the session's messages, saved text,
session-only memories and owned attachment and screenshot copies, not your
original files. Audit records, diagnostics, Always permissions,
device-profile memories and provider accounts have independent lifetimes;
user exports and provider-side copies are not erased.

Automatic retention already marks eligible sessions Done after **1 day** and
deletes them after **30 days**, both measured from their last meaningful
activity, not the date they were marked done. Change these intervals under
**Settings > Sessions > Retention**. Browsing and searching do not reset them.
Kept sessions and sessions with live or uncertain work are protected. The
existing background check runs every minute; changing a setting does not
silently apply a shorter deadline to existing sessions.
After a voice-triggered refresh or recovery, the same automatic open or new
session is recorded as voice, linked to the triggering operation, with a
content-free status. Native clicks and background list changes remain local UI.

The session's title sits above the conversation in Sessions and is the session
switcher in the Chat window. It is hidden while the conversation is empty. A
new chat starts as "New session". After its first message is sent, its title
uses the first line of that message. Built-in commands can name a chat without
calling an AI model. A later normal AI answer may provide a better title using
that same request; Kora does not make an extra AI request to name it. If no title
is provided, the first-line title stays. Naming stops after an AI title or any
manual rename. Older chats keep their existing names, including "New session".
Unsent text and messages refused before sending do not change a title.
Applied session instructions remain applied through automatic title changes
([naming](../src/Kora/SessionsViewModel.FirstMessageName.cs)).

A dot marks another session that needs you: a question or approval is waiting,
or a reply finished while you were in a different session. The session, including the
Chat window, shows **N other sessions need you**; select it to open the next one.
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
without reading and returns to the ordinary list. Changing the
query retires captured spoken positions, and replacing a search page retires
its old selection when it is no longer present. No matching session is selected
or resumed automatically, and searching never reads conversation bodies.
Separate memory-only unsent buffers remain attached to their original conversations.

With the search controls focused in one visible **Sessions/Chat** or **Session management** list, say `Kora, search session list`, `Kora, next session list search`, `Kora, cancel session list search` or `Kora, clear session list search` (use your configured assistant name). These use the visible search and filters; editing them stays on screen.
Kora describes the effect before acting and speaks only a result count, never queries, names or results. Clearing an applied search closes its results and reloads the list; failure or cancellation may also reload it. The usual automatic selection may then open a conversation or start a new one. Clearing an idle search that has not been applied only clears it.
Clear and Cancel completion confirms the action, not the reloaded page or automatic selection. A reload does not invalidate this count-free completion; focus and privacy must still remain valid. Search and Next counts require the result page to remain current.
Voice can cancel or clear an in-flight search started on screen, and on-screen **Cancel** or **Clear** can stop a voice-started search. Recovery, including any automatic open or create, is attributed to the cancelling channel and linked to its command and the stopped search ([search owner](../src/Kora/SessionsViewModel.ListSearch.cs), [recovery](../src/Kora/SessionsViewModel.cs)).
Missing, ambiguous or changed focus refuses without choosing another surface. These commands are separate from [All work metadata voice search](windows-and-tray.md#questions-and-permission-requests-in-other-sessions) ([voice route](../src/Kora/SessionsViewModel.ListSearch.cs)).
Keeping voice attribution during list recovery does not add voice commands for these controls ([search owner](../src/Kora/SessionsViewModel.ListSearch.cs), [reload owner](../src/Kora/SessionsViewModel.ListReload.cs)).

The session list shows your conversations. Kora also keeps records of its own
settings changes, such as **Startup at sign-in** or **Instructions**, in internal
sessions; those, and any unnamed session, aren't listed unless they hold
conversation content. They stay stored for auditing and are cleaned up by session
retention ([list rule](../src/Kora.Application/Hosting/SessionWorkspaceService.List.cs)).

Click a session to open it: Kora loads its latest messages, permission level and
model ([decision](../Design/Decision_Register.md#simplified-session-chat-workbench---2026-11-27)).
You can also say/type `select the top session`, `select the last session`
or `select the third session`; these commands select without reading.
Spoken commands require the current name prefix.
First through twenty-fifth are supported. Positions count from the top of the
loaded page, not the current scroll position; Last means the last row on that
page, not the last saved session. Keep the session list displayed when using
these commands. A missing or changed target is refused rather than replaced.

The right pane is the selected session's session: its messages, then the message box
with the permission level, model and Send. Each reply is shown in full, with
Markdown formatting. A push-to-talk microphone (hold while speaking) appears only
while wake-word listening is off.

To run a Kora command from the session, start the message with `/` or the assistant
name, for example **Kora, what version are you running**. Kora runs the command
and keeps your command and its reply in that session, in the order you sent it.
Replies to built-in commands are kept in full; other replies are kept only as
"Kora handled this command." so private results aren't stored. Text starting with
the assistant name that isn't a Kora command is sent to the session's model as a
normal message. A session keeps up to 200 Kora replies; start a new session when it is
full. Hover over or focus a message
for its actions, such as **Reply**, **Full answer**, **Remember...**, **Export...**,
**Context**, **Details** and **Audit**. **Load older messages** at the top reads further back.
Each reply appears in the session as soon as it finishes, after any earlier replies.
If you have scrolled up to read earlier messages, **New messages** appears under
the conversation; choose it to read the latest messages without moving your input.
The session shows a status line only while a reply is running or when something needs
your attention, such as a reply that couldn't be produced. While a reply runs it says
**Waiting to start…**, **Thinking…**, **Reading results…** (after a tool or source
returns), **Stopping…** or **Finishing…**. Queued messages show **Queued: N messages
waiting to send.**, and a long reply asks **Still working after N minutes. Keep going or stop?**
In the Workbench, the session's **...** menu has **Activity**, **Session logs**
and **Session audit**. Answer review flags, session metadata answers and discarding
unsent text are in Session management.
User input, any genuine assistant answer and native action outcomes are distinct.
Activity contains the existing task/question/answer/decision records; it is not
a complete tool trace or exact-grant-change feed. Historical records and their
Details are read-only, never live answer or approval buttons.

Returning to a conversation does not replay delayed submission notifications.
Select the conversation again to read its retained result. Waiting messages
appear in the message queue under the conversation. Your unsent text stays in its
original conversation; refreshing does not submit it or renew the original
request's permission.

The composer explicitly sends to the selected conversation. Switching topics
preserves each topic's separate memory-only unsent text. **Collapse** (or
`collapse conversation`) returns to the original compact interaction without
saving, submitting, cancelling work or transferring input. Re-expansion keeps
the same selection, unsent text and mounted reader. Closing the last view
protects unsent text with Discard/Cancel. Privacy or ownership retirement clears
private presentation without saving it.

**Questions and permission prompts** appear in the session, just above the message
box. If you switch to another view, such as Settings, Kora doesn't switch back:
the **Sessions** icon shows a dot while any question or permission prompt is
waiting. A question hidden this way is withdrawn and any partly typed answer is
cleared; return to the session and choose **Reopen question** to continue.
Selection does not retarget them. Authoritative native
question windows and **Return to current question** remain independent.
**Session management** opens the existing advanced workspace for additional search,
providers, retention, evidence and lifecycle operations.

## Workbench controls and remembered placement

The Workbench title bar has **Switch to the chat window**, **Minimize**,
**Maximize/Restore** and **Close**, in that order. The Chat window offers
**Open the workbench** instead. Restore is the standard Windows window-size
operation, not a presentation switch. Close uses the existing
unsent-message protection and leaves Kora running in the tray.

Compact and expanded position/size are remembered separately across hiding,
minimizing, reopening and restart, along with your independent Active and Done
group choices. The saved layout contains no session names, IDs or messages.
A minimized/maximized window keeps its normal
restore rectangle. If a display or work area changes, placement is fitted to the
available area. Saved geometry never restores a question approval, sends input
or enables capture. A saved-placement error is reported instead of being treated
as a successful default.

**Dismiss** hides the response without cancelling the task, rejecting an
operation or discarding unsent input. **Escape hides Kora** under
**Settings > Appearance > Response window** controls otherwise unhandled
Escape: **Never** (default), **Chat window**, **Workbench**, or **Both**.
With Never, unhandled Escape leaves Kora visible. Focused controls retain their
own Escape behavior, such as closing a dropdown without hiding Kora. Use
explicit cancellation/rejection controls to stop an operation.

## Narrow conversation and Details layout

In a narrow Workbench, **Sessions** opens navigation without selecting a
conversation. Its **Conversation** control returns to the conversation.
An explicitly opened Details reader uses the main reading area rather than
placing two unreadable panes side by side. **Conversation** releases Details and returns
to the same unsent composer; **Show details** explicitly reopens an eligible
source. Resizing and switching views never submit text or read another session.

The Workbench has a vertical activity rail of icons with tooltips. From the top:
**Sessions**, **Permissions**, **Audit**, **Logs** and
**Customizations**; **Settings** and **Help** sit at the bottom. The current view's icon is
highlighted across its full button, with a selected edge band. A dot on **Sessions** shows that a question or permission prompt is waiting in any session,
and a **Pending reviews** icon appears only while hidden review tabs exist. The normal Settings, Help,
permission inventory, evidence, shared customization editor and Work overview routes use this same window. The existing
specialist setup/account and native question/review workflows still have
separate surfaces; dedicated editors are not yet fully consolidated. **Session management** now opens its complete controls inside this same window, sharing the selected session and unsent message with Session ([management view](../src/Kora/SessionsManagementView.axaml)).

Collapse keeps the selected conversation as the Chat window. If no session is
selected, the Chat window opens your most recently used Active session, or
starts a "New session" when there is none. The
Chat window has no session list: select the session title to choose another
active session without changing the expanded list's filter, or choose **New session** at the top to start one
([switcher](../src/Kora/SessionInteractionView.axaml)). Expand
returns to the same conversation ([mode switching](../src/Kora/ResponseWindow.Sessions.cs)).

## Kora's replies and status line

When you run a command from a session (start with `/` or the assistant name) or by
voice, Kora's reply is kept in the session as a **Kora** entry. Other Kora messages,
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
- **open audit** and its compatible **open activity history** alias open [Audit](privacy-safety-and-logs.md#committed-authority-audit-inspection). **open logs** opens the separate Logs pane. Explicit manual opening reads the destination's bounded defaults; passive restoration never reads. During a protected call the compatible typed **open activity history** route opens without reading; other voice, dictation and record-search call restrictions remain.
- **show today's denied actions** searches committed decisions across the app since local midnight. **show me the audit history** searches the same saved records without a time or outcome filter. **show session audit** reads only the selected session.
- **show recent diagnostics** searches the selected conversation's last hour of diagnostic logs, including information messages. Voice requires the session readback. Choose **Logs** in the rail to inspect logs on screen. Raw records aren't read aloud.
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

## Retry a message in this chat

Choose **Retry** beside an eligible message. Check the original prompt, the
current model, the earlier context included and the number of later messages
that will leave this chat. Choose **Retry message** to make one new attempt, or
**Cancel** to change nothing. Your unsent text is kept.

Retrying an older prompt removes later messages from the active chat and future
model context, not from private history or audit. It does not restore files or
undo external actions. Old tool calls, approvals and clarification answers are
not replayed; any new repeated action needs its own fresh review.

Earlier work must have completely stopped before another attempt starts. Finish
running work or use its separate stop review; Retry does not stop it for you.
Some old messages are unavailable: a saved dispatched timeout has no complete
cleanup proof that Kora can recover after an upgrade. **Details** and **Audit**
show its recorded outcome, but reading them does not make it retryable. An exact
older request that expired before it was ever dispatched is a separate supported
case. All stored attempts count toward the chat's existing capacity.

## Choose a model for one unsent message

Enter your message in the conversation in front. Say or type
`Use <model> for this request only`. To distinguish services or options, use
`Use <model> from Claude with <effort> effort and <size> context for this request only`.
Use names from the model picker; on-device, Copilot and Claude are supported.
Several matching models or options require a more specific choice.

Kora shows the complete unchanged message, destination, model, effort, context and
expiry in the existing message review. A spoken request also reads back the model
and destination, not the message text. Choose **Confirm and submit reviewed message once** or say or
type `confirm request model` within one minute to send once. Use **Cancel** or
`cancel request model` to keep editing without sending. The review's
**Cancel review; keep unsent message** button also cancels it. Edits, a changed
conversation or hiding the window invalidate the review.

App and session model settings stay unchanged; the next message uses the normal
settings. Existing provider, privacy and sending checks still apply. The command
does not refresh providers, sign in, enable an unavailable model, or change an
on-device-only session to online processing. See [request-only commands](commands.md#choose-a-model-for-one-unsent-message).

## Review a failed request for a new attempt

With the conversation open, select the exact failed USER request and choose
**Try selected failed request again...**. Review its complete
immutable input, recorded original provider, terminal task/message revisions,
original conversation/channel, current account/profile and review expiry.
**Decline failed-request review** changes neither history nor unsent input.
**Try again** consumes that review once and uses ordinary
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

## Review a confirmed failure with an alternate local profile

With the conversation open, select one confirmed failed USER request.
**Refresh providers**, choose **Local** in the **This request only** service picker,
explicitly choose all three advertised local values, then choose
**Review failed request with these on-device settings**. Review the unchanged failed
input, original provider/channel, exact conversation, complete new local tuple
and expiry ([native review](../src/Kora/SessionsViewModel.LocalRequestProfile.cs)).

Copilot and Claude selections remain available for ordinary request-only review,
not selected-failure recovery. Changing the service retires the pending review
([service fence](../src/Kora/SessionsViewModel.LocalRequestProfile.cs)).

**Send this request** submits one fresh local attempt through ordinary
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

## Review expired local text as a new ordinary request

In expanded **Sessions**, choose **Load conversation**, select the original
expired USER row, then **Send expired text as a new request...**.
Read its complete unchanged body, host no-dispatch evidence, original channel,
current Active destination and current local provider/profile. Separately choose
**Send as new request (on this device)**, or **Decline fresh request review**.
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
If dispatch is held, use **Resume sending** and/or the independent
**Resume after a problem** as applicable first, then review again. Confirmation may
join a held FIFO but cannot clear either hold or renew old authority. The accepted
request remains eligible after its acceptance receipt replaces the selected
historical row. Actual input/capture, private authority, stored source, session,
provider or deadline changes still prevent dispatch; receipt presentation does
not renew any authority. This source
review cannot be combined with a one-task output choice; use that separate new-request
review for its own original input.
If the new request is still pending, **Clear waiting requests...** can
cancel it after its separate confirmation. The historical expired source stays
unchanged; pending-only clear neither renews nor replays it.
Normal capacity, message, byte, budget and resource limits still apply
([review fences](../src/Kora.Application/Hosting/SessionRequestCommandService.cs)).

Reusing an expired request's saved text stays a native fresh-request review; replaying expired text by voice is intentionally unavailable.
To reach the same outcome by voice, speak the request again through the
[addressed-request review](commands.md#address-an-exact-session-by-name), then use
`session request confirm` to create a new request under fresh activated-voice
admission, or `session request cancel` to submit nothing. This never replays,
renews or reuses the old text.

## Answers not marked reviewed

Return to the exact conversation in the Workbench or Chat window. Expand **Answers not marked reviewed**, then:

1. Choose **Show unreviewed answers**. The status shows how many retained answers have no explicit review flag at that read, with bounded rows and **Next page** when more matches are omitted.
2. Select one metadata row and choose **Open answer**. This opens the retained ASSISTANT answer through the existing private Details reader; selection and opening mark nothing.
3. Deliberately choose **Mark reviewed**. Only that exact answer changes. The list and count refresh after confirmed durable readback; other conversations, unseen pages and later answers are not marked.
4. To undo, choose **Show all answers**, select the exact answer, open its Details, then choose **Unmark reviewed**.

**Not marked reviewed** does not mean unread: Kora cannot prove that a person read or understood an answer. Opening, rendering, polling, browsing and paging never mark anything automatically. Read again for new background answers. Flags survive restart only while the source history remains retained ([operation owner](../src/Kora/SessionsViewModel.AnswerReviews.cs)).

Changed or removed sources, privacy/ownership loss, cancellation, malformed saved state or uncertain readback report **Unavailable**, not a zero remaining count or successful mark. Read again explicitly after recovery; no automatic retry or rollback is inferred. Confirmed older history with no acknowledgement starts as not marked ([authoritative store](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.AnswerReviews.cs)).

With the same single answer selected and its current canonical Details open in private Sessions, original typed input or current-name activated voice can also use **mark answer reviewed** / **unmark answer reviewed**. Voice reads the conversation name and answer sequence before the same audited mutation; it refuses forbidden speech, protected calls and stale source, selection or presentation. Voice never becomes LocalUi in the audit. After a voice change, explicitly **Read again**; no refreshed or zero count is assumed.

This metadata choice does not Resume a Done conversation, renew retention, send model input, change grants, dispatch work, copy an answer body or save unsent text. Deleting source history also removes its owned review metadata under the existing deletion policy ([lifecycle contract](../Design/Interaction_And_Sessions.md#explicit-retained-answer-review-acknowledgement)).

## Details beside the conversation

After explicitly reading a conversation or selecting an activity receipt, use
**Message details**, **Open full detailed answer** or **Activity details**.
The Workbench opens a Details pane beside the conversation and composer;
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
Supported Markdown renders natively. Complete Mermaid blocks offer explicit
bounded rendering with exact source recovery ([Mermaid diagrams](diagrams.md)).
Explicitly admitted static HTML uses its strict native subset; rich clipboard
formatting and browser capabilities remain unavailable
([static HTML results](responses-and-calls.md#static-html-result-boundary)).

## Read the audit for one original message

After explicitly reading a conversation, choose **Show audit record** beside one original message.
Kora reads only committed **AuthorityAudit** records for that exact original session, request and task, then opens the existing Details pane. It does not read other requests, replay the operation or call a model ([native action](../src/Kora/SessionsViewModel.RequestEvidence.cs)).
Audit results appear only in Details, not as new messages or result links in the conversation. Repeated reads leave the chat and its message numbers unchanged. Reopen an available result through its Details tab or the Details chooser.

**Next request-audit snapshot page** continues the same bounded signed snapshot; it does not refresh or widen the query.
Missing records or terminal evidence do not prove that work is running, succeeded or had an effect. The page labels its availability and whether more bounded evidence remains.
With a conversation selected and a page explicitly read, say `<assistant>, read request audit` for the latest original request on that page. Say `<assistant>, next request audit page` to continue its selected signed snapshot. No selection, unread/empty pages, changed pages or stale messages refuse the route ([voice selection](../src/Kora/SessionsViewModel.RequestEvidence.cs)).

Voice reads retain `ActivatedVoice` origin and a causal link; clicks retain `LocalUi`. Neither admits model access. The spoken result uses the configured assistant name, record count and page availability, with Details on screen; audit content, message text and identities are never spoken ([voice readback](../src/Kora.Application/ViewModels/MainViewModel.EvidenceVoice.cs)).

The original retained message is revalidated before and after the read and during passive page revalidation. Message/source, selection, private-control or native-presenter retirement blocks late publication and old Next controls ([source fences](../src/Kora/SessionsViewModel.RequestEvidence.cs)).
Reading leaves unsent input, session lifecycle, meaningful activity, grants and independent audit retention unchanged; no clipboard, export, audit-content speech or context-use authority is added ([page validation](../src/Kora/SessionsViewModel.Details.cs)).

## Workspace surface navigation

Type `open all work` or `open compact conversation`, or use the current assistant-name activated prefix. These exact routes activate the existing tray/UI singleton controllers. `open sessions` now expands the primary interaction window, as do `show sessions`, `show me the current sessions` and `expand conversation`. No model window-focus route is available.

Opening the overview reads nothing. Opening compact retains the shared Sessions selection and memory buffer, showing the original response controls; it does not reload saved content or create a session when no target is selected. Show sessions loads a bounded metadata page if none is present, never conversation bodies. Unsent text and pending questions/approvals remain with their original target. No opening submits, resumes, dispatches or supplies an all-clear claim.

Missing native composition or changed original/current ownership, private/call/input epochs or compact source refuses late opening/focus; issue a fresh command after recovery. See [exact syntax](commands.md#open-existing-workspace-surfaces) and [deterministic evidence](../Design/UI_Workspace_And_Windows.md#workspace-surface-command-evidence).

## Compact selected-session conversation

Open **Sessions > Compact conversation**.
This production entry now collapses/activates the primary interaction window.
Expand it to use the selected-conversation composer. The legacy compact surface
described below remains a compatibility projection, not a second normal primary window.
All projections share the exact selected session and memory composer, not a copied
buffer or inferred recent target ([adaptive surface](../src/Kora/SessionInteractionView.axaml)).

With no selected target, open **Sessions**. Selecting metadata does not automatically read conversation bodies or reload a saved draft.
Use **Load conversation**, bounded Next, and **Refresh work status** explicitly. History reads do not read legacy saved text. Original USER, any separately retained genuine ASSISTANT answer and typed HOST status have distinct roles ([shared actions](../src/Kora/SessionsViewModel.Conversation.cs)).

Unsent text is memory-only and separately retained per session while switching topics. Both windows display edits to the same buffer; only explicit Submit retains a new message ([buffer ownership](../src/Kora/SessionsViewModel.Unsent.cs)).
New request remains a separate fresh-target workflow; opening it never transfers the shared text ([shared controller](../src/Kora/SessionsWindowController.cs)).

In every conversation composer, plain **Enter** sends by default and **Shift+Enter**
adds a new line without sending. Turn off **Enter sends the message** in
**Settings > Speech & audio > Input** to make plain Enter add a new line.
The choice applies immediately and survives restarting Kora. **Ctrl+Enter** sends in either mode.
Each keyboard send invokes the same currently enabled Send/Submit button action.
Adding Shift, Alt or Windows to Ctrl+Enter, or Alt or Windows to Enter, does not
use the send shortcut. Input-method composition and multiline paste do not send.
The shortcuts are local to the focused composer, not global hotkeys or shortcuts
for other fields. Existing reply review, admission and in-progress checks remain
unchanged; refused or cancelled admission preserves unsent input.

Closing one view leaves the other view and unsent text intact. Closing the last view protects nonempty input across all topics with Discard/Cancel, even if the selected input is empty. Application exit uses the same protection. No Save-as-document is offered.
Privacy, ownership or session retirement revokes both views without saving or stopping unrelated work ([presentation owner](../src/Kora/SessionsPresentationOwner.cs)).

Questions, approvals, voice focus and legacy response presentation remain in their existing surfaces. Explicit Submit uses the same qualified local host execution as Sessions, not legacy inference. No relatedness, voice routing, history assembly, clipboard or export authority is added.
Installed accessibility, physical storage and provider qualification remain separate ([delivery boundary](../Design/UI_Workspace_And_Windows.md#delivered-compact-selected-session-projection)).

## Wrap editable draft text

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

## Open an original observed tool result

With the conversation open, a successful local answer that actually used a permitted host observation shows **Open observed result** links. Each names its tool, message and result position ([links](../src/Kora/SessionInteractionView.axaml)).
Choose the exact link to inspect its original JSON in Details, including after restart; it is an observation from the displayed original time, not a fresh status query ([exact resolver](../src/Kora.Application/Hosting/SessionWorkspaceService.Conversation.cs)).

With the expanded conversation page in the foreground, type `open observed result application.get_version message 1 result 1`, using the actual presented name, or say it with your current assistant-name prefix ([command](../src/Kora.Core/Commands/WorkspaceSurfaceCommand.cs)).
A tool name matching several results asks you to choose the full message/result name or a native link; it never chooses the newest result or intercepts generic Yes ([choice handling](../src/Kora/SessionsViewModel.Observations.cs)).

Opening does not rerun a tool, contact a model/network, resume Done, extend retention or grant speech, clipboard, export or model-context use ([privacy and restart tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Observations.cs)).
Source/private loss clears the reader; deleted results are unavailable, not reconstructed ([reader regression](../tests/Kora.Windows.IntegrationTests/DetailWindowControllerTests.Observations.cs)).
Only the six built-in local observation tools are supported; hosted, MCP, file, web and customization results are excluded, and unqualified real runtimes remain unavailable ([capture](../src/Kora.Application/Dependencies/ModelTurn.cs)).

## Exact retained original message Details

After **Load conversation** or explicit conversation Search, choose **Details** on one row. The shared row uses the same action in Sessions and compact projections; selecting a session or opening either window does not read/open Details automatically ([shared action](../src/Kora/ConversationPresentation.axaml)).

The separate native window shows the complete unchanged **USER** body as inert plain text. Original session/request/task/sequence, revision, generation/time and USER-source SHA-256 identify that exact retained record. Any genuine finalized **ASSISTANT** answer appears separately with its host turn identity. **HOST** outcome, reason and task state are separate observations, not assistant prose or permission to execute anything ([native chrome](../src/Kora/DetailWindow.axaml.cs)).

Find and exact-source viewing stay passive. Reopening the same unchanged record activates its viewer; eight viewers are allowed. Stale selection/body/source refuses with Refresh rather than opening a newer message. Done reading does not Resume or renew activity. Privacy, owner/source/selection loss, deletion, retention or closure clears private viewer state ([controller](../src/Kora/DetailWindowController.cs)).

These conversation Details grant **no clipboard/export disclosure authority**. Copy exact source, selection, Ctrl+C and automatic copy remain blocked, even after disclosure confirmation; other admitted viewer origins retain their existing policy. Opening Details never generates content, invokes a provider/tool or accesses the network. Exact source, literal USER Find and original-text reuse remain USER-only; they do not silently include assistant output ([copy policy](../src/Kora.Application/Presentation/DetailViewerState.cs)).

## Find a literal in open Details

Type a query in **Literal Find** (`Ctrl+F`), then choose **Find first** or press Enter. **Next** (`F3`) starts after the match end; **Previous** (`Shift+F3`) returns to the previous match in that same nonoverlapping sequence. Find is case-sensitive with unchanged spaces and **does not wrap**. The count status shows the selected match and complete nonoverlapping count, for example **Match 2 of 5**. At a direction boundary the match hides but its ordinal remains; you can reverse direction using the retained cursor. **0 matches** means a completed search found none, not an unavailable or rejected query.

Queries must wholly fit 256 UTF-16 characters / 512 UTF-8 bytes: nonempty well-formed one-line text without unsafe controls. Nothing is normalized or truncated. Only one inert match with an exact end-exclusive UTF-16 location is focused; the complete displayed text and origin stay unchanged.

With the Find query focused, **Ctrl+A** selects the query so you can type its replacement; it does not select the result or switch the reader projection. Outside Find and native code readers, **Ctrl+A** still selects the continuous result text. Clipboard/paste restrictions are unchanged.

Find counts only the current frozen, bounded in-memory reader projection, never another source read or the complete source/corpus/history. **Original text** switches to the admitted source and resets Find. In retained conversation Details, **Find in Kora's status note** counts only the separate already-displayed HOST chrome, not the original USER body or ASSISTANT answer. No targets or hidden fields are combined. Switching targets resets Find.

**Cancel Find** releases the match/cursor, count and ordinal and retains the query; **Clear Find** also releases the query. Both return focus to the query. Query edits and rendering changes reset navigation and make the count unavailable until an explicit Find. Escape closes Details; private/source loss, replacement or closure clears text and prevents old controls from publishing a match or stale count. Failed match focus retires the result. The match follows the reader text scale; the separate accessible count status is not a live region repeatedly announcing query edits.

There is no Find clipboard/paste/export, logging, persistence, provider or network operation, broader Detail opening authority or installed/accessibility/hardware qualification. See the [admitted-text contract](../Design/Information_Display.md#native-admitted-text-literal-find).

With one current Find surface focused, activated **Kora, find text exact literal**, **find next match**, **find previous match** and **clear find** use this same native Find. Prefix each command with your configured assistant name. The content-free readback must complete under unchanged admission; literals and matches are never spoken or retained in session history ([focused voice Find](windows-and-tray.md#activated-voice-for-focused-literal-find)).

## New request with a fresh session

Open **Tray > New request** or **Sessions > New request (fresh target)**. The [isolated composer](../src/Kora/NewRequestView.axaml) now opens in the shared workbench and preserves its own memory draft. This entry never continues the selected, named, recent or Done session or becomes a question/approval input.

Without a mouse, type **open new request** or use activated voice **Kora, open new request** with the current configured name. This opens/activates the same composer only. Reopening an already-visible composer retains its current state; Hide or leaving the view retires review/dictation while preserving unsent memory ([native controller](../src/Kora/NewRequestWindowController.cs)).

No body or target arguments are accepted. Resolve pending questions/approvals first; input, privacy, ownership and call restrictions remain. Opening conveys no Create/Save/Submit authority or delayed opening after closure ([admission](../src/Kora.Application/ViewModels/MainViewModel.NewRequest.cs), [syntax](commands-window-tasks.md#open-the-existing-new-request-composer)).

1. Type the original request; typing saves nothing.
2. Choose **Create conversation**. Inspect the accepted **New session** ID, name, generation and metadata revision. This commits only an empty Active session, not the body.
3. Choose **Review request**, inspect the exact body/target, then separately **Submit request**. Edits or Cancel retire that review, even if the edited bytes later match.

**Hold to dictate** is an explicit native gesture on this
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

**Open conversation** is explicit navigation only. Other sessions' unsent buffers are preserved without a Save/Discard decision, and this New request body is not transferred.
**Check request status** reads the disclosed original session/request/task identity without renewing activity. Storage/audit/admission uncertainty keeps the recoverable draft and exact hold; do not blindly create another target or resubmit.

### Find in the current memory draft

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

## Search one exact retained conversation

Select a session, enter lexical words and choose **Search this conversation** in Sessions or its compact projection.
Both views share query, role, submitted-date bounds, observed task state, results and continuation ([shared search](../src/Kora/SessionsViewModel.ConversationSearch.cs)).
**All**, **USER** and **HOST** select the fields to search. Optional submitted **from** and **through** UTC bounds are inclusive; empty means Any. Use `yyyy-MM-ddTHH:mm:ss.fffffff+00:00` without repair or truncation.
Task state has explicit **Any**; an exact state matches typed HOST outcomes, so USER-only with a state yields zero ([validated predicates](../src/Kora.Core/Conversation/ConversationSearch.cs)).
Editing any predicate retires results and requires explicit Search. Generation/revision/sequence bounds, request/task IDs and terminal outcome/reason predicates remain retired from normal browsing ([shared search](../src/Kora/SessionsViewModel.ConversationSearch.cs)).

Search returns chronological retained messages, not generated summaries. Enter searches; Cancel, Clear or Escape in the query retires search without changing the composer. Changing the exact source or private ownership rejects late results. Opening a view performs no search ([native tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.CompactSearch.cs)).

The bounded reader validates original identity, revision and snapshot continuity. Queries use whole lexical words, not executable instructions; results never add model context, resume work or establish execution authority ([reader](../src/Kora.Application/Hosting/SessionWorkspaceService.ConversationSearch.cs)).

## Find content across conversations

In expanded **Sessions**, choose **Search and filter sessions** and type in
**Search all conversations**. The list filters automatically after a short pause.
Search includes all accessible retained Active and Done conversations, not just
the current list page. It searches saved messages, model answers, commands, and
Kora's reply titles and text. It does not search conversation names, unsent
messages, permission decisions or diagnostic records.

Search matches whole words, ignoring case. Any entered word can match; it is
not a phrase or partial-word search. Enter up to 32 words, no more than 256
characters or 512 UTF-8 bytes, with no word longer than 64 characters. Invalid
text keeps a red border and an explanation until you fix or clear it.

Select a matching conversation. Kora checks the original saved source, shows
**Match 1 of N**, and highlights and focuses the first occurrence. Use
**Next match** and **Previous match**, or F3 and Shift+F3, to move through every
occurrence in that conversation. The first and last matches disable the
corresponding direction. A located model answer shows its complete original
text, rather than treating formatted Markdown positions as original offsets.
Commands and replies can match even when the conversation has no messages.

Typing does not switch or open a conversation. Selecting another conversation
keeps each conversation's unsent message separate. **Clear**, **Cancel**, Escape
in the search box, or collapsing the search clears its temporary query and
matches, without changing the selected conversation or choosing another one.
Clear restores your previous Active/All/Done filter. Closing Sessions or losing
private access clears the search too.

If a saved source changes or disappears, Kora clears stale matches and explains
how to search again; it never opens a replacement message. If a read fails, that
is shown as a failed search, not "no matches". Search does not send or speak
text, resume work, approve questions, change history or renew retention. Query
text and matches are not saved, logged or added to model context.

## Search retained assistant answers

Select the exact retained Active or Done session. In the existing conversation role selector choose **ASSISTANT**, enter lexical words unchanged and choose **Search this conversation**. **All** still searches only USER/HOST fields; **ASSISTANT** searches only complete saved answer bodies, never provider/provenance metadata or an absent answer's USER/HOST text ([role policy](../src/Kora.Core/Conversation/ConversationSearch.cs)).

Use **More matches** for the original bounded snapshot. Each row displays the complete inert saved answer separately from USER and HOST; its existing **Details** action opens the complete record with the ASSISTANT answer shown separately. It does not run, speak or reuse the answer ([shared row](../src/Kora/ConversationPresentation.axaml), [detail action](../src/Kora/SessionsViewModel.Conversation.cs)).

In Sessions and Chat window, **Enter** in the query starts the existing search.
**Tab** enters the matches, arrow keys select a row, and **Tab** continues through
that row's controls to **Details**.
Activate it with **Space** to read that exact kept record. The answer's accessible
name includes its complete displayed text both in the match and in Details,
separately from USER/HOST. **Escape** closes Details without changing the selected
conversation or either conversation's unsent input.

**Stop search** cancels an in-flight search; **Clear search** clears query, role, results and continuation. Query/role edits and Next retire match Details; source/privacy loss and close discard late results. Unsent input remains independent. Passive Done search never resumes work or renews retention, and search creates no new persisted content/index or model/provider call ([search lifetime](../src/Kora/SessionsViewModel.ConversationSearch.cs), [restart/native coverage](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AssistantSearch.cs)).

The existing lexical query and complete-page byte bounds apply unchanged. Submitted-date and typed task-state predicates still AND-compose with the selected field role. [Typed/current-name activated voice](commands-window-tasks.md#search-retained-assistant-answers-explicitly) selects the same ASSISTANT role through the exact addressed host route, without implicit session navigation.

## Exact-session conversation and composer

Open **Sessions**, select the exact session and use **Exact-session conversation and composer**. Its title shows the readable conversation name (or **New session**) once the conversation has content, and is hidden while it is empty. Sessions and compact share this title; internal generations, revisions and private-control epochs are not ordinary session chrome ([target label](../src/Kora/SessionsViewModel.Conversation.cs)).

Read/Next show bounded chronological **USER** messages and separate **HOST** statuses; no model answer is invented. Done history stays readable, but new work requires explicit Resume. Exact authority checks and target/effect disclosures for consequential reviews remain unchanged ([submission admission](../src/Kora.Application/Hosting/SessionConversationService.cs), [disposition review](../src/Kora/SessionsViewModel.cs)).

Typing writes nothing. Switching topics preserves a separate unsent message per exact session, shared by Workbench and Chat window. Closing the last conversation window or exiting Kora saves it, and opening the conversation later brings it back. No Save/Reload/Clear or draft management exists ([buffers](../src/Kora/SessionsViewModel.Unsent.cs)).

### Choose this session's model

Model lists load in the background and refresh every 15 minutes while private
access and model settings allow it. Opening a chat or model menu does not fetch
models or wait for refresh. Initial loading shows **Loading models**; a later
check keeps existing rows and the current choice visible. A chat starts with
the choices saved under **Settings > Models > For new chats** and keeps them
when Settings changes. If no model was selected, choose one in the chat.
Kora never picks a replacement for a missing or unavailable model.

The model chip beside the permission chip shows **Service · Model · Effort** for the next message, **Choose a model** if you haven't selected one, or **Model unavailable** when the choice can't be used. Open it to search available models across providers, including unpinned models. Each provider shows its **Starting model** for this chat. Rows show cost multipliers, provider notices and **Current** for your selection. A provider that can't list models says why, for example that you need to sign in.

Choosing a row changes only this chat. A model keeps the chat's effort and context size when it offers the same options, and otherwise uses its only option or the provider's default, such as **Provider default (Medium)**. If it needs your choice, select **Effort level** and **Context size**, then **Apply**. The **›** button opens the same view for any model. **Use current new-chat settings** replaces this chat's starting choices with the current settings once and clears its overrides. **Refresh** rereads the model list.

Keyboard focus starts in the search box. Search filters by name, keeps the list where it is while you type, and says so when no model matches. Opening or searching the picker doesn't check your account or sign you in.

- **Check availability** checks only that service's model list using any saved sign-in. It doesn't change your model or send a message.
- **Sign in with GitHub** opens **Settings > Models > GitHub Copilot**. Choose **Sign in with GitHub** there to start [GitHub's device sign-in](copilot-requests.md#sign-in-with-github).
- **Sign in to Claude** opens the [private Claude API key form](claude-requests.md#sign-in-to-claude). Enter the key there, never in chat.
- **Sign in again** appears when Kora can no longer use the saved sign-in. For GitHub Copilot, this also opens Settings. A failed model check alone doesn't mean your sign-in expired.

Use the pin button on a model to keep it under **Pinned** at the top of its service; the remaining models are under **Other models**, which you can expand or collapse (it stays open while you search). Pins are saved on this computer only, are shared with **Settings > Models** and the `Pin`/`Unpin` phrases, and never change which model a session uses. A pinned model that a service no longer offers stays under **Pinned** as **Unavailable**, can't be chosen, and can be unpinned. If the saved pins can't be read, the picker says so and offers **Reset pinned models**; nothing else changes ([pin owner](../src/Kora.Application/Configuration/PinnedModelService.cs)).

Screen readers hear each row's model name together with its badges, the provider's notice and, when it can't be chosen, why.

You can switch an existing session from an on-device model to an online model
without starting another session. Choosing an online model, or choosing **Apply**
in its detail view, also allows online processing for this chat without a second
confirmation. The picker identifies the AI service and model.
Future sends may include eligible earlier messages you wrote, including messages
previously processed only on this device. Local-model answers and protected
sources stay excluded. Changing the model sends nothing, keeps your unsent
message and conversation, and leaves app defaults unchanged.

Unknown mode, an independent host restriction, a missing sign-in or an unavailable
model can still prevent the change. The picker explains the reason; nothing is
substituted. Voice and typed model changes give the same processing disclosure
and require confirmation through their original channel.

The change is recorded in the audit log, applies to the next message, and never changes app defaults. A running answer keeps the model it started with. If this session's model is unavailable, **Send** keeps your message and shows why instead of sending it; `/` commands still work ([chip owner](../src/Kora/SessionsViewModel.ChatChoices.cs), [pick rules](../src/Kora.Application/Configuration/SessionProviderProfileConfigurationService.NativePick.cs)).

### Continue another conversation while answering an original question

Use ordinary **Submit** with an admitted local or Claude model and `ask_user`
enabled; there is no separate clarification submit button. Ollama can also ask a
bounded multi-field form; Claude forms remain unavailable
([admission](../src/Kora.Core/Dependencies/ModelToolProtocol.Forms.cs),
[ordinary binding](../src/Kora.Application/Hosting/SessionConversationService.cs)).
When the original
dispatched task asks its question, its retained request leaves the input box and
you may select another conversation and write independent unsent text.

Use the still-open original question window to **Review details**, edit or,
for single-question shapes, **Save draft**, and separately **Submit** or **Cancel question**.
Form edits, including spoken field entry, remain volatile until complete explicit
submission ([form controls](../src/Kora/QuestionWindow.axaml.cs)). Selecting another
conversation changes neither the question's target nor its original expiry.
Submitting an answer does not submit the active conversation's composer or grant
approval.

Return to the original conversation by selecting it in the session list, or choose
**Load conversation** in Session management, to inspect
its genuine retained ASSISTANT answer or truthful HOST outcome. The other
conversation's input and any newer original-conversation input remain unchanged.
Privacy, source loss, expiry and exact-task cancellation still retire the original
wait; no closed or terminal question is recreated ([question owner](../src/Kora/SessionsViewModel.QuestionContinuation.cs)).

If work refresh observes a changed lifecycle or generation, all conversation
views retain the unsent text but disable stale composer and Send controls.
An Active observation alone does not restore eligibility. Select that exact session
again, or use **Load conversation** in Session management, to recover its
current source; other topics' unsent text
remains independent. Submission uncertainty still requires exact receipt
inspection and is not cleared by reading.

**Discard this unsent message...** requires confirmation and affects only that session's input. Closing the last conversation window saves every topic's unsent text without asking; it asks to discard only text it couldn't save. Privacy/ownership/session retirement revokes affected private text without saving ([presentation owner](../src/Kora/SessionsPresentationOwner.cs)).

Deliberate Kora **Exit** and **Restart** save conversation input the same way, protect New request input with Discard/Cancel and retain definition-editor guards. A separate affected-work review includes submitted running and pending requests in **every conversation**, even when the foreground composer is empty. **Cancel** leaves submitted requests unchanged and releases that review's dispatch hold. A fresh **Confirm** using the original input channel withdraws pending requests, stops running originals and waits for their actual resources before closing or restarting Kora. Uncertain release, failed audit/readback or changed input/private source prevents clean shutdown and shows a recovery message; stopped requests are not replayed and retained history/grants are not deleted ([lifecycle operation](../Design/Interaction_And_Sessions.md#reviewed-voluntary-application-exit-and-restart)).

Mandatory privacy/ownership/session-lock retirement and application/OS-required shutdown do not wait to save or review. Text typed since the last save can be lost then, or on forced termination ([native lifetime policy](../src/Kora/NativeShutdownPolicy.cs), [native retirement](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Shutdown.cs)).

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
**Refresh** shows the actual waiting requests in arrival order
and their positions (at most ten pending). Select one and deliberately choose
**Cancel selected request** to cancel only that request before any
provider dispatch. Its submitted history remains; running work and your next
unsent input are unchanged. Both conversation windows use the same controls.

For a tool-free local stream, select **Local only** in Settings and disable the conversation tools through **Manage MCP servers**, including the built-in Kora server. Then use the same **Submit**; it no longer has a separate local-answer button. Tool-enabled turns remain buffered, and no unavailable provider is enabled ([display contract](../Design/Information_Display.md#bounded-provisional-local-answers), [capability controls](../src/Kora.Application/Configuration/McpCapabilityPreferences.cs)).

**Clear waiting requests...** reviews every current never-dispatched request in this one Active conversation. Inspect the complete body-free identities, positions, count, expiry and impact, then independently choose **Clear waiting requests** or **Cancel pending-only review**. Review/cancel has no execution effects; separate confirmation retains original USER/task/audit history while running work continues ([native operation](../src/Kora/SessionsViewModel.PendingConversation.cs)).

New arrivals, dispatch or changed source/authority require fresh review. Results enumerate actual per-entry known/unconfirmed outcomes and remaining host-lane work; an unknown receipt is not a durable all-clear or rollback. Existing dispatch holds remain independent. [Exact typed/activated review](commands-records-and-devices.md#clear-one-ordinary-conversations-pending-work) uses the same cancellation owner; the displayed native confirmation can preserve the original voice source without a new capture.

Next dispatch requires the previous request's successful confirmed completion
and physical resource closure, then current original session/source/provider/
privacy/expiry admission. Failure, cancellation or uncertainty holds automatic
dispatch. **Resume after a problem** is deliberate, not consent renewal, replay,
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

## Ordinary conversation dispatch hold

In Sessions or the expanded conversation, select one Active conversation and
choose **Refresh**, then **Pause sending new requests**. You can do
this while a turn is running or before the next request. A turn already
dispatching or running continues; this is not Stop, suspension or cancellation.
Pending requests remain in arrival order with their original expiry displayed.
You may submit more ordinary requests under the same qualification and limits.
The [host control](../src/Kora.Application/Hosting/SessionConversationService.Pending.cs)
suppresses new start decisions until a deliberate release.

Choose **Resume sending** to remove only your manual hold.
If failure, cancellation or uncertainty also held the lane, its separate
**Resume after a problem** remains necessary. Neither control grants action
approval or clears source, privacy, permission, storage or expiry requirements.
Original authorization deadlines keep running while held. Expired requests
are denied, not renewed or replayed; submit and review a fresh request.
For the [documented native exception](#review-expired-local-text-as-a-new-ordinary-request), voice reaches the same outcome by speaking the request again through addressed-request review, not by reusing expired text.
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

**Mute routine notices until Kora closes** affects Work and Maintenance notice deliveries/rows only, not failures, required questions, work status or recovery. It does not dispatch, change deadlines or create consent. Clear permits future notices, never backlog replay ([quiet controls](../src/Kora/SessionsViewModel.Events.cs)).

With Sessions management already open, [exact typed/current-name voice notice commands](conversation-notices.md#exact-typed-and-spoken-notice-choices) can read the single selected terminal result (display only), review run-wide routine quiet, or review completion speech consent for the exact active voice session. Voice reads back the session and complete effect before same-channel **confirm notice choice**; forbidden speech, protected calls, changed selection/choice or expiry refuse. No notice or answer body is spoken ([shared target](../src/Kora/ConversationNotices/SessionsViewModel.ConversationNotices.cs)).

Selected work retains exact task and queue records, explicit unavailable/Unknown states, captured deadlines and omission markers.
**Refresh selected work**, **Inspect selected work**, eligible **Cancel**, **Remove from queue** and **Clear the queue shown** remain deliberate exact-source operations.
Existing queued records are not dropped or automatically replayed ([work actions](../src/Kora/SessionsViewModel.Work.cs), [queue controls](../src/Kora/SessionsViewModel.Queue.cs)).

Diagnostic-only enqueue, capacity, prerequisite, reorder, expired replacement and dispatch product controls are retired.
Direct version, capability, readiness and runtime observations remain separate useful queries.
This retirement does not qualify a general worker/provider scheduler or change actual task lifecycle/cancellation authority ([command boundary](../src/Kora.Application/Hosting/SessionWorkspaceService.Commands.cs), [read-only capabilities](../src/Kora.Core/Tools/ReadOnlyCapabilityCatalog.cs)).
