# Kora UI prototypes

Open the HTML files locally in a browser at **100% zoom**. Keep each file
beside its styles. Start with the [workbench](workbench.html#chat),
[conversations](conversations.html#chat), [prompt controls](composer.html),
[Chat tools](chat-tools.html), [automations](automations.html),
[document panel](documents.html) or [ambient interface](ambient-ui.html).
The examples use sample content.
They show design intent, not which features are available in the app.

## Workbench

Use the tabs above the window to switch examples. The theme control switches
between dark and light. Search text, results and filter values are examples,
not live queries.

| Open | What to inspect |
| --- | --- |
| [Chat and conversations](workbench.html#chat) | Select a named result under its answer or use the title-bar panel icon to browse the conversation's files. |
| [Find in this chat](workbench.html#chat) | Choose the magnifier beside **…** in **Project notes**. Find floats at the top right of the response panel. Use the arrows to move between the two highlighted occurrences of **sidebar**. Close with **×**. Try [Chat with a document](workbench.html#decision) or switch to **Release checklist** for **release**. These are preset message matches, not a live search engine. |
| [Session actions](conversations.html#menu) · [Try in Chat](workbench.html#chat) | Choose **…** beside Find, then **Customize this chat…**. Compare **Project notes** (nothing saved, choices available) with **Release checklist** (active instruction, linked source and a saved memory). |
| [Nothing can be changed](conversations.html#done-menu) | The same menu entry stays visible but disabled. Its explanation points to **Restore session**. Restore, then open **…** again to compare. |
| [Collapse to Chat](workbench.html#decision) | Choose the inward arrows between the document count and Minimize. The outward arrows return to the workbench with the same document, browser choice and draft. |
| [Knowledge sources](workbench.html#sources) | Folder rows, progress, warnings and toggles. Open the first row's menu for source actions. |
| [Instructions](workbench.html#instructions) | Grouped lists and counts. Open **+** beside User to inspect the add menu. |
| [Instruction locations](workbench.html#locations) | In-place modal with the parent view behind it. **Done** returns to Instructions. |
| [Appearance settings](workbench.html#settings) | Inline choices, switches, setting actions and contextual title-bar search. |
| [Logs](workbench.html#logs) | Populated search, two filter chips and matching diagnostic records. Open the filter icon for scope, time and minimum level. |
| [Audit](workbench.html#audit) | Default search and recorded outcomes. Open the filter icon to compare **Result** with Logs' **Minimum level**. |

## Group 1 · Chat and conversations

Open the [conversation study](conversations.html#chat). The state links
above the window belong to the study, not to Kora. The same conversation
appears throughout. The messages, deadlines, decisions and controls are
illustrations; no request is submitted and no data is changed.

| Task | Linked examples | Check |
| --- | --- | --- |
| Send a typed message | [Workbench Chat](conversations.html#chat) · [Sent](conversations.html#sent) · [Compact Chat](conversations.html#compact) · [Compact sent](conversations.html#compact-sent) | Choose the send arrow. The message appears directly in the conversation, without a wording review. |
| Send during an answer | [Steer by default](conversations.html#steer) · [Queue fallback](conversations.html#work) | The up arrow stays the same size. Hover for the current action or open the chevron to see the checked default and choose another action for this message. Steering is a design example, not a live model capability. |
| Compare the outcomes | [Guidance added](conversations.html#steered) · [Message queued](conversations.html#queued) · [Stopping to send next](conversations.html#stop-send) | Only Stop and send interrupts the current answer. |
| Correct speech | [Spoken](conversations.html#spoken) · [Edit](conversations.html#correct) · [Resent](conversations.html#resent) | Resend replaces the entry and drops subsequent replies from the active chat. Compare the unchanged queue and unsent text in all three states. |
| Start or find a conversation | [New](conversations.html#new) · [Matching content](conversations.html#search) · [No matches](conversations.html#no-results) | The search belongs to the collection. Clearing it does not change the open conversation. |
| Rename a session | [Row menu](conversations.html#actions) · [Inline edit](conversations.html#rename) · [Applied](conversations.html#renamed) · [Spoken result](conversations.html#voice-rename) | The title becomes a field in the same row. The links below the window simulate Enter, Esc and a matched voice command. |
| Manage a session | [Done and restore](conversations.html#done) | Reading a Done conversation does not resume it. Automatic retention belongs in Settings, not Chat. |
| Retry an answer | [Chat retry](conversations.html#retry) · [Compact retry](conversations.html#compact-retry) | Choose Retry once. Progress appears in place without a confirmation. The unsent message stays in the composer. |
| Finish or delete | [Idle menu](conversations.html#menu) · [Running](conversations.html#work-menu) · [Two queued](conversations.html#queue-menu) · [Delete conversation](conversations.html#delete) | **Mark done** shows what it would stop or cancel. **Stop and delete** leads to a separate review example. [Discard text](conversations.html#discard) is a standalone recovery example, not a routine session action. |
| Follow a request | [Working](conversations.html#work) · [Question](conversations.html#question) · [Another chat needs attention](conversations.html#attention) · [Failed](conversations.html#failure) | Compare the progress ring for running work with steady answer and permission indicators. The count includes conversations needing attention, not background work. |
| Inspect or stop work | [Before reading](conversations.html#activity) · [Activity records](conversations.html#records) · [Paused queue](conversations.html#queue) · [Stop all](conversations.html#stop) | Queued messages do not expire. Pausing does not stop running work. The stop review explicitly spans conversations. |

The [session menu](conversations.html#menu) belongs to the conversation
header, not the prompt or an individual answer. In the [workbench](workbench.html#chat),
**Mark done**, **Activity** and the destinations inside **Customize this chat**
lead to separate examples using **Design workshop**. Expand **Logs and audit
for this chat** under [Activity](conversations.html#activity) before or after
reading the records. Its entries are illustrative, not app-wide queries.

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
| [Permissions](composer.html#permissions) | A check identifies the current level. Each alternative states its consequence before selection. |
| [Models](composer.html#models) | Expand a service or **Other models**. Compare the current choice, starting model and pins. |
| [Ollama selected](composer.html#ollama) · [Local picker](composer.html#ollama-models) | Compare the monitor for **On this device** with the cloud for **Online**. The example model has no effort selector. Open the model chip to see the checked selection. |
| [Model options](composer.html#options) · [GPT-6.1 Sol](composer.html#sol-next) · [GPT-6 Astra](composer.html#astra) | Choose the larger context to see its cost before Apply. |
| [For this message only](chat-tools.html#model) | Choose a different model for one message without changing the conversation's usual model. |
| [Paperclip](composer.html#attachments) · [Plus](composer.html#add) | Keep attachments one click away. **+** offers **Add context…** above the shared tools and commands. |
| [Add context](chat-tools.html#history) | Try selecting an earlier answer, an instruction and a memory together for one on-device message. This is a separate example, not a change to the active model. The review action is illustrative. Nothing is sent. |
| [Slash](composer.html#slash) · [Filtered `/read`](composer.html#filtered) · [No matches](composer.html#empty) | Compare sample typing states in the same picker. The text after `/` acts as the filter; this study simulates keystrokes with links. |
| [Inspect a tool](composer.html#tools) · [Command inserted](composer.html#inserted) | From `/read`, choose **Check readiness** or **/reading-list**. Neither selection runs anything. |
| [Send options](composer.html#delivery) · [Working](composer.html#working) · [Unavailable](composer.html#unavailable) | Compare the split action, stopping the current answer and recovering an unavailable model. |

See the [design review and rationale](../UI_Workspace_And_Windows.md#prompt-controls-and-menus).

### Question cards

Choose **Question** in the conversation study, then switch between the
examples above the window. The choices and text area are interactive.
The submit styling illustrates readiness; the mockup never sends answers.

| Open | What to try |
| --- | --- |
| [Single choice](conversations.html#question) | Pick a different radio option to replace the previous choice. |
| [Text input](conversations.html#question-text) | Type a multiline answer without changing the chat composer. |
| [Checkboxes](conversations.html#question-checks) | Select several materials, then clear them all. |
| [Multiple questions](conversations.html#questions) | Answer all three questions. Several checked materials count as one answered question. |
| [Compact set](conversations.html#compact-questions) | Use the caption arrows to compare layouts without losing the answers. |

### Supporting Chat workflows

The [supporting panel study](chat-tools.html) keeps the originating
conversation visible where it fits. Its links switch between examples,
not live files, models or permission prompts.

| Task | Linked examples |
| --- | --- |
| Work with files | [Attachments](chat-tools.html#attachments) · [Saved copy](chat-tools.html#file) · [Ask about a file](chat-tools.html#ask) · [Across conversations](chat-tools.html#catalogue) · [Remove a copy](chat-tools.html#remove) |
| Manage memories | [Conversation](chat-tools.html#memories) · [Windows account](chat-tools.html#account) · [Review copy](chat-tools.html#memory-review) · [Save copy](chat-tools.html#memory-save) · [Forget](chat-tools.html#forget) |
| Customize this chat | [Chat options](chat-tools.html#context) · [Instructions](chat-tools.html#instructions) · [Link knowledge](chat-tools.html#knowledge) · [Memories](chat-tools.html#memories) |
| Use an earlier answer | [Reply](chat-tools.html#reply) · [What Kora used](chat-tools.html#used) · [Export](chat-tools.html#export) |
| Choose a destination | [One-message model](chat-tools.html#model) · [Conversation routing](chat-tools.html#route) |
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

## Shared document panel

The [component workspace](documents.html) shows a selected skill. Use the
**Skills** dropdown to preview the other component lists. The tabs and
right-hand file tree select the same document. The panel, focus and file
tree icons change the layout.

| Open | What to inspect |
| --- | --- |
| [Markdown source](documents.html#source) | Line numbers, highlighted text, breadcrumb and read-only state. |
| [Rendered Markdown](documents.html#preview) | Reading view with headings, lists, code and links. |
| [Split Markdown](documents.html#split) | Source and preview together. |
| [TypeScript](documents.html#format) · [Nested TypeScript](documents.html#nested) | Compare the two files named `format.ts` under `scripts` and `scripts/shared`. Collapse the shared folder and compare the tab labels, breadcrumb and selection. |
| [JSON](documents.html#example) | Structured data in a nested folder. |
| [Browser tab](documents.html#browser) | Address bar and a simulated web page. No live browsing. |
| [Chat detail](workbench.html#decision) | Compare a read-only conversation result with a multi-file component. |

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
| [Schedule and run history](automations.html#list) | Compare the schedule with the next run. Expand **Morning planning** for its prompt, model and recent runs. Only runs with a retained conversation show **Open chat**. |
| [New automation](automations.html#new) | Change the name and prompt. Choose a delay, date, daily or weekday schedule. Check the next run in place before **Save automation**. Clear a required field or pick **On a date** → **Sun 3 Jan** to see inline validation. |
| [Edit](automations.html#edit) | Start from the saved weekday schedule. Pick **GitHub Copilot** to show effort and context options, then **922K** for the price difference. The destination and consequences appear in the editor. **Save changes** affects future runs only. |
| [Run now](automations.html#run) · [Skip next run](automations.html#skip) · [Pause](automations.html#pause) · [Delete](automations.html#delete) | **Run now** is beside **Edit**. Open **…** for less frequent actions. Review the affected run or schedule before confirming. |
| [Missed run](automations.html#missed) | Compare [Run now](automations.html#catch-up) with [Skip](automations.html#skip-missed) for one missed occurrence. |
| [Unavailable model](automations.html#blocked) | [Review a sample replacement](automations.html#repair) for future runs, without retrying the blocked one. |
| [Empty](automations.html#empty) | Open the [first automation](automations.html#first) or cancel back to the empty list. |

This is a layout study, not a scheduler. Add and Edit have separate sample
drafts. Reload to reset them. Dates, times, zones and models are presets
relative to the sample clock, not live availability or scheduling limits.
Search, **Open chat**, **Resume**, Save and final confirmation controls are
illustrations. Nothing is sent or saved.

## Design pass by review group

The groups below map user tasks, not implementation classes. A standalone
window and its hosted version can share one example when their interaction
is identical. Show separate states when layout, consequences or available
choices differ. The [window map](../UI_Workspace_And_Windows.md#window-and-surface-map)
and [user guides](../../docs/readme.md) describe the underlying tasks.

| Group | Existing starting points | Coverage to add or review |
| --- | --- | --- |
| 1. Chat and conversations | [Core conversation flows](conversations.html), [supporting workflows](chat-tools.html), [Chat detail](workbench.html#chat) | Review both sets above. Edge cases still to illustrate include model memory proposals, changing saved memories, voice destination advice, and incomplete stop or deletion outcomes. |
| 2. Customizations | [Instructions](workbench.html#instructions), [locations](workbench.html#locations), [knowledge sources](workbench.html#sources), [selected skill](documents.html) | Discover and filter components; inspect, create, edit, compare, save, recover, rename and remove; instruction scope and use; built-in, owned and shared skills; agent profiles, runs and results; observation workflows; prompt parameters; MCP server access, capability selection, tool use and result follow-up; knowledge copy, limits, inspection, linking and answers. |
| 3. Settings, models and voice | [Appearance](workbench.html#settings), [presence](ambient-ui.html), model menu in [Chat](workbench.html#chat) | Startup and appearance controls, Speech & audio, Responses, Sessions (including app-wide retention), Logging, Calls, Models, Readiness and Maintenance. Include device choice, speech downloads, listening consent, account and model availability, settings search, proposals, validation, caption placement, call privacy and recovery. |
| 4. Permissions, reviews and evidence | [Logs](workbench.html#logs), [Audit](workbench.html#audit) | Session permissions, grants, scope, history and removal; waiting questions and native approvals; file, clipboard, screen and browser reviews; model handoff; exact request evidence, linked events, gaps, custom dates, empty and failed reads, copies and problem reports. |
| 5. Other workbench and desktop surfaces | [Automations](automations.html), [ambient desktop](ambient-ui.html) | Review the schedule and overlays above. Remaining examples include resuming, clock changes and model availability checks; Help; tray; setup, owner conflicts and recovery; release and installer review; restart, exit and countdown. |

Do not treat optional, legacy or proposed surfaces as permission to reintroduce
retired functionality.

## Maintaining this catalogue

The catalogue lists what can be reviewed today. A navigation label, menu
item or sample row is not a mockup of the destination or the whole workflow.
For example, the component dropdown shows lists, not six complete editors.

For each new or revised Kora feature, page, window or dialog, link its
mockup here, including any distinct empty, loading, review, error or
recovery state. Prefer a direct link to the state in an existing study.
Where a state needs a gesture, name the control that reveals it. Distinguish
illustrative controls from interactions that can be tried in the browser.

Design guidance: [desktop principles](../UI_Workspace_And_Windows.md#desktop-design-principles),
[toolbar search](../UI_Workspace_And_Windows.md#contextual-toolbar-search),
[document panel](../UI_Workspace_And_Windows.md#shared-document-panel) and
[window and surface map](../UI_Workspace_And_Windows.md#window-and-surface-map).
