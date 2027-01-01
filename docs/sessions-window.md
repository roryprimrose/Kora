# Sessions and conversations

Choose **Sessions** to open Chat. Use the session list to switch conversations
and **More session actions > Activity** to check submitted work. For
the tray, presence, themes and other windows, see
[Windows, tray, and appearance](windows-and-tray.md).

Choose **Open the workbench** to [start or switch conversations](#expand-and-collapse-the-interaction-window). You can [find a message](#find-content-across-conversations), [choose a model for one message](#choose-a-model-for-one-unsent-message) or [stop work without exiting](#stop-all-submitted-work-without-exiting).

The number on **Sessions** counts each conversation that needs attention once, even if it has several items. A bold name or work in progress alone doesn't add to the count. Close session search and select **Needs attention** to [find a missed reply, notification or scheduled result](conversation-notices.md#catch-up-in-sessions).

Want Enter to add a new line instead of sending? Turn off [Enter sends the message](setting:settings.speech-audio.input.enter-submits). To decide what happens when a reply is still in progress, use [Sending while an answer is running](setting:settings.speech-audio.input.submission-defaults).

## Find a conversation and its actions

Choose **New session** from the tray to start a fresh Chat. To return to an existing one, open **Sessions** and [search for words in the title or conversation](#find-content-across-conversations).

The tinted row shows which conversation you've selected. A **bold name** means Kora hasn't yet shown its newest reply at the bottom of the conversation. Bring the unlocked window to the front and scroll to the end, or choose **New messages** when available. Selecting the row, listening or marking the reply reviewed doesn't by itself clear the bold text. Showing the reply doesn't mark it reviewed.

The icon and short label show the most important status first: permission or an answer needed, work to check, work in progress, then a missed reply, notification or scheduled result. With no other status, a larger dot means a new reply hasn't been shown; a small dot means no pending update. **Active** and **Done** label groups, not individual rows.

In compact Chat, choose **Open the workbench** first. In the conversation, open **More session actions**. Use **Tab** or **Shift+Tab** to move through the menu, **Space** to expand or collapse a group and **Esc** to return to the menu button.

**Mark session done**, **Delete session...** and retention are at the top. Answer sources are grouped under **What Kora uses to answer**, and records under **Logs and audit**:

- In **What Kora uses to answer**, **Memories...** lets you inspect what Kora remembers. Saving a memory doesn't automatically share it. [Review what to include](reviewed-context.md) for one answer.
- In the same group, choose **Instructions for this conversation...** for ongoing guidance or **Use an instruction once...** for a single message. **Use earlier messages...** and **Combine messages, instructions and memories...** let you review the sources before sending.
- Choose **Knowledge source...** in that group to [link a knowledge source](knowledge-sources.md#keep-one-knowledge-source-with-a-conversation).
- **Discard unsent message...** asks before removing just this conversation's text.
- **How long to keep this conversation...** shows the current retention information. Review any new dates and immediate consequences before confirming. This doesn't change [how long audit records are kept](settings.md#future-only-audit-retention).
- In **Activity**, choose **Read activity** to see recorded work and decisions. Opening the tab doesn't load them. Each entry shows what happened, such as **Request finished** or **Question answered**, and its entry number. Entries don't show times. If text is missing, removed or too large to show, the entry says so. You can also **Check work**, **Review answers** or manage notices. Below these, set apart: **Stop all work...** reviews work in every conversation and leaves Kora open. **Stop work and delete this conversation...** is a separate destructive review for this conversation only. Nothing stops or is deleted until you confirm.

## Schedule a prompt with Automations

In Chat, choose **Open the workbench**, then **Automations** (the clock icon) > **New automation**. Each run starts a new session without this chat's messages or attachments.

You can also [schedule a prompt by voice or text](commands.md#manage-automations), for example `Remind me in 30 minutes to call John`. Check the prompt and time before you confirm.

1. Enter a one-line **Name** (up to 120 characters) and a **Prompt** (up to 4,096 characters). Include everything the new session needs. Leave out passwords and keys.
2. Choose a **Schedule**. For **Once, after a delay**, enter a positive whole number of minutes, such as `30`. The delay starts when you choose **Review**. For **Once, on a date**, choose a future date, time and time zone.
3. For **Daily** or **Weekdays (Monday to Friday)**, choose a time and time zone instead. The schedule stays in that zone when you travel. If the clocks skip that time, Kora skips that run. If the time occurs twice, Kora uses the first one.
4. Under **Model for future runs**, check **Service**, **Model**, **Effort** and **Context size**. Kora starts with your [new chat settings](settings.md#app-default-service-and-desired-profiles) when available. An online model sends the prompt to that service when the run is allowed, using the selected account.
5. Choose **Review**. Check the exact prompt, model, schedule and next run in your local time. Choose **Back to edit** to make changes or **Save automation** to confirm. Saving doesn't send the prompt now.

### While your PC is locked

Keep the PC awake and Kora running. If Kora can confirm that your Windows session is locked and it still controls the session, a scheduled prompt can run without showing or speaking the result. That includes sending the prompt to the selected online service when allowed. Kora won't start a run if Windows reports a disconnected or unknown session.

Scheduling doesn't grant permission. Steps such as reading a web page, calling an MCP tool or running a script can wait for you to unlock the PC before Kora checks permissions. Unlocking doesn't approve anything. [Check Sessions](conversation-notices.md#catch-up-in-sessions) for the result, a question or a reason the run didn't finish.

### Manage an automation and check a run

Select the automation to see its next run and **Run history**. Choose **Open session** beside a run when available. If Kora couldn't confirm a change, choose **Refresh** and check the saved details and history before repeating it.

- **Run now** requests a new session. Check the result in **Run history**. If you see **Outcome unknown**, check what happened before requesting another run to avoid repeating an action.
- **Skip next** skips one scheduled run. **Pause** stops future starts. **Resume** doesn't catch up on paused runs. If a one-time date has passed, choose **Edit** and set a future time first.
- **Edit** changes future runs. **Delete** removes the saved prompt and schedule without stopping or deleting existing sessions. Review the effect and confirm the action or choose **Cancel**.

### Missed runs and unavailable models

If Kora was closed or the PC was asleep, Kora considers only the latest missed run for each automation. It can start automatically up to 30 minutes late. After that, select the automation marked **Missed** and choose **Run now** or **Skip**.

Changing the default model for new chats doesn't change the automation's model. Kora won't switch models or accounts for you. A **Retiring** notice alone doesn't stop a run.

If the model isn't available, check the service and sign-in under **Settings > Models**, then choose **Change model** > **Check availability** in the automation. Choose an available model and options, then **Review** > **Save automation**. This doesn't retry a blocked run.

**On-device only** and **Prefer on-device** prevent automatic online runs. Choose an on-device model for this automation, or select **Prefer online** under **Settings > Models > For new chats > AI service mode for new sessions**. That setting affects all new sessions. If Kora can't confirm the mode, choose **Refresh** from that setting's actions menu.

## Attach a file or use a tool

1. In an active conversation, choose the paperclip (**Attachments**) and **Attach a file...**. Check the file and the conversation before you confirm. **View or remove attachment...** appears once the conversation has a saved copy, even if you later mark it Done.
2. When the saved copy is ready in an active conversation, choose **Ask about this attachment...**. Enter the question separately. Review the evidence and give permission for this use only. Attaching a file isn't permission to send it to a model.
3. To find a file in another conversation, choose **Find attachments across sessions...**, then **Search**. Open **More filters and sorting** to narrow the list; the line under it shows the filters in use. It opens automatically for a prepared exact ID.

Choose **Tools** to review an available tool and its inputs before running it. A tool described as read-only isn't necessarily isolated from your device or a network. Check the destination and permissions. [Reviewing a saved result](mcp-result-follow-up.md) doesn't run the tool again.

## Disable or forget selected session memories by voice

Select one conversation in Sessions, then say `Kora, memory list selected` using the current assistant name. Say `Kora, memory disable 3,1` or `Kora, memory forget 3,1` to choose that exact numbered subset in that order. Numbers refer only to the last unchanged list; they never select all memories.

Kora reads back the conversation, action and count without speaking memory values. The actions run sequentially, stop at the first failure and leave earlier changes applied. Forget removes application content irreversibly; it does not promise physical erasure. Separately say `Kora, confirm memory choice` within two minutes, or `Kora, cancel memory choice`. Either original typed input or activated voice can answer a batch review.

Voice requires private speech output outside a protected call. Changing the conversation, memory list, privacy or control admission retires the review. Check each result before repeating anything. The [Select several](profile-memory.md#inspect-edit-disable-and-forget) controls also stop at the first failure.

## Optional local model answer about remaining work

In the full or compact conversation, expand **Optional local model answer about this conversation's remaining work**. Enable the optional operation for this private view; it starts off in each new view. The selected conversation is the source. Enter your question and choose a different existing Active idle answer conversation.

Choose **Review what will be shared**. Read the complete question, policy, body-free work facts, local catalogue selection, destination and retention disclosure. Review alone neither calls a model nor saves a message.
Choose **Get answer** once, or **Cancel / clear management review**.

Disabling the operation, editing the question/destination, changing the source, closing the view or losing private access retires the review. No submitted message bodies or unsent composer text are read. It cannot change work or approve effects. Source work continues; manual status and stop remain available.

Production management inference is unqualified and unavailable. If a separately qualified local host is provided, the complete input/output are bounded to 32/4 KiB and one attempt has at most fifteen seconds.
Source observations expire after ten seconds; changed or expired facts refuse an answer. Missing/omitted or diagnostic-queue records require manual status instead.

Inspect the reported HOST outcome and actual retained answer in the destination. An unavailable or unconfirmed result is not an answer; do not retry automatically. The evidence is not saved as history, although the retained answer may repeat its metadata.
No remote fallback, work mutation or provider enablement is introduced.

## Stop all submitted work without exiting

In Chat, open **More session actions > Activity** and choose **Stop all work...**. Opening,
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

Use **Open the workbench** in the Chat window header, **Tray > Show sessions**,
**Ctrl+Shift+S**, or type `show me the current sessions`. With voice, use the
current assistant name, for example `Kora, show me the current sessions`.
The existing response window expands rather than opening another conversation window.
It is resizable and stays open while you read; ordinary response timeout does not hide it.
Drag the assistant name in the header to move it. **Hide** dismisses presentation
without answering or rejecting anything; tray/Show sessions brings it back.

The left pane lists a bounded page of Active and Done sessions. Select **+**
(New session) and start typing straight away. Kora keeps your other sessions'
unsent messages separate. You can send once the new Active session opens.
If it doesn't open, copy your text before choosing **Discard text** or leaving
the view. Kora doesn't save that text or move it to another session.

Separate **Active** and **Done** headings replace the sidebar's lifecycle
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
overwrite your choices.
Choose **Search sessions** to search titles and saved content together.
When browsing without a search, choose **Next page** if available
below the list to see them. The list updates itself
when any session is added, renamed, finished, resumed or removed, including by
voice or another window, and the open session stays in it. Background progress
does not rearrange this page. A session that accepts messages is always open:
showing Sessions or refreshing opens the most recently used
Active session on the page. When there is none, Kora starts a "New session".
Kora doesn't automatically select a search result.

Right-click a session, or focus it and press **Shift+F10** or the **Menu** key.
Opening the menu leaves your current conversation open. Choose an action to
work with that row's session, even if another session has the same name.
Choose **Permissions...** for an active conversation, or select the
**Conversation permissions** shield in Chat. Compact Chat expands and opens
the **Permissions** tab in Details. Choose the shield again to return to that tab.

These permissions apply only to this conversation and end when you mark it
done. **View script** opens the saved script in a separate read-only tab.
Closing a tab doesn't remove a permission. Closing the last tab hides Details;
Chat stays expanded until you collapse it. For permissions that apply across
conversations, choose **Manage saved permissions**.

To change a title, choose **Rename**, enter the new name and choose **Rename**
to save it. Renaming a Done session leaves it Done.

### Finish, resume or delete a session

Hover over a session or focus it with the keyboard. Choose the **Mark done**
tick to move an Active session to Done, or **Restore session** to move it back
to Active. You can also use the row menu without opening the session. To finish
the conversation you have open, choose **More session actions > Mark session done**
in Chat. An open Done conversation shows **Restore session** above its messages
and hides the message box and **Send**, so there's more room for history. You
can still view the model and attachments.

**Mark done stops the current answer and cancels messages waiting to send in
that session without asking again.** It waits for the work to stop. It doesn't
undo actions already taken or stop other sessions. The messages and their
cancellation records stay in the conversation.

Marking a session done ends its session permissions and closes questions and
Details prompts without answering them or granting permission.
You can still read it without restarting its retention clock. Restoring it
lets you edit messages again. It doesn't reopen questions, rerun work or restore approvals.

You can mark a session done with an unsent message. The message stays with
that session. It isn't sent or shown in another conversation, or while the
session is Done. Choose
**Restore session** to edit it again, even if you closed Kora while the session was Done.

If you see **The request timed out.**, Kora didn't get an answer in time.
Kora tries to stop work on that request. It doesn't stop your other requests
or undo actions already taken.

You don't need to retry a past request to mark the session done, restore it
or review deletion. Kora checks the saved records, including older conversations.
The timeout or cancellation stays in the history until you delete the session.

If GitHub Copilot didn't return a confirmed reply, the request may still have
reached the model. Kora checks for remaining work automatically. When it's safe
to continue, type a **different** message and choose **Send**. Kora won't
resend the earlier request or include it in the new message. You can also mark
the recovered session done or delete it directly. You don't need to open
Activity first.

If the session stays Active, check the message below the list. Open the session
you tried to finish, even if a different conversation is showing. If the
waiting messages changed, check them before choosing **Mark done** again.
Choose **More session actions > Activity > Check work** to
inspect unfinished or uncertain requests. Checking doesn't stop work or clear
an uncertain outcome.

To delete a session from the list, choose **Delete session...** from its row
menu. Done sessions also have a **Delete session** icon. A confirmation
appears over the list without switching conversations. To delete the
conversation you have open, choose **More session actions > Delete session...**.
In either case, Kora asks **Delete "name"? You can't undo this.**
Choose **Delete** to delete it, or **Cancel** or **Escape** to keep the
conversation and its unsent message.

When you delete the last Active conversation, Kora opens a blank session and
adds it to the list. This also applies after a confirmed stop and delete or a
retention review that deletes the conversation. If the request came from voice,
Kora shows a notice that it started a new conversation. Done sessions don't
count as Active. If Kora couldn't check for other Active sessions, or isn't sure
the new session was started, check the list, then choose **New session** if
there isn't one.

#### What deleting a session removes and keeps

Deletion can't be undone. Kora removes the session's messages, its unsent
message and saved text, session-only memories and Kora's own copies of its
attachments and screenshots. Your original files don't change. Audit records,
diagnostics, Always permissions, device-profile memories and provider accounts
have their own lifetimes and are kept. Exports you made and copies held by AI
services aren't erased, and deletion isn't forensic erasure. The delete
question doesn't repeat this list; a review opened with
`review session disposition` shows the full inventory.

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
If naming is interrupted but the message is sent, reading the chat again can
restore its first-line title.
Applied session instructions remain applied through automatic title changes.

A dot marks another session that needs you: a question or approval is waiting,
or a reply finished while you were in a different session. The session, including the
Chat window, shows **N other sessions need you**; select it to open the next one.
Opening a session clears its finished-reply mark; a waiting question stays marked
until it is answered or cancelled. The mark records only which session, not content.

The session list shows your conversations. Kora also keeps records of its own
settings changes, such as **Startup at sign-in** or **Instructions**, in internal
sessions; those, and any unnamed session, aren't listed unless they hold
conversation content. They stay stored for auditing and are cleaned up by session
retention.

Click a session to open it: Kora loads its latest messages, permission level and
model.
You can also say/type `select the top session`, `select the last session`
or `select the third session`; these commands select without reading.
Spoken commands require the current name prefix.
First through twenty-fifth are supported. Positions count from the top of the
loaded page, not the current scroll position; Last means the last row on that
page, not the last saved session. Keep the session list displayed when using
these commands. A missing or changed target is refused rather than replaced.

Chat shows the selected conversation and its message box, permission level, model and **Send**.
When the microphone button is available, hold it for **Push to talk**. This is a voice request, not [literal dictation](session-dictation.md). To check the reply mode and draft size for one message, open [How to reply to this message...](responses-and-calls.md#choose-output-for-one-new-task) from **More session actions**.

Type Markdown in the message box. **Preview** is available once you type
something other than spaces or line breaks. Choose it to see the formatting as
you type, or choose it again to hide the preview. Use **Shift+Enter** for a new
line. Previewing doesn't send or change your message.

Preview, sent messages and completed answers show Markdown. While an answer
is still arriving, you see plain text. Try `**bold**`, `*italic*`, a heading
starting with `# `, a list starting with `- `, a quote starting with `> ` or
a code block between lines of three backticks. Use two tildes on each side
of words to strike them out. Task lists show **Checked** or **Unchecked**;
they don't create tasks or change their status.

To make a table, leave a blank line before and after it. Use the same number
of cells in each row. For example:

1. Type `| City | State |` for the column names.
2. On the next line, type `| --- | --- |` to separate the names from the data.
3. On the next line, type `| Seattle | Washington |`.

Scroll sideways to read wide tables. Keep each table to 8 columns and 32 rows
including the header, with at most 128 cells across the message and 2,048
UTF-8 bytes per cell. If Chat can't format the message, it shows the original
text instead.

Links and web addresses don't open. HTML and image references stay as text.
Chat shows Mermaid code without drawing it. To draw a supported diagram in
an answer, open **Details** and choose **Render selected Mermaid diagram**
([Read diagrams](diagrams.md)).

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
In the Workbench, the session's **...** menu has **Activity** and, under **Logs and audit**,
**Session logs** and **Session audit**. Choose **Activity > Review answers** to check outstanding answers.
User input, any genuine assistant answer and native action outcomes are distinct.
Activity contains the existing task/question/answer/decision records; it is not
a complete tool trace or exact-grant-change feed. Requests and decisions show only
their outcome because Kora doesn't save text for them. **Missing activity** marks a
part of the record Kora can't show; it doesn't fill it in. Historical records and their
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
In **More session actions**, expand **What Kora uses to answer** for memories and instructions. Retention and **Activity** are on the main menu.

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
placing two unreadable panes side by side. Choose **Conversation** or the
**Hide details** icon in the title bar to return without losing unsent text.
Resizing and switching views never submit text or read another session.

The Workbench has a vertical activity rail of icons with tooltips. At the top are
**Sessions**, **Customizations**, **Permissions** and **Audit**.
At the bottom are **Settings**, **Logs** and **Help**. The current view's icon is
highlighted across its full button, with a selected edge band. A dot on **Sessions** shows that a question or permission prompt is waiting in any session,
and a **Pending reviews** icon appears only while hidden review tabs exist. The normal Settings, Help,
permission inventory, evidence, shared customization editor and Activity use this same window. The existing
specialist setup/account and native question/review workflows still have
separate surfaces.

Collapse keeps the selected conversation as the Chat window. If no session is
selected, the Chat window opens your most recently used Active session, or
starts a "New session" when there is none. The
Chat window has no session list: select the session title to choose another
active session without changing the expanded list's filter, or choose **New session** at the top to start one. Expand
returns to the same conversation.

## Kora's replies and status line

When you run a command from a session (start with `/` or the assistant name) or by
voice, Kora's reply is kept in the session as a **Kora** entry. Other Kora messages,
such as a failure or background status, appear on a status line just above the
message box. **Dismiss** (×) hides the current message; a new message shows the
line again. The status line also holds a reply's offers and controls, such as
actions, web results, **Read aloud**, **Show details**, **Cancel** and **Stop
speaking**.
Type `/` in the message box to see matching commands.

Typed input and activated voice support these bounded operations:

- **show me the conversation history for this session** reads the selected conversation's bounded page; no selection means an explicit refusal, not a guessed session.
- **show me the settings for the Kora presence** selects Appearance and scrolls/focuses Presence, without changing settings.
- **show me the MCP servers** displays registered metadata, including disabled entries; no endpoint or credential fields are opened.
- **Is there an MCP server for WorkIQ?** checks the current registered metadata and states that scope. It does not search the internet or establish connector readiness.
- **open audit** and its compatible **open activity history** alias open [Audit](privacy-safety-and-logs.md#committed-authority-audit-inspection). **open logs** opens the separate Logs pane. Explicit manual opening reads the destination's bounded defaults; passive restoration never reads. During a protected call the compatible typed **open activity history** route opens without reading; other voice, dictation and record-search call restrictions remain.
- **show today's denied actions** searches committed decisions across the app since local midnight. **show me the audit history** searches the same saved records without a time or outcome filter. **show session audit** reads only the selected session.
- **show recent diagnostics** searches the selected conversation's last hour of diagnostic logs, including information messages. Voice requires the session readback. Choose **Logs** in the rail to inspect logs on screen. Raw records aren't read aloud.
- **show session logs** opens the selected session's bounded diagnostic log page. Activated voice first reads back that exact session and the display-only operation; log contents are never spoken. Forbidden/incomplete speech readback, protected calls or changed selection/input/private ownership refuse the voice route. The audit retains the voice channel and selected target.

The audit prompts preserve the original typed/activated-voice channel and do not automatically speak results, send them to a model or approve an operation.

Questions owned by the response window now appear as original-question cards in the same window. They retain their original source and expiry, independently of the selected conversation. Hide/minimize does not answer or cancel them; use **Return to this original question** for a fresh presentation. **Submit answer** and **Cancel question** remain separate actions.

Complete question, MCP schema, policy and clipboard-snapshot reviews now use supporting native tabs. Hiding or switching a review clears its private displayed text and retires review acknowledgement; it does not answer or approve. **Return to main view** closes the pane, and the **Pending reviews** rail icon returns to the headers without renewing retired consent.

In **More session actions > What Kora uses to answer**, choose **Use earlier messages...** or **Combine messages, instructions and memories...**. Review the complete sources and confirm separately. Leaving the review clears the selection and consent, not the unsent message.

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
authority.

Untargeted requests use [reviewed local relatedness](session-routing.md), not
automatic destination submission. The session list is not supplied to a model by
these navigation commands.
The approved design uses relatedness routing in both window modes: selection
supplies context, not a lock for unrelated general voice requests. Exact composers
and the fresh-target **New conversation** workflow remain available independently;
expansion does not add model availability or permissions.

## Retry a message in this chat

If the latest message failed, choose **Retry** beside the failure to send it
once with the **original model and options**. There's no extra retry confirmation.
If the original model was online, the retry goes online too, even if you've
since selected an on-device model. The usual permission and sending checks
still apply. Retry leaves the message box and its model choice unchanged.

To use a different model, choose it in the message box and send a new message.
Kora won't substitute a different model if the original is unavailable.
Retry isn't offered if Kora can't confirm the failed attempt, its original
model or that its work stopped safely. It won't resume other waiting messages
or a manual pause. Check waiting messages before choosing **Resume after a problem**
or **Resume sending**: they may start, but the failed message won't repeat.

For an answered message, choose **Retry** to review a replacement. To change it,
choose **Edit**, change the text in the separate box and choose **Review changes**.
Check the message, current model, earlier context and number of later messages.
Choose **Retry message** or **Send edited message** to make one new attempt.
**Cancel** changes nothing. Your unsent message stays in the usual message box.

Once Kora accepts the replacement, it removes the old answer and all later
messages from the active chat and future model context, even if the new attempt
fails. Private history and audit stay unchanged. This does not restore files or
undo external actions. Old tool calls, approvals and clarification answers are
not replayed; any new repeated action needs its own fresh review.

If a message timed out while later messages were waiting, sending stays held.
Choose **Retry** on the timed-out message to review sending it again ahead of
them with the current model. Check the number of waiting and expired messages,
then choose **Retry message**. Only that message and its timed-out answer leave
the active chat. Waiting messages stay held in their original order and can
still expire; choose **Resume after a problem** when you want to send them.
Expired messages stay in the chat as expired and are never sent. The new
attempt appears after them in the chat.

This is offered only when Kora confirmed the message timed out and its work
stopped safely. It isn't offered for an unconfirmed send, after you edit the
message, when a command reply follows it, or after Kora restarts. If the retry
times out too, Kora keeps the waiting messages held and asks you to choose
**Resume after a problem** before you can retry it again. If a waiting message
starts, finishes or expires while you review, review again; nothing was sent.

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

## Review expired local text as a new ordinary request

In expanded **Sessions**, choose **Load conversation**, select the original
expired USER row, then **Send expired text as a new request...**.
Read its complete unchanged body, host no-dispatch evidence, original channel,
current Active destination and current local provider/profile. Separately choose
**Send as new request (on this device)**, or **Decline fresh request review**.
This completes a new ordinary request, not composer preparation or an old-task retry.

Only retained bare sources recorded through the former **Answer locally (no tools)** route with confirmed
pre-dispatch **Denied / ContextExpired** in the current Active session generation
are supported. History from before Done/Resume remains readable but cannot supply
this fresh review. Old records without this
provenance, ordinary tool-capable Send, interrupted/uncertain/dispatched work,
hosted, clipboard, files, MCP and reviewed evidence need their independent existing
fresh routes. An applying session instruction is refused here rather than silently
reused or omitted. No model/account/profile is guessed when the original never
recorded it.

Confirmation retains a distinct USER/task at the normal FIFO tail with new IDs and
a fifteen-second context from this new confirmation, including time spent validating
it; validation does not restart the clock. The original task, denied
outcome, history and unrelated unsent input remain unchanged. The new record keeps
historical source attribution separate from its fresh native initiator; clicking
cannot renew a voice operation. A qualified runtime can retain its actual answer;
unqualified runtime admission remains unavailable, never fallback.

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
Normal capacity, message, byte, budget and resource limits still apply.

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

**Not marked reviewed** does not mean unread: Kora cannot prove that a person read or understood an answer. Opening, rendering, polling, browsing and paging never mark anything automatically. Read again for new background answers. Flags survive restart only while the source history remains retained.

Changed or removed sources, privacy/ownership loss, cancellation, malformed saved state or uncertain readback report **Unavailable**, not a zero remaining count or successful mark. Read again explicitly after recovery; no automatic retry or rollback is inferred. Confirmed older history with no acknowledgement starts as not marked.

With the same single answer selected and its current canonical Details open in private Sessions, original typed input or current-name activated voice can also use **mark answer reviewed** / **unmark answer reviewed**. Voice reads the conversation name and answer sequence before the same audited mutation; it refuses forbidden speech, protected calls and stale source, selection or presentation. Voice never becomes LocalUi in the audit. After a voice change, explicitly **Read again**; no refreshed or zero count is assumed.

This metadata choice does not Resume a Done conversation, renew retention, send model input, change grants, dispatch work, copy an answer body or save unsent text. Deleting source history also removes its owned review metadata under the existing deletion policy.

## Details beside the conversation

After explicitly reading a conversation or selecting an activity receipt, use
**Message details**, **Open full detailed answer** or **Activity details**.
The Workbench opens a Details pane beside the conversation and composer;
it does not open another session-result window or repeat the task.
Each message link opens that exact original or answer, including earlier results.

When both panes fit, drag the divider or focus it and press Left or Right.
This keeps your selection and Find results. In a narrow window, Details uses
the full reading area instead.

To hide the pane, choose **Hide details** in the title bar. It's the split-pane
icon next to **Switch to the chat window** and appears only while Details is open.
You can also focus it with Tab and press Enter or Space. This leaves the
conversation and unsent text intact. To reopen a result, use its message link
or type `show details`. Kora checks access again before showing the last
available item you chose or offering a choice. Reading positions and the
split are kept in memory only.

Choose **x** on a document tab to close that document. Press **Escape** while
reading to hide Details without removing the tab; if the Find or Go to line bar
is open, Escape closes that bar first. Press F6 to move between the
conversation and Details. In a narrow window, you can
also choose **Conversation**.

Details uses the same document panel as **Customizations**. Find stays hidden
until you press Ctrl+F. Text views and copy choices are in **…**, and a
confirmation that must happen first appears as a banner above the document.

**Hide details** or `hide details` returns focus to the original message or
answer link if it's still on the page. Otherwise, focus returns to the
conversation. None of these actions sends your message or reruns work.

In **More session actions > Logs and audit**, choose **Session logs** or
**Session audit** to read records for this session only. Details show each
event, the local time and the source. An approval doesn't mean the approved
action ran. These commands create separately labelled HOST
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
Kora reads only committed **AuthorityAudit** records for that exact original session, request and task, then opens the existing Details pane. It does not read other requests, replay the operation or call a model.
Audit results appear only in Details, not as new messages or result links in the conversation. Repeated reads leave the chat and its message numbers unchanged. Reopen an available result through its Details tab or the Details chooser.

**Next request-audit snapshot page** continues the same bounded signed snapshot; it does not refresh or widen the query.
Missing records or terminal evidence do not prove that work is running, succeeded or had an effect. The page labels its availability and whether more bounded evidence remains.
With a conversation selected and a page explicitly read, say `<assistant>, read request audit` for the latest original request on that page. Say `<assistant>, next request audit page` to continue its selected signed snapshot. No selection, unread/empty pages, changed pages or stale messages refuse the route.

Voice reads retain `ActivatedVoice` origin and a causal link; clicks retain `LocalUi`. Neither admits model access. The spoken result uses the configured assistant name, record count and page availability, with Details on screen; audit content, message text and identities are never spoken.

The original retained message is revalidated before and after the read and during passive page revalidation. Message/source, selection, private-control or native-presenter retirement blocks late publication and old Next controls.
Reading leaves unsent input, session lifecycle, meaningful activity, grants and independent audit retention unchanged; no clipboard, export, audit-content speech or context-use authority is added.

## Workspace surface navigation

`open sessions`, `show sessions`, `show me the current sessions` and `expand conversation` open Chat in the workbench. `open compact conversation` returns to compact Chat.

`open all work` opens the **Requests** list in **Activity**, not a list of all conversations. Choose **Refresh requests** to read the selected conversation's requests. Use **Back to conversation** to return to Chat. Opening Activity doesn't submit, resume or approve work. Unsent text, questions and approvals stay with their original conversation.

If access to the original window changes, Kora won't open it later on your behalf. After you regain access, use the [window command](commands.md#open-existing-workspace-surfaces) again.

## Compact selected-session conversation

Type `collapse conversation` to keep the selected conversation in compact Chat. Choose **Open the workbench** to see the full session list and Activity. The separate Compact compatibility window has its own controls, including **Dictate session message...** when available. It isn't the microphone in Chat.

The Chat window and workbench share the same unsent text for each conversation. Switching conversations keeps each message separate. Only sending it adds it to the conversation.

In every conversation composer, plain **Enter** sends by default and **Shift+Enter**
adds a new line without sending. Turn off **Enter sends the message** in
**Settings > Sessions > Sending** to make plain Enter add a new line.
The choice applies immediately and survives restarting Kora. **Ctrl+Enter** sends in either mode.
Each keyboard send invokes the same currently enabled Send/Submit button action.
Adding Shift, Alt or Windows to Ctrl+Enter, or Alt or Windows to Enter, does not
use the send shortcut. Input-method composition and multiline paste do not send.
The shortcuts are local to the focused composer, not global hotkeys or shortcuts
for other fields. Existing reply review, admission and in-progress checks remain
unchanged; refused or cancelled admission preserves unsent input.

Closing one view leaves the other view and unsent text intact. Closing the last conversation window or exiting Kora saves unsent text privately for each conversation. Opening it again restores the text without sending it.
Privacy, ownership or session retirement revokes both views without saving or stopping unrelated work.

Questions, approvals, voice focus and legacy response presentation remain in their existing surfaces. Explicit Submit uses the same qualified local host execution as Sessions, not legacy inference. No relatedness, voice routing, history assembly, clipboard or export authority is added.
Installed accessibility, physical storage and provider qualification remain separate.

## Wrap editable draft text

**Wrap draft text** is a native keyboard-focusable checkbox beside the editable
draft in Sessions and compact Sessions. Each starts checked, as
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

With the conversation open, a successful local answer that actually used a permitted host observation shows **Open observed result** links. Each names its tool, message and result position.
Choose the exact link to inspect its original JSON in Details, including after restart; it is an observation from the displayed original time, not a fresh status query.

With the expanded conversation page in the foreground, type `open observed result application.get_version message 1 result 1`, using the actual presented name, or say it with your current assistant-name prefix.
A tool name matching several results asks you to choose the full message/result name or a native link; it never chooses the newest result or intercepts generic Yes.

Opening does not rerun a tool, contact a model/network, resume Done, extend retention or grant speech, clipboard, export or model-context use.
Source/private loss clears the reader; deleted results are unavailable, not reconstructed.
Only the six built-in local observation tools are supported; hosted, MCP, file, web and customization results are excluded, and unqualified real runtimes remain unavailable.

## Exact retained original message Details

After **Load conversation** or explicit conversation Search, choose **Details** on one row. The shared row uses the same action in Sessions and compact projections; selecting a session or opening either window does not read/open Details automatically.

The separate native window shows the complete unchanged **USER** body as inert plain text. Original session/request/task/sequence, revision, generation/time and USER-source SHA-256 identify that exact retained record. Any genuine finalized **ASSISTANT** answer appears separately with its host turn identity. **HOST** outcome, reason and task state are separate observations, not assistant prose or permission to execute anything.

Find and exact-source viewing stay passive. Reopening the same unchanged record activates its viewer; eight viewers are allowed. Stale selection/body/source refuses with Refresh rather than opening a newer message. Done reading does not Resume or renew activity. Privacy, owner/source/selection loss, deletion, retention or closure clears private viewer state.

These conversation Details grant **no clipboard/export disclosure authority**. Copy exact source, selection, Ctrl+C and automatic copy remain blocked, even after disclosure confirmation; other admitted viewer origins retain their existing policy. Opening Details never generates content, invokes a provider/tool or accesses the network. Exact source and literal USER Find remain USER-only; they do not silently include assistant output.

## Find a literal in open Details

Press `Ctrl+F` to open the **Literal Find** bar at the top right of the document, type a query, then choose **Find first** or press Enter. **Next** (`F3`) starts after the match end; **Previous** (`Shift+F3`) returns to the previous match in that same nonoverlapping sequence. Find is case-sensitive with unchanged spaces and **does not wrap**. The count status shows the selected match and complete nonoverlapping count, for example **Match 2 of 5**. At a direction boundary the match hides but its ordinal remains; you can reverse direction using the retained cursor. **0 matches** means a completed search found none, not an unavailable or rejected query.

Queries must wholly fit 256 UTF-16 characters / 512 UTF-8 bytes: nonempty well-formed one-line text without unsafe controls. Nothing is normalized or truncated. Only one inert match with an exact end-exclusive UTF-16 location is focused; the complete displayed text and origin stay unchanged.

With the Find query focused, **Ctrl+A** selects the query so you can type its replacement; it does not select the result or switch the reader projection. Outside Find and native code readers, **Ctrl+A** still selects the continuous result text. Clipboard/paste restrictions are unchanged.

Find counts only the current frozen, bounded in-memory reader projection, never another source read or the complete source/corpus/history. **Original text** switches to the admitted source and resets Find. In retained conversation Details, **Find in request status** counts only the separate already-displayed HOST chrome, not the original USER body or ASSISTANT answer. No targets or hidden fields are combined. Switching targets resets Find.

**Cancel Find** releases the match/cursor, count and ordinal and retains the query; **Clear Find** also releases the query. Both return focus to the query. Query edits and rendering changes reset navigation and make the count unavailable until an explicit Find. Escape closes the Find bar, then a second Escape closes Details; private/source loss, replacement or closure clears text and prevents old controls from publishing a match or stale count. Failed match focus retires the result. The match follows the reader text scale; the separate accessible count status is not a live region repeatedly announcing query edits.

Find doesn't copy, paste, export, log or save your search. It doesn't send your search online or open additional details.

With one current Find surface focused, activated **Kora, find text exact literal**, **find next match**, **find previous match** and **clear find** use this same native Find. Prefix each command with your configured assistant name. The content-free readback must complete under unchanged admission; literals and matches are never spoken or retained in session history ([focused voice Find](windows-and-tray.md#activated-voice-for-focused-literal-find)).

## Search one exact retained conversation

Select a session, enter lexical words and choose **Search this conversation** in Sessions or its compact projection.
Both views share query, role, submitted-date bounds, observed task state, results and continuation.
**All**, **USER** and **HOST** select the fields to search. Optional submitted **from** and **through** UTC bounds are inclusive; empty means Any. Use `yyyy-MM-ddTHH:mm:ss.fffffff+00:00` without repair or truncation.
Task state has explicit **Any**; an exact state matches typed HOST outcomes, so USER-only with a state yields zero.
Editing any predicate retires results and requires explicit Search. Generation/revision/sequence bounds, request/task IDs and terminal outcome/reason predicates remain retired from normal browsing.

Search returns chronological retained messages, not generated summaries. Enter searches; Cancel, Clear or Escape in the query retires search without changing the composer. Changing the exact source or private ownership rejects late results. Opening a view performs no search.

The bounded reader validates original identity, revision and snapshot continuity. Queries use whole lexical words, not executable instructions; results never add model context, resume work or establish execution authority.

## Find content across conversations

In expanded **Sessions**, choose **Search sessions** and type in
**Search titles and content**. The list filters automatically after a short pause.
Search includes all accessible retained Active and Done conversations, not just
the current list page. It searches session titles, saved messages, model answers,
commands and Kora's reply titles and text. It does not search session IDs, unsent
messages, permission decisions or diagnostic records.

Type part of a word or a phrase. For example, `seattl` and `Att` both find
`Seattle`. Kora ignores capital letters but matches spaces and punctuation as
typed. There are no wildcards. Enter 1 to 32 words, no more than 256
characters or 512 UTF-8 bytes, with no word longer than 64 characters. Invalid
text keeps a red border and an explanation until you fix or clear it.

Each conversation appears once, even when both its title and content match.
Select a matching conversation. Kora checks the original saved source.
If only the title matches, the conversation opens normally. For content matches, Kora shows
**Match 1 of N**, and highlights and focuses the first occurrence. Use
**Next match** and **Previous match**, or F3 and Shift+F3, to move through every
occurrence in that conversation. The first and last matches disable the
corresponding direction. A matching question or answer shows its complete original
text, rather than treating formatted Markdown positions as original offsets.
Commands and replies can match even when the conversation has no messages.

Typing does not switch or open a conversation. Selecting another conversation
keeps each conversation's unsent message separate. Choose **Clear search** (×)
inside the field to clear it and keep typing. You can also delete the search text,
press Escape in the field or close search to stop searching and clear the results.
This restores your previous filter without changing the selected conversation.
Closing Sessions or losing
private access clears the search too.

If a saved source changes or disappears, Kora clears stale matches and explains
how to search again; it never opens a replacement message. If a read fails, that
is shown as a failed search, not "no matches". Search does not send or speak
text, resume work, approve questions, change history or renew retention. Query
text and matches are not saved, logged or added to model context.

## Search retained assistant answers

Select the exact retained Active or Done session. In the existing conversation role selector choose **ASSISTANT**, enter lexical words unchanged and choose **Search this conversation**. **All** still searches only USER/HOST fields; **ASSISTANT** searches only complete saved answer bodies, never provider/provenance metadata or an absent answer's USER/HOST text.

Use **More matches** for the original bounded snapshot. Each row displays the complete inert saved answer separately from USER and HOST; its existing **Details** action opens the complete record with the ASSISTANT answer shown separately. It does not run, speak or reuse the answer.

In Sessions and Chat window, **Enter** in the query starts the existing search.
**Tab** enters the matches, arrow keys select a row, and **Tab** continues through
that row's controls to **Details**.
Activate it with **Space** to read that exact kept record. The answer's accessible
name includes its complete displayed text both in the match and in Details,
separately from USER/HOST. **Escape** closes Details without changing the selected
conversation or either conversation's unsent input.

**Stop search** cancels an in-flight search; **Clear search** clears query, role, results and continuation. Query/role edits and Next retire match Details; source/privacy loss and close discard late results. Unsent input remains independent. Passive Done search never resumes work or renews retention, and search creates no new persisted content/index or model/provider call.

The existing lexical query and complete-page byte bounds apply unchanged. Submitted-date and typed task-state predicates still AND-compose with the selected field role. [Typed/current-name activated voice](commands-window-tasks.md#search-retained-assistant-answers-explicitly) selects the same ASSISTANT role through the exact addressed host route, without implicit session navigation.

## Exact-session conversation and composer

Open **Sessions**, select the exact session and use **Exact-session conversation and composer**. Its title shows the readable conversation name (or **New session**) once the conversation has content, and is hidden while it is empty. Sessions and compact share this title; internal generations, revisions and private-control epochs are not ordinary session chrome.

Read/Next show bounded chronological **USER** messages and separate **HOST** statuses; no model answer is invented. Done history stays readable, but new work requires explicit Resume. Exact authority checks and target/effect disclosures for consequential reviews remain unchanged.

Typing writes nothing. Switching topics preserves a separate unsent message per exact session, shared by Workbench and Chat window. Closing the last conversation window or exiting Kora saves it, and opening the conversation later brings it back. No Save/Reload/Clear or draft management exists.

### Choose this session's model

Model lists load in the background and refresh every 15 minutes while private
access and model settings allow it. Opening a chat or model menu does not fetch
models or wait for refresh. Initial loading shows **Loading models**; a later
check keeps existing rows and the current choice visible. A chat starts with
the choices saved under **Settings > Models > For new chats** and keeps them
when Settings changes. If no model was selected, choose one in the chat.
Kora never picks a replacement for a missing or unavailable model.

The model chip beside the permission chip shows **Service · Model · Effort** for the next message, **Choose a model** if you haven't selected one, or **Model unavailable** when the choice can't be used. Open it to search available models across providers, including unpinned models. Each provider shows its **Starting model** for this chat. Rows show cost multipliers, provider notices and **Current** for your selection. A provider that can't list models says why, for example that you need to sign in.

Choosing a model saves it for this chat, not just the next message. A model keeps the chat's effort and context size when it offers the same options, and otherwise uses its only option or the provider's default, such as **Provider default (Medium)**. If it needs your choice, select **Effort level** and **Context size**, then **Apply**. The **›** button opens the same view for any model.

If the chip shows **Choose a model again**, an earlier model change in this chat (from an older version of Kora) didn't finish, so Kora can't tell which choice was saved. The chip description still shows the saved choice, but Kora won't use it, and messages aren't sent until you choose a model. Open the picker and choose a specific model; **Starting model** isn't available for this. You can choose an online model even if the chat uses on-device models only. As with any online pick, that service can then receive the chat's earlier messages. Kora never reuses an earlier setting for this. Other chats aren't affected and don't ask again. **Model change held** is different: it means a recent change couldn't be confirmed, and the picker can't change it.

To refresh a model list now, open **Settings > Models** and choose the refresh action from the service's cog menu, for example **Refresh Ollama models**. This doesn't change the chat's model.

Keyboard focus starts in the search box. Search filters by name, keeps the list where it is while you type, and says so when no model matches. Opening or searching the picker doesn't check your account or sign you in.

- **Check availability** checks only that service's model list using any saved sign-in. It doesn't change your model or send a message.
- **Sign in with GitHub** opens **Settings > Models > GitHub Copilot**. Choose **Sign in with GitHub** there to start [GitHub's device sign-in](copilot-requests.md#sign-in-with-github).
- **Sign in to Claude** opens the [private Claude API key form](claude-requests.md#sign-in-to-claude). Enter the key there, never in chat.
- **Sign in again** appears when Kora can no longer use the saved sign-in. For GitHub Copilot, this also opens Settings. A failed model check alone doesn't mean your sign-in expired.

Use the pin button on a model to keep it under **Pinned** at the top of its service; the remaining models are under **Other models**, which you can expand or collapse (it stays open while you search). Pins are saved on this computer only, are shared with **Settings > Models** and the `Pin`/`Unpin` phrases, and never change which model a session uses. A pinned model that a service no longer offers stays under **Pinned** as **Unavailable**, can't be chosen, and can be unpinned. If the saved pins can't be read, the picker says so and offers **Reset pinned models**; nothing else changes.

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

The change is recorded in the audit log, applies to the next message, and never changes app defaults. A running answer keeps the model it started with. If this session's model is unavailable, **Send** keeps your message and shows why instead of sending it; `/` commands still work.

### Continue another conversation while answering an original question

Use ordinary **Submit** with an admitted local or Claude model and `ask_user`
enabled; there is no separate clarification submit button. Ollama can also ask a
bounded multi-field form; Claude forms remain unavailable.
When the original
dispatched task asks its question, its retained request leaves the input box and
you may select another conversation and write independent unsent text.

Use the still-open original question window to **Review details**, edit or,
for single-question shapes, **Save draft**, and separately **Submit** or **Cancel question**.
Form edits, including spoken field entry, remain volatile until complete explicit
submission. Selecting another
conversation changes neither the question's target nor its original expiry.
Submitting an answer does not submit the active conversation's composer or grant
approval.

Select the original conversation in the session list to inspect
its genuine retained ASSISTANT answer or truthful HOST outcome. The other
conversation's input and any newer original-conversation input remain unchanged.
Privacy, source loss, expiry and exact-task cancellation still retire the original
wait; no closed or terminal question is recreated.

If work refresh observes a changed lifecycle or generation, all conversation
views retain the unsent text but disable stale composer and Send controls.
An Active observation alone does not restore eligibility. Select that exact session
again, or choose **Reload messages** when offered, to recover its
current source; other topics' unsent text
remains independent. Submission uncertainty still requires exact receipt
inspection and is not cleared by reading.

**Discard unsent message...** requires confirmation and affects only that session's input. Closing the last conversation window saves every topic's unsent text without asking; it asks to discard only text it couldn't save. Privacy/ownership/session retirement revokes affected private text without saving.

Deliberate Kora **Exit** and **Restart** save conversation input the same way. Definition editors have their own review. **Exit** doesn't ask about submitted requests: it withdraws waiting requests and stops running requests in **every conversation**, waits for their resources to stop, then closes. If stopping them fails or stalls, Kora keeps trying and shows "Closing: waiting for current requests to stop."; 10 seconds after it first tries to stop them, it closes anyway, and shutdown still stops those requests before Kora's process ends. A request that has already started stopping is always waited for. A request whose outcome couldn't be confirmed stays uncertain in its session and is shown as interrupted or unknown when Kora next starts; an earlier unconfirmed request never keeps Kora open. **Restart** keeps its affected-work review: **Cancel** leaves submitted requests unchanged and releases that review's dispatch hold, and a fresh **Confirm** using the original input channel stops the same requests before restarting. For Restart, uncertain release, failed audit/readback or changed input/private source prevents the restart and shows a recovery message. Stopped requests are never replayed and retained history/grants are not deleted. While your conversations are hidden, **Exit** closes only when no requests are waiting or running. Otherwise Kora stays open and leaves those requests unchanged. Show your conversations, then choose **Exit** or **Restart** again.

Mandatory privacy/ownership/session-lock retirement and application/OS-required shutdown do not wait to save or review. Text typed since the last save can be lost then, or on forced termination.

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

For a tool-free local stream, select **Local only** in Settings and disable the conversation tools through **Manage MCP servers**, including the built-in Kora server. Then use the same **Submit**; it no longer has a separate local-answer button. Tool-enabled turns remain buffered, and no unavailable provider is enabled.

**Clear waiting requests...** reviews every current never-dispatched request in this one Active conversation. Inspect the complete body-free identities, positions, count, expiry and impact, then independently choose **Clear waiting requests** or **Cancel pending-only review**. Review/cancel has no execution effects; separate confirmation retains original USER/task/audit history while running work continues.

New arrivals, dispatch or changed source/authority require fresh review. Results enumerate actual per-entry known/unconfirmed outcomes and remaining host-lane work; an unknown receipt is not a durable all-clear or rollback. Existing dispatch holds remain independent. [Exact typed/activated review](commands-records-and-devices.md#clear-one-ordinary-conversations-pending-work) uses the same cancellation owner; the displayed native confirmation can preserve the original voice source without a new capture.

### When a message has no reply

- **Not sent** means Kora couldn't submit the message to the model. If GitHub Copilot couldn't start, check it in **Settings > Models** or choose another model. Your original message stays in the chat.
- If Kora is still working, wait for the reply or choose **Stop**. A waiting message hasn't started yet.
- If the result is uncertain, don't send the message again. Choose **Check work** to look for running and waiting requests. Choose **Reload messages** if shown to see saved replies. Finding no running work doesn't prove that the model never received the message.
- When sending is held, check the waiting messages before choosing **Resume after a problem**. They may start when you resume. This doesn't repeat the failed request. If Kora can't confirm the send, the composer stays blocked to prevent a duplicate.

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

In Chat, **More session actions > How to reply to this message...** shows draft size while you review the reply mode. In the separate Compact window, size feedback appears beside the draft. It shows actual UTF-8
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
The host control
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

**Activity** shows notices for the conversation. Use **Open question** or **Read answer** on the relevant notice. **Dismiss notice** and **Remind me in 15 minutes** affect that notice only, not the underlying work.

**Mute routine notices until Kora closes** affects Work and Maintenance notice deliveries/rows only, not failures, required questions, work status or recovery. It does not dispatch, change deadlines or create consent. Clear permits future notices, never backlog replay.

With the intended conversation selected, [typed or spoken notice commands](conversation-notices.md#exact-typed-and-spoken-notice-choices) can display the selected result, review quiet mode or review spoken notices for the current voice session. Voice reads back the session and effect before **confirm notice choice** on the same channel. No notice or answer body is spoken.

Selected work retains exact task and queue records, explicit unavailable/Unknown states, captured deadlines and omission markers.
In **Activity**, choose **Check work** to see requests. Use **Refresh requests** to update the list and select a request. **Check selected request** shows its status. Use **Cancel selected request** or **Remove from queue** only for the item you intend to stop or remove.
Existing queued records are not dropped or automatically replayed.

Diagnostic-only enqueue, capacity, prerequisite, reorder, expired replacement and dispatch product controls are retired.
Direct version, capability, readiness and runtime observations remain separate useful queries.
This retirement does not qualify a general worker/provider scheduler or change actual task lifecycle/cancellation authority.
