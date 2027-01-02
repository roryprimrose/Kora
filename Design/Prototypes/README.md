# Kora UI prototypes

Open the HTML files locally in a browser at **100% zoom**. Keep each file
beside its styles and local scripts. Start with the [workbench](workbench.html#chat),
[conversations](conversations.html#chat), [prompt controls](composer.html),
[Chat tools](chat-tools.html), [automations](automations.html),
[components](documents.html) or [ambient interface](ambient-ui.html).
The examples use sample content.
They show design intent, not which features are available in the app.

Use the links above the [workbench](workbench.html#chat) to open a study, even when the window is too narrow for the sidebar. Choose **Workbench** in the study header to return, or use browser Back to retrace a link. Links switch between sample conversations and files; they don’t transfer your draft to another study.

The workspace shield opens [Permissions for all chats](workbench.html#permissions). Choose **Review all** in the composer to change review mode or open [Permissions for this chat](workbench.html?permissions=chat#chat). For a missing model, try the [model picker](composer.html#ollama-models); model installation and sign-in aren’t shown.

## Title bar

Compare [Chat with a document](workbench.html#decision), [compact Chat](workbench.html#compact-decision), [a busy conversation](conversations.html#compact-work) and [Settings](workbench.html#settings). After any panel button, the order is **Collapse to Chat** or **Open the workbench**, **Minimize**, **Maximize** or **Restore**, then **Close**. In compact mode Maximize stays visible but disabled.

Try Maximize to preview the Restore icon, then select it again. This changes the caption, not the browser window. Minimize and Close illustrate window controls; [component Close](documents.html#source) still checks edits before leaving, and the [ambient response](ambient-ui.html) keeps its simulated cancel or dismiss action. The presence itself has no title bar.

Compare [Automations](automations.html#list), [the menu comparison](component-menu.html#comparison), [attachment details](workbench.html?tab=attachments#chat), [the older compact example](chat-tools.html#compatibility) and [prompt widths](composer.html#working). The prompt arrows switch widths in place. Links to another study open its sample chat, not the current draft.

The [panel proposal](../UI_Workspace_And_Windows.md#document-panel-and-file-browser-visibility) differs from [current Details](../Decision_Register.md#one-document-panel-for-session-details-and-customizations---2026-12-31). Try the count in Chat, the folder beside the tabs and the panel button in [a component](documents.html#writing) or [a saved script](workbench.html#permissions-script).

A [script review modal](workbench.html?permissions=script#chat) blocks the caption and hides its panel button.

## Workbench

Use the tabs above the window to switch examples. The theme control switches
between dark and light. Search text, results and filter values are examples,
not live queries.

The [workbench rail](workbench.html#sources) starts with **Chat**, **Automations**, **Customizations** and **Permissions**. At the bottom, look for **Audit**, **Logs**, a small gap, **Settings**, then **Help**. Compare [Conversations](conversations.html#queue), [Automations](automations.html#list), [Components](documents.html#instructions) and the [menu study](component-menu.html#comparison).

Compare the [Audit waveform](workbench.html#audit) and [Logs bulleted list](workbench.html#logs) with the [chat tabs](workbench.html?tab=audit#chat). Choose **+** beside Audit, then **Logs**. Look for the same icons in the menu, tabs and rail.

In this [design](../UI_Workspace_And_Windows.md#workbench-navigation-and-review-return), reviews reopen where they started, not from a separate rail button. Opening or returning is not approval.

- [Chat](workbench.html#chat): choose **Needs attention** or **2 waiting**, then [Reading list](workbench.html#reading-list) → **Review file access**. Try the [compact conversation](workbench.html#compact-reading-list) too. No file opens.
- [Automations](automations.html#blocked): choose [Review model change](automations.html#repair) for **Morning planning**, cancel and reopen it. The model stays unchanged and the missed run does not start.

| Open | What to inspect |
| --- | --- |
| [Chat and conversations](workbench.html#chat) | Select a named result under its answer or use the title-bar panel icon to browse the conversation's files. |
| [Attachments](workbench.html?tab=attachments#chat) · [Compact](workbench.html?tab=attachments#later) | Preview the sent notes, a generated script or a web page in **In this chat**. Choose **Open in own tab** to compare items. Close **Attachments** with × and reopen it with **+** or **… → Open panel**. The count stays at six. |
| [Tabs beside files](workbench.html?tab=audit#decision) · [No files](workbench.html?sample=review#later) | Choose **+** beside the document tabs or **… → Open panel** in Chat. Choose an open type again to return to it. The number in the caption still counts files and pages only. |
| [Activity](workbench.html?tab=activity#chat) · [Permissions](workbench.html?tab=permissions#later) · [Audit](workbench.html?tab=audit#decision) · [Logs](workbench.html?tab=logs#chat) | Read sample records, filter them and switch chats. Try **Audit for this message** and **View logs for this operation**, then go back. In compact Chat, **Back to conversation** or Escape dismisses the overlay without expanding. |
| [Activity filters](workbench.html?sample=review&tab=activity&filters=activity#later) · [Audit filters](workbench.html?tab=audit&filters=audit#decision) · [Logs filters](workbench.html?tab=logs&filters=logs#later) | Use the filter icon in search. Choose **When** and a type, result or minimum level. Press Escape, then **Read**. Reset keeps the words; clearing search keeps the filters. |
| [Close a file](workbench.html#decision) · [Component](documents.html#format) · [Saved script](workbench.html#permissions-script) | The active tab shows **×**. Hover or keyboard-focus another tab to reveal its **×** without moving the label. Close it, then the last tab. Reopen from the message, tree or list. Closing doesn’t delete files. With unsaved edits, choose **Keep editing** to stay. |
| [Find in this chat](workbench.html#chat) | Choose the magnifier beside **…** in **Project notes**. Find floats at the top right of the response panel. Use the arrows to move between the two highlighted occurrences of **sidebar**. Close with **×**. Try [Chat with a document](workbench.html#decision) or switch to **Release checklist** for **release**. These are preset message matches, not a live search engine. |
| [Session actions](conversations.html#menu) · [Try in Chat](workbench.html#chat) | Choose **…** beside Find, then **Customize this chat…**. Compare **Project notes** (nothing saved, choices available) with **Release checklist** (active instruction and a saved memory). |
| [Nothing can be changed](conversations.html#done-menu) | The same menu entry stays visible but disabled. Its explanation points to **Restore session**. Restore, then open **…** again to compare. |
| [Collapse to Chat](workbench.html#decision) | Choose the inward arrows between the document count and Minimize. The outward arrows return to the workbench with the same document, browser choice and draft. |
| [Help](workbench.html#help) · [Search](workbench.html?help=microphone#help) · [Ask about Kora](workbench.html#ask-kora) | [Read the guide or ask a question](#help-and-how-to-questions). Both use the same sample topics. |
| [Knowledge sources](workbench.html#sources) | Compare built-in **Kora Help** with your folders. Switch a source off to compare enabled and ready totals. An updating or missing folder can’t be searched. Adding and refreshing folders are illustrations only. |
| [Automatic search](workbench.html#knowledge-question) · [Cited answer](workbench.html#knowledge-answer) | Send the sample code review question without selecting anything. Open **Approvals** or **Ownership** to inspect the highlighted handbook passage, then **Back to answer**. This is a [design target](../UI_Workspace_And_Windows.md#knowledge-in-ordinary-chat), not the [current workflow](../../docs/knowledge-sources.md). |
| [Limit knowledge search](workbench.html#knowledge-scope) | Pick **Engineering handbook**. Before sending, open **Customizations**, turn it off, turn **Personal reference** on and choose **Try a question in Chat**. Sending stays blocked until you restore the source or explicitly remove the limit. Switches are sample state, not saved preferences. |
| [Component lists](documents.html#instructions) | Select the title to switch types in one column. Select the **My writing preferences** row to edit it directly. The [Chat example](chat-tools.html#instructions) links to the same item. The highlighted panel icon in the title bar returns to the list. |
| [A listed tool is disabled](#a-listed-tool-is-disabled) | Compare **Weekly update** in the list, editor and two Chat requests. Review one tool without losing your place. |
| [Create and edit a component](#create-and-edit-a-component) | Try **+** beside **Kora** or **User**, then edit the starter, add companion files, undo a deletion or save all changes in one click. |
| [User folders](documents.html#locations) · [Empty example](documents.html#empty) | Choose **Folders** beside **User**, even when collapsed. Change or remove a sample path, then use **Done** or Escape. For [MCP servers](documents.html#servers) use **Files** instead. |
| [All settings](workbench.html#settings) · [Speech & audio](workbench.html?settings=speech-audio#settings) · [Responses → Captions](workbench.html?settings=responses.captions#settings) | [Proposed layout](../UI_Workspace_And_Windows.md#settings-controls) with samples from three pages. Expand with the arrow. Select a page or group. When narrow, use **Browse settings**. |
| [Search for speech](workbench.html?settings-search=speech#settings) · [Output](workbench.html?settings=speech-audio.output#settings) | Compare paths across pages. Select **Output** to narrow the results. Clear the field with **×** or Escape to stay in that group. Try a slider, then **Reset example** in its cog menu. Only sample values change. |
| [Appearance settings](workbench.html?settings=appearance#settings) | Try [Application theme](workbench.html?appearance=theme#settings) with the arrow keys. **System** follows the browser’s colour preference. Move [App text size](workbench.html?appearance=size#settings) from 75% to 200% to preview setting names and descriptions. |
| [Always show on](workbench.html?appearance=always#settings) · [Hide after](workbench.html?appearance=timeout#settings) | Turn **Always show** off to adjust the idle timeout from 1 to 60 seconds. Turn it on and back off to check that the value stays. Nothing changes outside the example. |
| [Permissions](workbench.html#permissions) · [Blocked](workbench.html#permissions-blocked) | Compare saved resource decisions with [component switches](#saved-permissions). |
| [Logs](workbench.html#logs) · [Open filters](workbench.html?filters=logs#logs) | **Warning** includes errors and critical events. Remove the time chip, then **Reset filters**. The search keeps “microphone”. Clear it to see other sample messages. |
| [Audit](workbench.html#audit) · [Open filters](workbench.html?filters=audit#audit) | Choose **Denied** to see that result alone. **Application** matches no sample receipts. Try **Session** → **Release checklist**, or **Custom** for a local date range. |

The [filter proposal](../UI_Workspace_And_Windows.md#optional-structured-filters) uses local examples only. Try **Session**, search for “travel”, choose **Load more sessions**, then select **Travel plans** and **Any time**. Logs and Audit keep separate searches until reload. At narrow widths, open the magnifier first.

## Context menus and the system tray

Right-click a document tab or focus it and press Shift+F10 or the Menu key. On touch, select the tab before tapping **×**. Only rows and messages offer **…** here. Use arrows and Enter, or Esc to return. Compare the [design rules](../UI_Workspace_And_Windows.md#context-menus-and-the-system-tray) with the [current native tray](../../src/Kora/SystemTrayController.cs). Reviews don’t send, copy, delete or grant access.

- [Chat tabs](workbench.html?tab=audit#decision): right-click **Search options** while Audit is active. Close tabs to either side, or show the file in the tree. Close the last tab to return to Chat.
- [Component files](documents.html#source): edit **SKILL.md**, then try **Close all tabs → Keep editing**. Compare the two **format.ts** tree menus. Rename stages a replacement in the draft. [Built-in files](documents.html#builtin-lock) are read-only.
- [Attachments](workbench.html?tab=attachments#chat) · [Compact](workbench.html?tab=attachments#later): compare **Meeting notes.txt** with a generated file. Try **Go to message**. Only the saved copy has question and removal reviews. Compare [Agenda.md](chat-tools.html#catalogue).
- [Conversation row](conversations.html#actions) · [Done](conversations.html#done) · [Chat messages](workbench.html#chat) · [Answer actions](chat-tools.html#reply): compare the row with the header menu. Open **Audit for this message** from the last Project notes answer.
- [Chat Audit](workbench.html?tab=audit#chat) · [Chat Logs](workbench.html?tab=logs#chat): choose **Read**, then open a record menu. Compare [workspace Audit](workbench.html#audit) and [Logs](workbench.html#logs). Review the copy or inspect a linked operation without changing the search.
- [Tray unavailable](tray.html#unavailable) · [Permission needed](tray.html#consent) · [Listening](tray.html#listening) · [Stopping](tray.html#stopping) · [Disabled](tray.html#disabled): compare **Disable listening**, open **Help** with the right arrow and return with the left. Commands illustrate outcomes only. Use the example picker to change state.

## Help and how-to questions

[Design proposal](../UI_Workspace_And_Windows.md#help-and-how-to-questions), not new app behavior. This study uses a few shortened [guide topics](../../docs/readme.md). Only the sample question has a Help answer. Speech is illustrated, not captured. No model, network, folder, saved preference or real chat is involved.

| Open | What to try |
| --- | --- |
| [Help](workbench.html#help) · [Use a microphone](workbench.html?help=voice#help) | Collapse a group, choose a topic and follow a section link such as **Try push-to-talk**. Follow another link, then use **Back** in the reader. In a narrow window use **Browse help** and the title-bar magnifier. |
| [Matching pages](workbench.html?help=microphone#help) · [No matches](workbench.html?help=empty#help) | Try `microphone missing`. Press Down, then Enter or Space. **×** or Escape in the field clears the filter without losing your place. Change the search after opening a result, then choose **Back** to recover the earlier search and reading position. |
| [Help in a task](workbench.html?help=review#chat) | In **Review all**, choose **How review levels work**. Follow **Check what goes online** and go back. **Return to permissions**, **×** or Escape restores the menu without changing the level or the message. Try editing the draft first in [Chat](workbench.html#chat). |
| [Source groups](workbench.html#sources) | Turn off **Kora Help**. Collapse **Built-in** and **My sources** separately with a click, Enter or Space. Both counts stay visible. Reopen **Built-in**: the switch stays off and **Read the guide** still works. |
| [Built-in source](workbench.html#sources) · [Ask about Kora](workbench.html#ask-kora) · [Cited answer](workbench.html#kora-answer) | Choose **Send** without picking a source. Type a follow-up draft, open **Kora Help · Rename a conversation** and return to the answer. Compare the [guide passage](workbench.html?help=rename#help) with [today’s instructions](../../docs/sessions-window.md) rather than the [proposed inline editor](conversations.html#rename). |
| [Help off](workbench.html?enabled=handbook,architecture#kora-answer) · [Manual reading](workbench.html?enabled=handbook,architecture#sources) | Try **Read the guide** with the switch off. To use Help for answers, turn it back on and choose **Ask about Kora**. A different question has no sample answer. |
| [Limited search](workbench.html#ask-kora) | Choose **+ → Engineering handbook** and send. No Help citation appears. Instead pick **Kora Help**, turn it off in **Customizations** and return via **Ask about Kora**. Remove the limit or turn Help on before sending. No other source substitutes for it. |

## Saved permissions

**[Offline proposal](../UI_Workspace_And_Windows.md#saved-resource-permissions), not a change to Kora.** Use sample addresses only. No website is contacted. Changes stay in the open example; reload to reset. Nothing runs, and no real grant is added, removed or widened.

| Open | What to try |
| --- | --- |
| [All chats on this device](workbench.html#permissions) · [Blocked](workbench.html#permissions-blocked) | Only persistent decisions appear here. Search for `Atlas` in the title bar. On narrow screens use the magnifier. Use the arrow keys to switch between **All**, **Allowed** and **Blocked**, then **Clear filters**. Website, file and program rules are for direct model requests. |
| [Edit a permission](workbench.html?edit=website#permissions) | Use the pencil beside a saved rule. Try **Only this path**, then **Save changes**. With the **Allowed** filter active, choose **Block** and save. The row leaves the results, not the saved list. Cancel or Escape discards the edit. Chat-only entries have no pencil. |
| [This chat](workbench.html?permissions=chat#chat) · [Compact](workbench.html?permissions=chat#later) | Change review mode, remove both temporary permissions, then close. Switch from **Project notes** to **Release checklist** and use its review chip. Return to the first chat to check its mode, empty list and draft. **Permissions for all chats** opens the separate device view. |
| [Design workshop](conversations.html?permissions=chat#chat) | Close the overlay. Choose **…** then **Mark done** and restore the chat. Its temporary permissions have ended. Closing the window alone does not end them. The independent offline studies reset on reload. |
| [Website path](workbench.html#permissions-path) | Check `https://docs.example.org/atlas/start?view=short` (green), then `https://docs.example.org/atlass/stuff` (red). Read the result beside the field. The border describes the match, not the decision. Clear it for blue. Focus thickens the same border. |
| [Specific file](workbench.html#permissions-file) | Check `https://reports.example.org/weekly.pdf?view=short`, then append `/more` **before** the query. Only the first matches. |
| [Add a website](workbench.html#permissions-website) | Choose **+** beside **Websites**. Enter `https://example.org/v1.2`. Expand **See examples** to compare `/guides`, `/guide.pdf` and `/v1.2` without changing your entry. Narrow the rule to just that path, check the preview, then add or cancel. |
| [Add a file or folder](workbench.html#permissions-files) | Type or paste a full local path such as `D:\Projects\Review notes.txt`, or use **Browse…**. Switch tabs to compare locations. Click or use the arrow keys to choose **Read**, **Write** or **Delete**, then **Allow** or **Block**. The checkmarks and preview change immediately. Only **Add rule** saves the example. |
| [Program with arguments](workbench.html#permissions-program) | Choose **+** beside **Programs**. Enter `D:\My tools\Chart.exe` or use **Browse…**. Compare **Executable files** and **All files (\*.\*)**. Put `--title` and `Quarterly summary` on separate rows. The saved heading reads `"D:\My tools\Chart.exe" --title "Quarterly summary"`. Edit to see the original values. |
| [Generated script](workbench.html#permissions-script) | Select **Count notes** or press Enter to inspect the entire read-only source. Press End in the document. Return to the filtered list with the highlighted panel button. The pencil edits the display name and decision only. Compare Cancel with **Remove…**. **Restore sample** resets the example, not real access. |
| [Review a report script](workbench.html?permissions=script#chat) · [Component script](documents.html#builtin-restart) | Compare **Only this chat** and **Always allow**. The approved code can read Reports without another file prompt. Neither choice adds a folder rule for the model. Inspect the built-in skill’s source; a restart still needs confirmation. |
| [Built-in tools](documents.html#mcp-builtin-kora) · [Skills](documents.html#skills) · [External server](documents.html#mcp-engineering) | Change a single switch. Turning on a component allows that item, not every resource or disclosure. Compare a disabled server with an [expired account](documents.html#mcp-team-tools). |

## Group 1 · Chat and conversations

Open the [conversation study](conversations.html#chat). The state links
above the window belong to the study, not to Kora. The same conversation
appears throughout. The messages, deadlines, decisions and controls are
illustrations; no request is submitted and no data is changed.

| Task | Linked examples | Check |
| --- | --- | --- |
| Send a typed message | [Workbench Chat](conversations.html#chat) · [Sent](conversations.html#sent) · [Compact Chat](conversations.html#compact) · [Compact sent](conversations.html#compact-sent) | Choose the send arrow. The message appears directly in the conversation, without a wording review. |
| Switch active chats | [Compact Chat](conversations.html#compact) · [Compact questions](conversations.html#compact-questions) · [Open document](workbench.html#compact-decision) · [Spoken offer](workbench.html#offer) | The title counts **other** chats needing an answer or permission. In Compact Chat, choose **Project notes** (2 becomes 1), edit its draft, then return to **Design workshop**. |
| Send during an answer | [Steer by default](conversations.html#steer) · [Queue fallback](conversations.html#work) | The up arrow stays the same size. Hover for the current action or open the chevron to see the checked default and choose another action for this message. Steering is a design example, not a live model capability. |
| Compare the outcomes | [Guidance added](conversations.html#steered) · [Message queued](conversations.html#queued) · [Stopping to send next](conversations.html#stop-send) | Only Stop and send interrupts the current answer. |
| Follow queued messages | [Paused](conversations.html#queue) · [Compact](conversations.html#compact-queue) · [Resumed](conversations.html#resumed) · [One queued in compact Chat](conversations.html#compact-queued) | Read the grey **Queued** bubbles after the running answer. Choose **Resume sending**. Order and draft stay intact. A waiting message has no sent time, expiry or document tab. |
| Queue another message | [Three waiting](conversations.html#paused-next) · [After resuming](conversations.html#queued-next) | In the paused example, choose **Queue message**. The new message waits behind both earlier messages. Sending stays paused until you resume it. |
| Check a hold | [Needs permission](chat-tools.html#blocked) · [Compact](chat-tools.html#compact-blocked) | Open **Review access to Agenda.md** under the first message. The second waits behind it. **Work and notices** returns to the overview. |
| Correct speech | [Spoken](conversations.html#spoken) · [Edit](conversations.html#correct) · [Resent](conversations.html#resent) | Resend replaces the entry and drops subsequent replies from the active chat. Compare the unchanged queue and unsent text in all three states. |
| Start or find a conversation | [Sessions](conversations.html#sessions) · [New](conversations.html#new) · [Matching content](conversations.html#search) · [No matches](conversations.html#no-results) | In a narrow window, **Sessions** shows the list. Choose **Design workshop** to return to Chat. |
| Rename a session | [Row menu](conversations.html#actions) · [Inline edit](conversations.html#rename) · [Applied](conversations.html#renamed) · [Spoken result](conversations.html#voice-rename) | The title becomes a field in the same row. The links below the window simulate Enter, Esc and a matched voice command. |
| Manage a session | [Done and restore](conversations.html#done) | Reading a Done conversation does not resume it. Automatic retention belongs in Settings, not Chat. |
| Retry an answer | [Chat retry](conversations.html#retry) · [Compact retry](conversations.html#compact-retry) | Choose Retry once. Progress appears in place without a confirmation. The unsent message stays in the composer. |
| Finish or delete | [Idle menu](conversations.html#menu) · [Running](conversations.html#work-menu) · [Two queued](conversations.html#queue-menu) · [Delete conversation](conversations.html#delete) | **Mark done** shows what it would stop or cancel. **Stop and delete** leads to a separate review example. [Discard text](conversations.html#discard) is a standalone recovery example, not a routine session action. |
| Follow a request | [Working](conversations.html#work) · [Question](conversations.html#question) · [Another chat needs attention](conversations.html#attention) · [Failed](conversations.html#failure) | Compare the progress ring for running work with steady answer and permission indicators. The count includes conversations needing attention, not background work. |
| Inspect or stop work | [Activity](workbench.html?tab=activity#chat) · [Notices](chat-tools.html#notices) · [Paused queue](conversations.html#queue) · [Stop all](conversations.html#stop) | Queued messages do not expire. Pausing does not stop running work. The stop review explicitly spans conversations. |

The [compact title menu](workbench.html#later) switches sample chats without expanding. Escape or a click outside closes it. Each chat keeps its own text while the study is open. Waiting and working states are examples, not live requests. Switching does not answer questions or give permission. See [title menus](../UI_Workspace_And_Windows.md#title-menus).

The [workbench session tabs](../UI_Workspace_And_Windows.md#session-tabs-in-the-document-panel) stay with the named chat. Type a draft, select **… → Open panel → Audit**, then **Read audit**. Search for `microphone`, switch to **Release checklist** and read its audit. Return to **Project notes** to check its filter and draft. Closing a tab doesn’t revoke a permission.

In the [conversation study](conversations.html#menu), **Open panel** links to named **Project notes** examples in the workbench. Use the [workbench](workbench.html#chat) to try opening tabs without leaving the active chat.

### Prompt controls and menus

Open the [prompt study](composer.html#compose). Use **Wide**, **Compact**
and **309 px** to compare the same state at three widths. **Light**
switches themes. The links,
service disclosures and effort/context controls are interactive. Search,
pins, permission changes, sending and model selection are visual examples.
The sample models and prices are not a live catalogue.

| Open | What to compare |
| --- | --- |
| [Composer](composer.html#compose) · [Hold to preview Markdown](composer.html#preview) | Hold the eye or focus it and hold Space. Release to return to the source. For a toggle, Tab from the eye to **Keep preview open**. Press Enter to open and again to return. The sample draft is fixed. |
| [Narrow prompt](composer.html#compose) · [Beside a document](workbench.html#decision) | Choose **309 px** in the prompt study or **Narrow preview** in the workbench. Compare the two aligned rows with the single footer in a wider chat. Open menus without moving Send. |
| [Growing message input](workbench.html#decision) | Edit the sample prompt in the workbench. Try wrapped text, Shift+Enter, pasting eight lines and deleting them again. The input grows to seven lines at normal height, then scrolls above a fixed footer. The sample never sends. See [prompt sizing](../UI_Workspace_And_Windows.md#prompt-size-and-layout). |
| [Permissions for this chat](composer.html#permissions) | The selected review mode and its alternatives sit above the permissions that expire with Design workshop. |
| [Models](composer.html#models) | Expand a service or **Other models**. Compare the current choice, starting model and pins. |
| [Ollama selected](composer.html#ollama) · [Local picker](composer.html#ollama-models) | Compare the monitor for **On this device** with the cloud for **Online**. The example model has no effort selector. Open the model chip to see the checked selection. |
| [Model options](composer.html#options) · [GPT-6.1 Sol](composer.html#sol-next) · [GPT-6 Astra](composer.html#astra) | Choose the larger context to see its cost before Apply. |
| [Paperclip](composer.html#attachments) · [Plus](composer.html#add) | Use the paperclip to attach a file or browse [Attachments](workbench.html?tab=attachments#chat). **+** offers **Add context…** and [**Limit knowledge search…**](workbench.html#knowledge-scope) separately. The limit applies to one message only. |
| [Add context](chat-tools.html#history) | Choose one source or all three, then **Review message**. Check the exact text and go back to change the selection. This separate on-device example doesn’t change the chat model. Nothing is sent. |
| [Slash](composer.html#slash) · [Filtered `/read`](composer.html#filtered) · [No matches](composer.html#empty) | Compare sample typing states in the same picker. The text after `/` acts as the filter; this study simulates keystrokes with links. |
| [Inspect a tool](composer.html#tools) · [Command inserted](composer.html#inserted) | From `/read`, choose **Check readiness** or **/reading-list**. Neither selection runs anything. |
| [Send options](composer.html#delivery) · [Working](composer.html#working) · [Unavailable](composer.html#unavailable) | Compare the split action, stopping the current answer and recovering an unavailable model. |

See the [design review and rationale](../UI_Workspace_And_Windows.md#prompt-controls-and-menus).

### Question cards

Choose **Question** in the conversation study, then switch between the examples above the window. The [question cards](../UI_Workspace_And_Windows.md#conversation-questions) simulate replies locally. Nothing is sent to Kora.

| Open | What to try |
| --- | --- |
| [Single choice](conversations.html#question) · [Compact](conversations.html#compact-question) | Click an answer or focus it with Tab and press Enter. The card shows what you answered immediately. Cancel leaves without answering. |
| [Text input](conversations.html#question-text) · [Compact](conversations.html#compact-question-text) | Choose **Submit answer** with the field empty, or enter several lines. Compare the confirmation with **Cancel**. |
| [Checkboxes](conversations.html#question-checks) · [Compact](conversations.html#compact-question-checks) | Choose **Submit answer** with nothing checked. Read the message, select one or more materials and submit again. |
| [Multiple questions](conversations.html#questions) | Choose a meeting format to advance. Try **Next** before and after choosing materials. Leave the last answer blank or enter a decision. Only **Submit answers** on the last page completes the set. |
| [Compact set](conversations.html#compact-questions) | Use **Back** to change an answer. Switch layouts with the caption arrows and check that the current question and all drafts stay in place. |

### Supporting Chat workflows

The [supporting Chat study](chat-tools.html#chat) shows answer actions and work in the conversation, one-use context in the composer and short reviews in a single dialog. Final actions are illustrative. Use the [model picker](composer.html#models) to switch models for the chat and switch back manually.

| Task | Linked examples |
| --- | --- |
| Work with files | [Attachments](workbench.html?tab=attachments#chat) · [Saved copy](workbench.html#sent-file) · [Ask about a file](chat-tools.html#ask) · [Review question](chat-tools.html#review-file) · [Across conversations](chat-tools.html#catalogue) · [Remove a copy](chat-tools.html#remove) |
| Filter and sort saved attachments | In [Across conversations](chat-tools.html#catalogue), switch between **All**, **Active** and **Done**. Under **More filters and sorting**, compare [Smallest first](chat-tools.html?order=smallest#catalogue) with **Largest first** and **Source order**. Only the two sample rows change. |
| Manage memories | [Conversation](chat-tools.html#memories) · [Windows account](chat-tools.html#account) · [Review copy](chat-tools.html#memory-review) · [Save copy](chat-tools.html#memory-save) · [Forget](chat-tools.html#forget) |
| Customize this chat | [Chat options](chat-tools.html#context) · [Instructions](chat-tools.html#instructions) · [Memories](chat-tools.html#memories) |
| Use an earlier answer | [Reply](chat-tools.html#reply) · [Review reply](chat-tools.html#review-reply) · [What Kora used](chat-tools.html#used) · [Export](chat-tools.html#export) |
| Choose a destination | [Conversation routing](chat-tools.html#route) is separate from model selection. |
| Manage work | [Notices](chat-tools.html#notices) · [Queue waiting for permission](chat-tools.html#blocked) · [Stop and delete one conversation](chat-tools.html#delete) |
| Recover or use another window | [Reopen after privacy loss](chat-tools.html#privacy) · [Compact compatibility window and unavailable dictation](chat-tools.html#compatibility) |

### Detailed answers and session files

Start with the [compact spoken offer](workbench.html#offer). The **Yes**
link simulates an accepted spoken reply; the study does not speak or listen.

| Open | What to try |
| --- | --- |
| [Short answer and offer](workbench.html#offer) | The CSV comes first, but **Yes** opens the first Markdown item, [Sidebar search decision](workbench.html#decision), exactly like its link. The unsent message stays in the composer. |
| [Not now / link only](workbench.html#later) | The offer is gone. The named link still opens the same document. |
| [Conversation history](workbench.html#chat) | Open the earlier **Decision log template** rather than the newer answer. |
| [In this chat](workbench.html#decision) | The panel icon counts six items. Expand or collapse the three groups. **Back to conversation** hides the panel without removing the links. |
| [Adaptive session navigation](workbench.html#decision) | At wide widths the session list stays on the left. Choose **Narrow preview** above the window, then **Project notes** to open the list over Chat or **2 waiting** for attention only. Close with × or click outside. The document stays put. |
| [Pane proportions](workbench.html#decision) | Compare the default split with **Wider document** and resize the window. Switch chats to compare independent layouts. The grips illustrate [draggable splitters](../UI_Workspace_And_Windows.md#resizing-workbench-panes); the study uses presets rather than live dragging. |
| [Per-chat layout](workbench.html#decision) | Hide the browser with the folder icon beside the tabs. Select **Switch to Release checklist** and open its single document. Show its browser, then switch between chats. Each keeps its panel and browser choices while the study is open. |
| [Sent files](workbench.html#sent-file) | Open the saved meeting notes from the prompt or the browser. |
| Generated | [Decision](workbench.html#decision) · [CSV comparison](workbench.html#comparison) · [Template](workbench.html#template) · [TypeScript](workbench.html#script). Opening source never runs it. |
| [Web pages](workbench.html#website) | The globe, title, host and address distinguish a simulated browser tab from a generated document. No website is contacted. |

These are simulated conversation artifacts, not files exported to disk.
The study simulates switching chats in memory. The [per-chat layout design](../UI_Workspace_And_Windows.md#document-panel-and-file-browser-visibility)
also restores both visibility choices after restarting Kora and reopening
the chat, subject to access checks. See [detailed answers and session files](../UI_Workspace_And_Windows.md#detailed-answers-and-session-files).

## MCP servers

[Open the server list](documents.html#servers) or start with [Engineering expanded](documents.html#mcp-engineering). These are offline proposals. Reload to reset. **Fail next confirmation** simulates rejection without changing the saved example. Nothing connects, opens a sign-in page, changes files or grants real permission.

| Try | What to inspect |
| --- | --- |
| [Engineering](documents.html#mcp-engineering) · [Same name in another file](documents.html#mcp-team-tools) | Compare the paths. Choose **Sign out**, then **Sign in** to change access on the first server. The expired account on the second offers **Sign in**. Turn off a server or file: saved permissions stay visible but blocked. |
| [Remove a signed-in server](documents.html#mcp-engineering) · [Unconfirmed sign-out](documents.html?signout=uncertain#mcp-engineering) | Choose **Remove server**. Cancel keeps the sign-in and entry. Confirm once to sign out first, then remove. Try **Fail next confirmation** to keep both. In the unconfirmed example, **Refresh** checks the account without resuming removal. |
| [Public access](documents.html#mcp-library) · [Sign-in required](documents.html#mcp-planning) | Compare no account with a simulated browser sign-in followed by a separate **List capabilities** review. For [built-in Kora](documents.html#mcp-builtin-kora), open **Tool metadata** in the read-only document panel. |
| [Permissions](documents.html#mcp-engineering) | Search for `get_build` or filter by kind. Cancel with Escape, then allow and revoke model use. The switch shows the saved permission. A skill limited to `search_issues` still cannot use `get_build`, even when enabled. Each action and disclosure keeps its own checks. |
| [User files](documents.html#servers) | Use **+** on a file or beside **User**. Choose an existing file or create one. Edit the sample address, review, then remove only that server. **Files** manages locations instead. Compare the unreadable file before and after **Refresh** with the [detected read-only file](documents.html#mcp-atlas). |
| [Add an HTTPS server](documents.html#mcp-add) · [Edit a local program](documents.html#mcp-edit-program) · [Local server](documents.html#mcp-program) | Switch **Connection type** between **HTTPS** and **Local program**. Add an argument or a variable. Both drafts survive switching, but only the selected one is proposed. Review the launch warning. Saving leaves the server off and never starts it. |

Local editing is a design proposal, not part of [current HTTPS editing](../Definition_Management.md#bounded-kora-owned-https-mcp-entry-editing). Use sample values only. The study checks form inputs, not installation, drive type, file identity or native credential screening. See the [local profile and separate approvals](../../docs/mcp-transport.md#reviewed-local-stdio-profile).

See [MCP design boundaries](../UI_Workspace_And_Windows.md#mcp-server-management) for differences from the current product.

### A listed tool is disabled

**Offline proposal.** Use the links above the window to switch examples without resetting them. Reload to reset. Only the two sample names in **Weekly update** are mapped, both to **Engineering** in Kora’s file. This is not a new [skill format](../Skill_Storage.md#reviewed-exact-read-only-mcp-skill) or a live permission change.

| Open | What to try |
| --- | --- |
| [Skills list](documents.html#weekly-list) | **1 tool disabled** belongs to the declaration, not the skill switch. Turn the skill off and back on. Only the enabled skill total changes. Open the row. |
| [Editor](documents.html#weekly) | Edit the text below `allowed-tools`. Choose **Review get_build** and press Escape. Your edits remain. Choose **List** and then **Keep editing**. Remove `mcp.get_build` from the list but mention it in the body: the editor warning clears, not the saved row. |
| [Chat · Check build](documents.html#weekly-chat) | Type a draft. Review `get_build`, check the server path and cancel. Review again and choose **Allow model use**. The draft stays, the build hasn’t been checked and no message is sent. Reopen **List** to see the warning clear. |
| [Chat · Notes only](documents.html#weekly-notes) | Even when `get_build` is disabled, the same skill can summarise the supplied notes. No permission prompt or substitute tool. Both Chat requests are fixed examples, not inferred from your draft. |
| [Two tools or blocked access](documents.html#mcp-engineering) | Revoke `search_issues` as well. Choose **List** above the window to see **2 tools disabled**, then open the skill to review either tool. Compare turning off the server or signing out instead. Neither revokes saved permissions. |

See [design guidance](../UI_Workspace_And_Windows.md#when-a-component-lists-a-disabled-tool) for scope, recovery and native limits.

## Shared document panel

The title menu opens a full-width grouped list for [Instructions](documents.html#instructions), [Skills](documents.html#skills), [Agents](documents.html#agents), [MCP servers](documents.html#servers), [Prompts](documents.html#prompts) or [Knowledge sources](workbench.html#sources). Switching a row on or off never opens it.

For documents, click a row’s name, description or path, or focus the row and press Enter. Editable items open ready to type; built-ins open read-only. The highlighted panel icon in the title bar returns to that type’s full list. The folder icon beside the tabs only toggles the file browser. **Show list** on narrow screens reveals the compact list without leaving the editor.

The tabs and right-hand file tree select the same document. Use the focus and file tree icons to change the layout. **Chat files** opens the [conversation example](workbench.html#decision).

| Open | What to inspect |
| --- | --- |
| [Built-in skills](documents.html#builtin-lock) · [Restart](documents.html#builtin-restart) · [Shut down](documents.html#builtin-shutdown) | Turn one off and inspect its five files, including the entry script and shared helper. The switches never run a script. |
| [Instruction](documents.html#builtin-secrets) · [Prompt](documents.html#builtin-rewrite) · [Kora MCP metadata](documents.html#builtin-kora) | Read-only source, Markdown preview where applicable and sample tool descriptions. The sensitive-data switch is a proposal; the [current rule](../../docs/customizations.md#browse-by-type-and-source) is not changed. |
| [Markdown source](documents.html#source) | Edit **SKILL.md**, then edit [scripts/shared/format.ts](documents.html#nested) in the same window. Leave **Release notes** with two **Changed** tabs. Try **Keep editing**, **Save all** or **Close without saving**. Saved examples last only until the page closes or reloads. |
| [Rendered Markdown](documents.html#preview) | Reading view with headings, lists, code and links. |
| [Split Markdown](documents.html#split) | Source and preview together. |
| [TypeScript](documents.html#format) · [Nested TypeScript](documents.html#nested) | Compare the two files named `format.ts` under `scripts` and `scripts/shared`. Collapse the shared folder and compare the tab labels, breadcrumb and selection. |
| [JSON](documents.html#example) | Structured data in a nested folder. |
| [Browser tab](documents.html#browser) | Address bar and a simulated web page. No live browsing. |
| [Chat detail](workbench.html#decision) | Compare a read-only conversation result with a multi-file component. |

### Create and edit a component

**Offline proposal.** Start with **+** in the [list](documents.html#instructions) or beside an [open document](documents.html#writing). In a narrow editor, choose **Show list** first. The links below open the same form. The [design guidance](../UI_Workspace_And_Windows.md#creating-and-reverting-components) distinguishes proposals from current support.

With no User folders for [skills](documents.html?skills=#overview-skills) or [agents](documents.html?agents=#overview-agents), User **+** is disabled. Choose **Folders** → **Add folder** → **Done**. Now **+** uses that folder without a picker. Existing files alone do not count as folders.

Open [New User skill](documents.html?skills=1,0#new-skills-User). **In folder** shows the path first, then the saved count: `D:\Work\Team\Skills · 4 skills`. This folder is selected, not the first option with zero. Accept it or choose another folder. Changing the name keeps your choice. The full destination appears below the picker.

Try [two empty agent folders](documents.html?agents=2,1#new-agents-User). Collection 1 wins the alphabetical tie even though it appears second. Choose Collection 2, start the draft and save it. Open **+** beside **User** again. Collection 2 now shows **1 agent** and is selected. Kora’s fixed destination is independent of User folders.

| Start a draft | Try |
| --- | --- |
| Instruction · [Kora](documents.html#new-instructions-Kora) · [User](documents.html#new-instructions-User) | Compare the fixed Kora destination with the choice of User folders. Choose **Start draft**, edit the guidance, then **Reset text**. The new instruction is still unsaved. |
| Prompt · [Kora](documents.html#new-prompts-Kora) · [User](documents.html#new-prompts-User) | Edit the request, choose **Preview**, then the title-bar panel icon. Escape keeps the text. **Discard draft** removes the new prompt and returns to Prompts. |
| Agent · [Kora](documents.html#new-agents-Kora) · [User](documents.html#new-agents-User) | In the file browser, add a folder, a subfolder and a Markdown file. The last folder is suggested next. Select **In folder** to change it. Choose **Save all** once. Both tabs lose their change labels and the agent stays off. Agent companions are proposed only. |
| Skill · [Kora](documents.html#new-skills-Kora) · [User](documents.html#new-skills-User) | Add a file and save. Edit it, choose **Delete file**, then **Undo delete** to get the edited text back. **Revert file** restores only its saved text. |

[Open Release notes](documents.html#source), edit `SKILL.md`, select `fixtures/example.json` and choose **Delete file**. Choose **New file**, then **Add file**. Check the destination and pending deletion above the editor. **Save all** applies all three changes immediately, without confirmation. To discard them instead, choose **Revert all** before saving.

Edit another file, then select **Weekly update**. In the unsaved-changes prompt, **Save all** saves once and opens the selected skill. Return to **Release notes** to check the saved text. To try a blocked save, edit the skill and remove its **User** folder. The draft stays open. In **Folders**, choose **Restore draft folder**, then save again.

## Presence and identity

- [Ambient interface](ambient-ui.html): compare particle cloud, ribbon
  orbit and signal lattice. Try **Play sequence**, reduced motion, light
  desktop and response detail. See the [ambient study](../Ambient_UI.md).
- [Branding references](../Branding.md): [primary mark](../Branding/Kora.Mark.Primary.svg),
  [light and dark samples](../Branding/Kora.Mark.Samples.svg),
  [small sizes](../Branding/Kora.Mark.SmallSizes.svg) and
  [animated mark](../Branding/Kora.Mark.Animated.svg).

## Automations

Open the [schedule](automations.html#list) or choose the clock in the
[workbench](workbench.html#chat). Expand one row at a time. **Morning
planning** is the interactive example; the other rows illustrate different
schedules, providers and a paused state. The examples use local Sydney time.

| Open | What to inspect |
| --- | --- |
| [Schedule and run history](automations.html#list) | Compare the schedule with the next run. Expand **Morning planning** for its prompt, model and recent runs. **Open chat example** shows [Design workshop](conversations.html#chat), not a run transcript. Choose **Automations** to return. |
| [New automation · delay](automations.html#new) | Under **Once**, change the delay and unit. Check **Next run if saved now**. The delay starts at **Save automation**. |
| [Once · date and time](automations.html?show=date#new) | Pick a date in the calendar and enter a time. Try 3 January 2027 to see the inline error for a past date. |
| [Edit · Repeat](automations.html#edit) | Switch **Weekdays** to **Daily** and change the time. **Save changes** affects future runs only. |
| [Time zone](automations.html?show=zone#edit) | Type **Mel** and select **Melbourne**. Check the zone beside the next run. |
| [Custom · cron](automations.html#custom) | Choose **Custom** directly beside **Once** and **Repeat**. Check the Monday, Wednesday and Friday example against 4, 6 and 8 January. Try `0 15 31 2 *` to see the error replace the preview. Switch away and back to check your expression stays put. |
| [Online model · Effort and Context size](automations.html?show=online#edit) | Use the arrow keys to change **Effort**. Choose **922K** to see the price difference. Switch the model back to Ollama to hide both groups and check where the prompt runs. |
| [Run now](automations.html#run) · [Skip next run](automations.html#skip) · [Pause](automations.html#pause) · [Delete](automations.html#delete) | **Run now** is beside **Edit**. Open **…** for less frequent actions. Review the affected run or schedule before confirming. |
| [Missed run](automations.html#missed) | Compare [Run now](automations.html#catch-up) with [Skip](automations.html#skip-missed) for one missed occurrence. |
| [Unavailable model](automations.html#blocked) | [Review a sample replacement](automations.html#repair) for future runs, without retrying the blocked one. |
| [Empty](automations.html#empty) | Open the [first automation](automations.html#first) or cancel back to the empty list. |

This is a layout study, not a scheduler. New and Edit have separate sample drafts. Reload to reset them. The clock is fixed at 8:40 am on Monday 4 January 2027 in Sydney. The zone and model examples do not represent live availability.

The [cron preview](automations.html#custom) takes a numeric minute and hour, a day of month and month (each a number or `*`), then a weekday (`*`, 0–6 from Sunday, lists or ascending ranges). Leave either day of month or weekday as `*`. These are example limits, not a product syntax specification.

**Open failed chat example** shows the [missing model notice](conversations.html#failure). Workbench search, **Resume** and final confirmations are illustrations. Save only shows a design notice. Nothing is sent, saved or run.

## Installer

Preview [first install](installer.html#install), [maintenance](installer.html#maintenance), [overlapping download and installation](installer.html#progress) (proposal), [downloading](installer.html#downloading) and [installing](installer.html#installing) (sequential), [optional cancellation](installer.html#cancelled), [completion](installer.html#complete), [restart required](installer.html#restart) and [failure](installer.html#failure).

Use Light theme and the sample links outside the window. No package operations run.

## Design pass by review group

The groups below map user tasks, not implementation classes. A standalone
window and its hosted version can share one example when their interaction
is identical. Show separate states when layout, consequences or available
choices differ. The [window map](../UI_Workspace_And_Windows.md#window-and-surface-map)
and [user guides](../../docs/readme.md) describe the underlying tasks.

| Group | Existing starting points | Coverage to add or review |
| --- | --- | --- |
| 1. Chat and conversations | [Core conversation flows](conversations.html), [supporting workflows](chat-tools.html), [Chat detail](workbench.html#chat) | Review both sets above. Edge cases still to illustrate include model memory proposals, changing saved memories, voice destination advice, and incomplete stop or deletion outcomes. |
| 2. Customizations | [Instructions](documents.html#instructions), [User folders](documents.html#locations), [knowledge sources](workbench.html#sources), [selected skill](documents.html#source) | Discover, filter, inspect, create, edit, compare, save, recover, rename and remove components. Review the type-specific tasks below. |
| 3. Settings, models and voice | [Settings samples](workbench.html#settings), [presence](ambient-ui.html), model menu in [Chat](workbench.html#chat) | Remaining settings, including Sessions, Logging, Calls, Models, Readiness and Maintenance. Include device discovery, speech downloads, listening consent, account and model availability, proposals, validation, call privacy and recovery. |
| 4. Permissions, reviews and evidence | [Saved permissions](#saved-permissions), [Chat level](composer.html#permissions), [Logs](workbench.html#logs), [Audit](workbench.html#audit) | History, waiting questions and native approvals; file, clipboard, screen and browser reviews; model handoff; exact request evidence, linked events, gaps, custom dates, empty and failed reads, copies and problem reports. |
| 5. Other workbench and desktop surfaces | [Automations](automations.html), [ambient desktop](ambient-ui.html), [tray](#context-menus-and-the-system-tray), [Help](#help-and-how-to-questions) | Review the schedule, overlays and guide above. Remaining examples include resuming, clock changes and model availability checks; setup, owner conflicts and recovery; release and installer review; restart, exit and countdown. |

For Customizations, review instruction scope and use; built-in, owned and shared skills; agent profiles, runs, results and observation workflows; prompt parameters; MCP server access, capability selection, tool use and result follow-up; and knowledge copy, limits, inspection, search eligibility and cited answers.

Do not treat optional, legacy or proposed surfaces as permission to reintroduce
retired functionality.

## Maintaining this catalogue

The catalogue lists what can be reviewed today. A navigation label, menu
item or sample row is not a mockup of the destination or the whole workflow.
For example, the component menu shows lists, not six complete editors.

For each new or revised Kora feature, page, window or dialog, link its
mockup here, including any distinct empty, loading, review, error or
recovery state. Prefer a direct link to the state in an existing study.
Where a state needs a gesture, name the control that reveals it. Distinguish
illustrative controls from interactions that can be tried in the browser.

Design guidance: [desktop principles](../UI_Workspace_And_Windows.md#desktop-design-principles),
[toolbar search](../UI_Workspace_And_Windows.md#contextual-toolbar-search),
[document panel](../UI_Workspace_And_Windows.md#shared-document-panel) and
[window and surface map](../UI_Workspace_And_Windows.md#window-and-surface-map).
