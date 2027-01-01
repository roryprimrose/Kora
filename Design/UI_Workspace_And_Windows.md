# Session Workspace and Coordinated Window Design

Status: adaptive session/conversation workspace, integrated passive text/Markdown
Details, exact-session composer/history and bounded question/review surfaces
are implemented. General result routing, consequential concurrent workers,
rich browser/diagram profiles and installed accessibility remain gated. See
the [current inventory](Implementation_Roadmap.md#current-delivery) and local
delivery boundaries below.

Related: [Interaction and Sessions](Interaction_And_Sessions.md), [Work Management](Work_Management.md), [Information Display](Information_Display.md), [Shared Questions and Recovery](Interaction_Fallback.md), [User Configuration](User_Configuration.md), [Internal Model Tools](Internal_Model_Tools.md).

## Product-facing workspace boundary

Apply the [approved realignment](MVP_Scope.md#approved-retirement-and-simplification): normal workspace surfaces serve conversation, useful work and readable results, not engineering metadata exploration. Prefer names, lifecycle/state, ordinary search and proportionate ordering over generation, authority, digest or revision-range query widgets.

Technical provenance and internal validation remain authoritative; Evidence retains its diagnostic purpose. Saved-draft and public diagnostic scheduling controls are removed. Unsent input follows the [conversation contract](Interaction_And_Sessions.md#conversation-input-realignment), not a document lifecycle.

## Settings controls

Settings stays clean, simple to understand and simple to change. A setting is
changed in place with an inline control, such as a dropdown, toggle, slider or
text field. Secondary actions, such as refresh, reset or opening related Windows
settings, belong in that setting's actions (cog) menu. A cog belongs to one
setting row and holds only actions on that row. Each row has one public setting
ID, including a row with several related inputs. Copy Setting ID copies that ID
directly. A row's reset restores all its inputs through the existing admitted
operation, preserving other rows. Independent capture timings, summary limits
and caption options have separate rows; ordered routing thresholds and
archive/deletion limits stay paired. A page with no settings, such
as Readiness, has no cog; it re-checks when shown and offers an explicit
**Refresh** button instead.

Do not add a new button or open a new window from Settings unless the user has
explicitly confirmed that implementation. Existing confirmed review/confirm
flows are unchanged; this rule applies to new or redesigned Settings controls.
The [inline microphone choice](Interaction_Fallback.md#delivered-inline-settings-microphone-choice---2026-11-29)
is the reference example.

Speech & audio places **Microphone**, **Allow listening on this device** and one
**Listen for "Kora"** control together. Permission alone does not mean the
microphone is listening. The automatic-listening control uses the existing
speech-data preparation and audited profile-selection routes, with any first
download disclosed before consent; it adds no Settings button or window. Its
visible status distinguishes Off, checking data, starting, actual name listening
and a specific unavailable/recovery outcome. Saved wake intent is not verified
capture: startup joins current-host verification before automatic admission, and
failed verification opens no microphone or substitute profile. Unsupported
configured names are explained, never silently replaced by Kora. With automatic
listening off, explicit push-to-talk remains the fallback under its existing
permission and lifecycle gates. The old wake-word, component and input-profile IDs
are not compatibility aliases for the automatic-listening row. Its current ID
is `settings.speech-audio.input.automatic-listening`; resetting it uses the
existing Off action, without changing permission, the assistant name or downloaded
data. No setting, name, geometry or visibility change replays a request
or grants new authority.

**Speech & audio > Output** places **Speech downloads** beside **Speech voice**.
**Compare speech recognition setups** appears in **Input** only when comparison
profiles are available. The former Setup group has no tree node. Searches for
`settings.speech-audio.setup` and `speech-audio.setup` still find its available
rows under their current groups. Setting IDs and command syntax are unchanged.

Providers contains account and model workflows rather than ordinary setting
rows. Its mode and profile cogs retain Refresh and Copy Setting ID, but no Reset.
The underlying command-owned reset operations are unchanged.

When Settings is narrow, its section list sits above the results and each
setting's control sits below its title and description, beside its cog. Wider
layouts retain the side-by-side text, 300-unit control column and cog. Rows are
compact: about 20 units apart, with 16 between the text, control and cog
columns. Settings inputs start at 12 units of text at 100%, with a 24-unit
minimum target height. Text entries have 4 units of horizontal padding;
dropdown values, their list rows and the update interval have 8 units of left
padding. Checkboxes throughout Settings, including the embedded Maintenance
page, use a 14-unit square in a click target at least 28 units tall. Search allows 300 units
of width and keeps a 24-unit clear target inside its border. Inputs grow with
the text; multiline editors wrap and scroll. In the wide layout, dropdowns are at least 112
units wide at the cog edge of the control column and grow to fit a longer label;
short text entries such as the assistant name and the seconds fields also end at
the cog edge instead of filling the column. Device, voice and provider choices use
the whole column, and a stacked dropdown or entry uses the full row. Resizing
keeps the same controls, keyboard order, accessible names and actions; it does
not change a setting or start an action.

Write setting titles, descriptions and messages in plain English about what the
setting does for the user. Leave out internal identifiers, command syntax,
review/confirm mechanics, registry, audit and storage details; keep those in
contributor documentation. Prefer a single toggle or dropdown that shows the
current value and applies when changed, and keep any host review, audit and
readback behind that one control. Do not repeat a value shown by the control
or add a routine save confirmation. Keep consequences, active restrictions,
unavailable choices and recovery visible, including when a change could not
be confirmed. Explicit command readbacks still report the value and outcome.
The Appearance startup
checkbox and Start menu dropdown are the reference examples.

Playback volume, app text size, response and presence timeouts, caption
dismissal delay, ordinary turn check-in interval and the spoken summary word
limit use single-value sliders. Each shows its numeric value and unit, keeps
the domain's existing range and default, and moves in whole units with the
keyboard. A drag previews the value; releasing the pointer or adjustment key
applies one changed value through the existing setting workflow. While an
appearance change saves, the thumb and label keep the latest selection.
Only confirmed values affect the app. If the save fails or cannot be confirmed,
show the last confirmed value and explain the issue. Refreshing a saved value
does not apply it again. Each tick rail shows at most eleven
graduations; short ranges retain unit marks. Display spacing never changes the
one-unit snapping or keyboard increment. Other settings keep their existing controls.

Input controls accept only characters that can form a valid value: number
fields take digits (and a leading minus sign only when negatives are allowed),
and a paste that cannot form a number is undone. An entry that is still invalid,
such as a number outside its range, keeps a red border and a short plain message
while it is focused or after the user leaves it, and is never saved or applied
until it is fixed. Choosing an action from that setting's cog menu replaces the
invalid entry with the setting's current value
([number box](../src/Kora/Controls/WholeNumberUpDown.cs),
[number field](../src/Kora/Controls/SettingsNumberField.axaml.cs)).

## Shared button theme

The application, response window and settings editor reuse the
[shared button styles](../src/Kora/Controls/ButtonStyles.axaml) in Light and Dark
themes. Text buttons have a 28px minimum height, 3px corners, normal-weight 13px
labels, compact padding and a single thin border. Secondary buttons are flat;
primary actions retain the existing accent colour without raised or pill styling.
Compact glyph buttons use an unboxed 28px target with a 16px glyph. Existing 32px
settings-action targets and native caption dimensions remain unchanged.

Hover, pressed, open-menu, disabled and keyboard-focus states stay explicit.
Keyboard focus retains a contrasting outline without changing control size.
Labels, tooltips, accessible names, command admission and confirmation behaviour
are unchanged; a smaller visual style never supplies action authority.

Audit, Logs and Sessions use scoped lightweight secondary buttons: transparent,
borderless and content-sized, with quiet destructive text and one accent action
per task. Familiar navigation and refresh actions have 16px outline icons and
accessible names. Their lists have transparent surfaces, 8px horizontal and 6px
vertical row padding, and a 44px minimum row height that grows for wrapped content
and expanded details. Hover is subtle, selection keeps an accent edge, and
keyboard focus has a separate outline. Session activity uses integrated rows,
not stacked grey cards. Scrolling, reviews and unavailable explanations remain.

Audit and Logs rows lead with a self-contained plain-English event statement,
not an action category and detached status. Logs retain a severity indicator
and readable severity name. Both show local time and source underneath.
Known reasons and limits are visible; technical references expand in the row.
Selection does not open a repeating details pane. Related record actions
appear on hover, selection or keyboard focus.
Session lists show names and [independent selection, visibility and work indicators](#session-row-indicators). Keep internal identities and revisions in details. List presentation never infers runtime progress.

The shared Chat/Workbench composer footer uses targets at least 28px wide and
28px high, with 4px gaps between actions. Tools, Attach and the microphone use
14px outline icons. Permission and model labels are 12px, vertically centred
with 6px horizontal padding. Send (up arrow) and its menu (down chevron) share
a rounded, 24px-high accent surface with a short divider, muted when unavailable.
Their adjacent 28px-square targets respond independently to hover and keyboard
focus, including the unpainted edges. Focus uses a contrasting one-pixel outline
without changing size.
Long model labels shorten visually to fit the available footer width; the full
selection remains in the accessible name, tooltip and unchanged model menu.
Header, Settings, dialog and other shared button dimensions are unchanged.

The chat permission and model pickers use opaque theme surfaces, so conversation
text cannot show through them. Hover and keyboard focus highlight the full
enabled text row, including its description, with contrasting text. Focus keeps
a visible outline without moving the row. Leaving a row restores its ordinary
appearance unless it still has keyboard focus. Disabled choices stay muted;
hover never changes the permission level, current model or pinned state.

## Adaptive primary interaction window - 2026-10-25

The host-owned topmost preference offers Never, Chat window only (default), Workbench only and Always, reapplied on expansion/collapse and confirmed preference changes.
Existing saved Boolean preferences retain Always/Never semantics ([policy](../src/Kora.Core/Configuration/ResponseWindowSettings.cs)).
The separate visible presence stays above Chat and Workbench in either mode.
Restoring this order never activates a window, changes its bounds or reveals a
hidden, disabled or privacy-ineligible presence. Secure desktops, exclusive
fullscreen and applications repeatedly raising their own topmost windows remain
outside this guarantee ([presence shell contract](Ambient_UI.md#placement-and-shell-behaviour)).
Settings groups Always show / Hide when idle with its seconds timeout underneath; Always show disables that input.
Seconds inputs share number-only fields and visible spin buttons, with units in help text ([settings](../src/Kora/SettingsView.axaml), [shared styles](../src/Kora/Controls/SettingsEditorStyles.axaml)).

For local Debug UI validation, the host supports
[saving presentation settings at startup](User_Configuration.md#debug-only-ui-settings-at-startup).
With authorization, launch once with `--settings.appearance.response-window.always-show=true`.
The saved choice shows Chat on subsequent normal Debug launches without arguments
and prevents idle auto-hide. Explicit hide, privacy, ownership, call and output
policy remain authoritative. Release rejects the argument.

Approved outcome: participate in independent session conversations and inspect readable results.
The concrete interaction is Show sessions, select a presented conversation, explicitly read its
conversation/activity and send a message to its named composer. Kora owns window selection,
private disclosure and input admission; extensions and model prose cannot own these controls.

The primary [response window](../src/Kora/ResponseWindow.axaml) now expands in place into
a resizable two-column [session browser](../src/Kora/SessionInteractionView.axaml). Tray
**Show sessions**, Ctrl+Shift+S, **Open the workbench** in the Chat window header and admitted
show/expand commands reuse that same window. Collapse returns to the original response,
typed command and live interaction controls. The conversation view remains mounted:
expansion/collapse does not recreate the session model, move input, save, submit or replay.
The Workbench does not use the ordinary response inactivity timer.

The [Chat window](../src/Kora/ResponseWindow.axaml) is the current session in an opaque, resizable
normal window with the same caption row as the Workbench. The opaque session
background fills the client area below the caption without an inset border, rounded
content frame or outer padding. Controls retain their internal reading and input spacing.
Collapsing keeps the selected session; with none selected, it opens the most recently
used Active session by retained last-activity time. There is no separate response
surface, command box or microphone: the session's message box runs `/` and
assistant-name commands, and its push-to-talk button is the only microphone.
The content follows the live client viewport, including asynchronous saved-placement
restoration and resize, rather than a width captured at first opening. Screen origins
and work areas remain physical pixels; client sizes remain device-independent units.
Changing render scale revalidates the normal window against its current work area.

Automatic chat opening owns list loading and the following conversation selection as one joined operation. A list-loaded notification cannot start another opening while it is still running ([native selection owner](../src/Kora/SessionInteractionView.axaml.cs), [regression](../tests/Kora.Windows.IntegrationTests/AdaptiveInteractionTests.ChatTitle.cs)).

- Expand, Minimize and Close are in the title bar; compact Maximize/Restore is visible but disabled. Send and the available microphone are session actions; Cancel task and Stop speaking appear on the Kora status line only when relevant.
- Kora messages that are not a command reply use a dismissible [status line](../src/Kora/ResponseWindow.KoraActivity.cs) above the message box (W10). It shows the response title and text, plus any response actions, web results, read proposal, details offer, Cancel and Stop speaking. Dismissing hides only that message; a later message shows it again. A reply kept in the session does not repeat on the status line. The existing **Always show** setting and response timeout still control auto-hide.
- Conversation status uses the same left colour band and status icons. A blocked model send or Settings recovery shows the error band and warning icon; its full text wraps, and its recovery link stays inside the same notice. Later routine status clears the failure styling rather than inheriting it.
- Expand and Collapse use outward- and inward-pointing arrows respectively, retaining the same 12-unit size, medium 1.5-unit stroke and caption foreground colour. All caption buttons use equal 46-by-32 targets with centred glyphs and evenly spaced centres; the toggle has no narrower hover area or optical offset. Both modes use the title-bar Close button rather than a duplicate content Hide button; existing unsent-input protection remains authoritative.
- Submitted-work reports and management controls remain in the Workbench.
- Only the title bar supports window dragging; blank content, text, input and interactive controls do not move the window.
- Question choices and approval decisions retain readable text.
- Current chat recovery links open their existing Settings destination in the expanded
  window without changing the selected conversation or its unsent message. The admitted
  synchronous navigation may hide the originating chat; hiding the window, changing the
  source or losing app access still retires the request.
- Prompt privacy/shutdown closure keeps private-view teardown and availability notifications on the UI dispatcher and joins prompt/capture completion before presentation recovery. Failed cleanup remains held rather than reopening private UI.

- The left pane defaults to Active on its first list load, with All/Done filters and
  explicit Refresh/Next. Ordinary conversation-name substring Search/Clear/Next
  matches/Cancel reuses the validated bounded metadata search; edits read nothing,
  retire captured ordinal targets and never select or resume a match. Matching is
  case-sensitive ordinal text, not transcript search. A list request admits a
  bounded metadata page, never all transcripts. Opening does not select a default session.
- The right pane separates retained Conversation (original user text, genuine assistant
  answers and native action outcomes) from read-only Activity (the existing ordered
  host task/question/answer/decision receipts). Read/More are explicit source reads.
  Message/activity Details reuse the original admitted immutable-source resolver.
  This is not a new aggregate event schema, raw model-reasoning viewer, calculator,
  tool-trace store or complete exact-grant-change feed.
- A named session composer uses the admitted submit path and private per-session
  text restored on reopen, not the isolated request draft. Done browsing never
  resumes work. Chat owns contextual memory, retention, instruction, source and
  model reviews. Activity distinguishes selected work, retained results, notices,
  all-session stop and the single-session stop-and-delete review.
- In both Chat and Workbench, a thin rounded border encloses the whole composer,
  including its actions. It follows the live presence state, colour transitions
  and Light/Dark palette even when the input or window is not focused or the
  separate presence is hidden. Existing status text remains available; colour is
  not the only indication of state.
- App-wide questions and permission prompts appear in the session above its message box
  ([host](../src/Kora/ResponseWindow.Questions.cs)). Opening another view does not switch
  back to the session; hiding a question withdraws it under its existing presentation rule
  (typed answer cleared, **Reopen question** revalidates). The **Sessions** rail icon shows
  a badge while any question or permission prompt waits, in any session. The independent
  authoritative native question window remains independent.
  Historical cards cannot answer, approve or revive a question.
- Closing the last participating native view protects unsent input through the
  existing Discard/Cancel owner; privacy/ownership/session retirement revokes content
  and delayed publication without saving it.

Running-task notifications retain the exact selected source, selection lifetime and
private-control revision captured before native dispatch. Switching away and back,
replacing session metadata or closing the presenter retires that callback; it cannot
restore old task controls on a new selection or reopened presenter. Fresh explicit
running-work inspection remains available. This does not change stop/delete,
last-view-close, submitted-work ownership or physical-resource joins.

### Expanded workbench pane headers

The [expanded workbench](../src/Kora/ResponseWindow.axaml) shows the [selected pane header](../src/Kora/Controls/WorkbenchPaneHeader.axaml)
once, separate from the app caption. Its rounded accent badge uses the selected rail
button's geometry, without its notification badges. Related screens keep the parent
icon and name their own task. A short subtitle describes the task; evidence scope,
limitations and linked-record context remain visible. The compact Chat window has
no pane header. Standalone windows retain their own titles and branding.

The [Documentation view](../src/Kora/DocumentationView.axaml) shows the selected page
in place. Its header has no Details action. Search filters the ordered links by title and
bundled page text, not link targets. It never navigates, reloads the open page or sends the query.

### Presented-list voice selection

Typed or current-name-activated **select the top/first/last/third session** and
first through twenty-fifth select one exact row of the currently presented loaded
page. Positions start at the page's top, not the scroll viewport; Last means last
on that page, not last in the entire retained catalogue. Background work observations
do not reorder the list. Refresh, filter/order/source replacement, collapse, privacy,
ownership or disposal invalidates the captured target; missing/stale positions refuse
instead of selecting a replacement. Selection acknowledges the conversation name in
native status and preserves other sessions' unsent input. It does not read conversation
bodies, start listening, dispatch work, resume Done or change question/approval authority.

### Routing is independent of window mode

The explicit `ask this conversation <original body>` command binds only the unique current foreground Active presenter, with readable exact native review and a separate one-use confirmation. The [shared presentation owner](../src/Kora/SessionsPresentationOwner.Foreground.cs) supplies this host snapshot; current selection is not permission for other utterances. The [complete operation](Interaction_And_Sessions.md#explicit-original-request-to-the-foreground-conversation) preserves independent unsent buffers and default routing.

The approved [relatedness contract](Interaction_And_Sessions.md#proposed-relatedness-routing)
applies in both modes. Selection supplies conversational context, not a routing lock.
Explicit session composers/dictation and named targets win. Untargeted general voice
may match the current Active session, another Active session or a new conversation;
several plausible matches require a choice including New. A user-requested accepted
route acknowledges its destination and reveals it in expanded mode while preserving
the previous input/reading position. Background events never navigate.

Untargeted original requests now compose the reviewed local relatedness operation:
one permitted metadata page, one admitted tools-free local inference, exact
destination acknowledgment/correction including New, then canonical original-body
submission and genuine final answering. Its routing control domain is not a user
destination; inference physically joins before review. No hosted matching,
model-callable window navigation or automatic destination submission is admitted.
Unqualified local inference still offers reviewed New rather than guessing.
No runtime, installed accessibility, physical display or provider
qualification is claimed by headless [adaptive tests](../tests/Kora.Windows.IntegrationTests/AdaptiveInteractionTests.cs).

## Integrated session content pane - 2026-10-25

Status: bounded native-text/Markdown, retained original/assistant answers, selected
activity and explicit local-UI session log/audit placement implemented. Rich
diagrams, static HTML and embedded browsing are not enabled by this increment.
This [product-owner decision](Decision_Register.md#integrated-session-content-pane---2026-10-25)
advances the approved readable-results and independent-conversation outcomes.
The concrete scenario is reading a report, Markdown table, diagram, admitted page
or session-command log/audit result while continuing its session conversation.
Kora owns layout, exact-target navigation,
private disclosure and trusted controls; extensions provide admitted content only.

Complex session results open in a contextual **Details** pane within the expanded
primary window, not another top-level window:

```text
+------------------+---------------------------+---------------------------+
| Title bar                             [Hide details] [Collapse] [-][o][x] |
| Sessions         | Conversation              | Details: report / diagram |
| Active/Done/All  | Earlier result [Open] --->| Rendered | Source         |
| Selected session | Later result [Open]       | Find | Back to message    |
| Other sessions   | Message this session...   | Passive content viewport  |
+------------------+---------------------------+---------------------------+
```

- **Open details/Open result** resolves one exact admitted session/item/revision,
  expands the primary window if compact, and reveals the Details pane. It does not
  rerun work, submit input or grant authority. Default hands-free Offer and explicit
  voice opening use the same route and policy as UI opening.
- The **Conversation permissions** shield in either Chat layout and the active
  session's **Permissions...** menu open or focus one **Permissions** tab in
  Details. Expand compact Chat in place without selecting a different session,
  changing the composer or switching to the global workbench. Recheck the exact
  active session and generation before opening. Only conversation grants belong
  here; **Manage saved permissions** leads to the separate persistent inventory.
  Supported component readers use adjacent tabs under the same limit, with
  fresh source checks. Retire private content, reviews and callbacks on leaving
  the conversation or losing admission. Closing a tab never revokes a grant;
  closing the last tab hides Details but does not collapse Chat.
- Keep the pane closed until requested or allowed by the existing foreground-only
  automatic-detail preference. Background completion may indicate available content
  but never replaces the item being read, selects a session or steals focus.
- Keep the conversation/message pane and its composer visible beside Details,
  separated by a pointer- and keyboard-resizable divider when the panes fit.
  The expanded shell permits a 320-by-300 minimum work area. Below the
  1000-unit session-view width, session navigation collapses and Details takes
  the main reading area rather than squeezing two panes into unreadable strips.
  **Conversation** hides and releases the private Details reader while preserving the
  unsent composer; `show details` explicitly re-admits the exact source.
  **Sessions** opens the bounded navigation page and its **Session** control returns
  without selecting, reading or submitting. Hiding navigation retires captured
  positional-selection callbacks, including after an away-and-back resize.
  The divider alone adjusts the split without rereading content, recreating the
  reader, changing selection/Find or resizing the window. Narrow layout preserves
  the last side-by-side split. Close individual documents from their tabs.
  Escape in the reader first closes an open Find or Go to line bar; otherwise it
  hides Details without removing the tab. F6 moves focus between the visible
  panes. The reader is the [shared document panel](#shared-document-panel---2026-12-31).
  Below the shell minimum, report the limitation explicitly and retain compact
  recovery controls. Responsive layout does not change session selection,
  source authority, retained data, input buffers or a saved preference.
  The session and item remain named.
- Show the **Hide details** pane icon in the title bar next to the workbench
  collapse control only while Details is open. It is a keyboard-accessible action,
  not a reopen toggle. Hide returns space to the conversation pane and focus to
  the originating link or conversation control. It does not clear unsent input or
  delete result links. Use existing exact links or `show details` to reopen.
  Sessions keep this hide-only button
  ([2026-12-31](Decision_Register.md#one-document-panel-for-session-details-and-customizations---2026-12-31)):
  reopening private session content needs an exact link or `show details` so access
  is checked again. Customizations uses the same caption button as a show/hide toggle
  for its metadata-only Details pane.
  Show is disabled when there is no selected session or its currently admitted
  metadata has no available detail references; unknown/stale availability is disabled
  with an explanation and explicit refresh/recovery route, not treated as empty success.
  Availability checks do not read all result bodies, scan logs or run commands.
- Show restores the last explicitly chosen still-eligible reference for that session,
  repeating source/private admission before rendering. If none was chosen, show the
  known detail references in a native chooser within the pane, rather than silently
  selecting the newest result. A remembered title/reference alone is not disclosure
  authority. Failed admission clears unavailable content and reports the reason.
- Conversation entries can each expose one or more named native **Open details**
  links bound to their exact session, originating message/event, item and immutable
  revision. Activating an earlier or later result reveals the same pane and selects
  that exact item, even while another item is open. Duplicate titles and later
  completions cannot retarget a link. Replacement retires old text/Find state and
  fences delayed renders; unavailable items explain the failure without substituting
  the latest result. These are host-resolved references, not arbitrary executable
  links supplied by Markdown, HTML, model prose or log text.
- Opening, closing, resizing, expanding or changing layouts preserves the session's
  unsent input and conversation position. It never changes the voice-question target,
  hides required native interaction controls without a reachable route, or acts as
  an answer/approval. Keyboard and accessible UI support the same operations.
- Keep a bounded, memory-only item binding and reading position per session.
  The exact-reference position includes projection and wrapping; restore them before
  layout and scroll offsets on an explicitly re-admitted reader. No remembered
  presentation state grants source access or retains the hidden body/Find state.
  Switching sessions hides the previous session's content and shows only the newly
  selected session's own still-admitted in-memory view, or an empty/reopen state.
  Selecting a session in the native session list loads its latest conversation page,
  permission level and model ([W3](Decision_Register.md#simplified-session-chat-workbench---2026-11-27));
  other selection routes perform no source read, and restoration needing fresh resolution
  requires explicit Open. No unrelated item is relabelled as the new session's result.
- The session renders questions and complete assistant answers through the native
  Markdown renderer with links and code actions inactive ([W7](Decision_Register.md#simplified-session-chat-workbench---2026-11-27)).
  **Preview** toggles a live, local rendering below the editable Markdown source.
  An empty or whitespace-only draft disables the toggle and hides the preview without changing the draft.
  Only answers omit the brief/detail markers. Drafts, submission, search matches
  and reviews keep the original source. Provisional output remains plain text.
  **+** commits one empty Active "New session" session through the ordinary audited
  create path and opens it in place ([W8](Decision_Register.md#simplified-session-chat-workbench---2026-11-27)).
  The sidebar **+** immediately focuses an editor private to that gesture.
  While creation is pending, this text is not bound to a session, persisted,
  or available to send. After the terminal receipt, the selected row and
  conversation appear together with the creation transaction's initial policy.
  Only that exact, still-present session can take the text. Failure or a changed
  destination leaves it available to copy or discard in the private view;
  closing the view or losing private access clears it. A later list or work
  refresh cannot switch the conversation or replace input. The initial
  permission display does not authorize a send.
  New automatic chats use the first sent prompt's first line, then may use a
  title from the same already-admitted ordinary AI answer. Built-in replies
  require no AI naming call. Manual names and all pre-change sessions remain
  protected; empty/draft text and refused unsent input are not naming triggers.
  Both caption modes and the current list row use the verified metadata receipt.
  The session microphone is push-to-talk, visible only while wake-word listening is
  off ([W6](Decision_Register.md#simplified-session-chat-workbench---2026-11-27)).
  It is also hidden while another input owner is actively listening. A button's
  own active hold or tap capture retains its visible control until release or
  tap-to-stop, including its existing cancellation and privacy boundaries.
  Message-box text starting with `/` or the assistant name runs as a Kora command and
  Kora's reply is retained in that session after the messages sent before it
  ([W9](Decision_Register.md#simplified-session-chat-workbench---2026-11-27)).
- Hiding/closing Details releases its text, Find state and renderer resources, not session work or the
  composer. Reopening repeats current admission. Collapse hides the content area;
  hidden browser views must stop renderer-owned activity or be disposed, not continue
  invisible browsing. Privacy, ownership/source loss, deletion and lock revoke content
  and fence delayed publication under the existing viewer contract.

### Shared document panel - 2026-12-31

This [product-owner decision](Decision_Register.md#one-document-panel-for-session-details-and-customizations---2026-12-31)
restores one shared reading and editing surface for session Details and the
Customizations document view. Both use the same native control and layout; the
owner of each surface supplies its content, authority and actions. The panel adds
no source access, review, approval, copy or save authority of its own.

```text
+------------------------------------------------------------------------+
| Name  [State] [State]                         [Main action]  [...]     |
| ! Required review or recovery banner (only when required)              |
| [file.md] [references/notes.md] [v]                  [Find........ x]  |
|                                                                        |
|   Document text, no box around it                                      |
|                                                                        |
| Save  1,024 of 65,536 bytes          (only while editing / near limit) |
| Ask Kora... (one line; grows as you type; editable items only)         |
+------------------------------------------------------------------------+
```

- **Header.** One line: item name, state labels, at most one main action and a
  **…** menu. Actions that can't currently be used are hidden rather than shown
  disabled. Read-only items show one plain-English line explaining why, with
  **Create Kora adaptation** when the existing adaptation route supports the item.
- **Files.** An optional file list (folders first) and file tabs. Single-file
  items show neither. Multi-file items show file tabs; for editable items, **Add
  file**, **Rename file** and **Remove file** are in the tab menu and **…**. The
  primary file can't be removed or renamed. Selecting a file is not approval.
- **Document.** The text has no surrounding border or box. Wrapping, projection
  (rendered, original text, plain text) and copy choices are in **…**.
- **Find.** Hidden until Ctrl+F, then a bar at the top right of the document.
  Enter, F3 and Shift+F3 move between matches. Ctrl+G opens Go to line in the same
  place. Esc closes whichever bar is open and returns focus to the document; with
  no bar open, Esc keeps each surface's existing meaning. Existing Find limits,
  privacy and retirement rules are unchanged.
- **Save and size.** Save and the byte count appear only while the item is being
  edited, never otherwise, including near the size limit.
- **Banners.** A required review, disclosure confirmation or recovery appears as
  a banner above the document with its own buttons. Optional reviews are in **…**.
  Moving a control into a banner or menu doesn't change who may approve, what the
  review shows, or what is recorded in the audit.
- **Ask Kora.** Hidden for read-only items. For editable items, one Ask Kora box
  at the bottom: a single line that grows as you type. It is the same box when
  the Customizations Details pane is shown, where it sits at the bottom of that
  pane. The existing local disclosure review still comes before any model sees
  the text.
- **Narrow windows.** Below 1000 units the list collapses and Details replaces
  the document. F6 cycles focus through the visible panes in both layouts. In
  Customizations, **← List** beside the title brings back the list and the
  component types; widening the window to 1000 units or more, or closing the
  item, also brings them back, and with nothing selected the list spans the
  window as before.

Customizations uses the panel as its document view. The title-bar panel button
shows or hides a Details pane on the right for the selected item: its source,
registration, reviews and Ask Kora. The pane shows metadata Kora already listed;
showing it reads no file body. Session Details keep their hide-only caption button
(see above). Unsaved drafts, dirty Save/Discard/Cancel, privacy and ownership
retirement, review expiry and exact-source rules are unchanged on both surfaces.

### Expanded captions and two-mode placement

The response/session shell exposes a shared caption row:
Expand or Collapse, Minimize, Maximize/Restore and Close. Maximize/Restore is
disabled in compact mode and enabled in expanded mode. The standard three caption
controls use Avalonia native decoration roles, including maximize hit testing,
and owner-drawn flat glyphs. Collapse has a separate user-control role and uses
the same compact transition as existing navigation. Native Snap menu behavior
still requires installed Windows evidence; headless role assertions do not
establish that the OS displayed the menu.

Both modes participate in the taskbar and support resizing, remembering separate
normal rectangles through the existing placement store. Minimize removes private presenter
eligibility and releases view-owned Details/capture/speech, not conversation
work or unsent input. Explicit show restores the previous non-minimized state.
Close retains the existing last-view unsent-input protection and tray lifetime.
**Escape hides Kora** (`settings.appearance.response-window.escape-hides`) controls otherwise
unhandled Escape: **Never** (default), **Chat window**, **Workbench**, or
**Both**. Never leaves presentation visible. Control-owned Escape closes its
dropdown/menu or performs its existing local action first. Dismiss and an
enabled unhandled Escape hide presentation only; explicit task, question and
grant cancellation/rejection controls retain their own authority. This inline
Settings dropdown uses the shared audited, atomic response-window preference
path and standard reset/copy-ID cog, with no new button or window.

The shared atomic device-local preference store saves independently observed
compact/expanded normal rectangles, render scale, expanded maximized state and the
last compact/expanded mode. Show Kora restores that mode after Close and on the
first admitted show after restart; it does not change startup visibility or
privacy/session admission. Explicit Collapse and specialized navigation still
choose their requested mode. Older placement files retain their geometry and
start in compact mode until a mode is chosen.
Minimized or maximized client dimensions do not replace normal restore bounds.
Restoration revalidates work-area fit without reading session bodies, restarting
capture, replaying work or restoring approval. Legacy X/Y position remains the
fallback when no new placement is saved. Malformed or unavailable saved state
is reported and is not overwritten by a default.
Mode switches restore each mode's own observed position as well as its size,
even before a preference read completes. Fit uses the destination display's
current work area and scaling, not the outgoing mode's monitor or delayed
native window-scaling notification. If that display is disconnected, the
rectangle is fitted onto a connected display.

The production desktop now hosts Settings, embedded Help, exact Permissions,
Audit/Evidence, unified Customizations and Work/Attention as native controls in the same expanded shell. Each view
retains its own source/transaction owner. Native view lifetimes distinguish
visible presentation from activation and expire on hide, detach or minimize;
returning does not revive a captured review. Evidence and Permissions release
private results and cancel their owned reads without changing retained sources
or grants. Fresh Search/Refresh is explicit.

The supporting reader has at most eight exact document descriptors, with only
the selected conversation's tabs shown. Inactive readers release their bodies;
tab selection revalidates the original source rather than selecting a newer result.
Conversation, assistant, observation, answer-context, activity, bounded evidence
and still-current response sources use their authoritative
resolvers. A replaced response cannot be reopened as its replacement. Descriptors
are memory-only and private closure clears labels, references and reading positions.
Work/Attention withdraws its private overview and pending Stop All presentation
on hide/detach/minimize; returning requires explicit Refresh and never renews a
review or confirmation. Its narrow layout stacks the bounded reading panes.

**Sessions** opens [Chat](../src/Kora/SessionInteractionView.axaml). There is no separate management pane. The session list owns creation, naming and lifecycle actions. **More session actions** owns retention, memory, instructions and contextual reviews. **Activity** presents requests, notices, answer reviews and recorded activity. Leaving a review retires its authority without moving the unsent message.

**Attachments** opens the file picker, one-use question review, inspection/removal or cross-session search. **How to reply to this message...** shows draft size alongside [one-message reply choices](../src/Kora/TaskResponseOutputPanel.cs); reviewing is not submitting. The separate Compact surface shows size and output controls inline. The Chat microphone is push-to-talk, not the Compact dictation button.

Collapse retains the selected [Chat window](../src/Kora/ResponseWindow.Sessions.cs), not an independent Chat window. The separate current-interaction surface and the legacy model-action review controls are retired ([window](../src/Kora/ResponseWindow.axaml)).

The [bounded workbench command routes](../src/Kora.Core/Commands/WorkspaceSurfaceCommand.cs) include exact-session conversation history, focused Presence settings, registered MCP metadata and registered-first WorkIQ lookup through typed and activated-voice input. History reads a bounded exact page; Presence scrolls/focuses its existing subsection without writes; MCP lookup does not read endpoints into the editor, connect or invoke a model.

The [prompt-operation regressions](../tests/Kora.Windows.IntegrationTests/AdaptiveInteractionTests.PromptNavigation.cs) exercise typed and activated voice for history, Presence and committed audit. [Registered MCP regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.WorkbenchNavigation.cs) distinguish found/not-found and reread after removal. Broader network discovery remains separately consented and unavailable.

The [native question controls](../src/Kora/QuestionView.axaml) now support inline hosting under an actual response-window owner. The [controller](../src/Kora/QuestionWindowController.cs) and clipboard-answer permission presenter use this shared host; other owner types retain compatibility adapters until their own migrations. Selection never changes the original question, source, revision, expiry or channel.

Hide/minimize withdraws native review acknowledgement, clipboard/voice eligibility and focus lifetime without answering or cancelling the original wait. Return requires an explicit original-question gesture; old focus admission does not revive. Source identities are retained in an expandable diagnostic section rather than the primary question label. Keyboard-readable schemas and explicit Submit/Cancel remain unchanged ([native contracts](../tests/Kora.Windows.IntegrationTests/NativeQuestionWindowContractTests.Inline.cs)).

The [production controller regression](../tests/Kora.Windows.IntegrationTests/PendingQuestionNavigationTests.Inline.cs) completes the original host question without a second native window. Complete question, MCP schema, policy-explanation and clipboard-snapshot reviews use the [supporting native review tabs](../src/Kora/NativeReviewTabsView.cs), separate from generated artifact controls. Hidden or switched review bodies are cleared and review/acceptance acknowledgement is retired.

The supporting pane has at most eight native review entries and rejects another without eviction. **Return to main view** hides the pane; the **Pending reviews** activity rail icon reveals only its headers until an exact review is re-admitted. Narrow layouts use the main reading area with an explicit return path; wide layouts have a native divider ([review regressions](../tests/Kora.Windows.IntegrationTests/NativeReviewTabsTests.cs)).

[Earlier-message selection](../src/Kora/ConversationHistoryView.axaml), [model-history advisory](../src/Kora/ModelHistoryContext/ModelHistoryContextView.axaml) and [mixed-context review](../src/Kora/ReviewedContext/ReviewedContextView.cs) use supporting views from Chat. Native source selection and separate confirmation remain authoritative. Leaving the review clears its private selection and consent without altering independently unsent input or retained messages.

The [bundled package inspector](../src/Kora/CustomizationView.Item.cs) and [shared-profile source inspector](../src/Kora/SharedSkillSourcesView.axaml) now use hosted controls. Their exact source snapshots, bounded metadata navigation and identity Find remain separate from enablement/invocation authority. Hide/minimize clears source bodies and selected targets; shared source reads are cancelled and physically joined, not restored on return ([shared source regressions](../tests/Kora.Windows.IntegrationTests/SkillReviewNavigationTests.SharedWorkbench.cs)).

Shared read-consent withdrawal uses a supporting native review and separate confirmation; selecting or displaying its source never unregisters it. The OS folder picker remains external. Specialist invocation, account and setup surfaces remain part of the unfinished consolidation ([skill inspection contract](Definition_Management.md#delivered-native-skill-metadata-navigation)).

The [dedicated agent-profile editor](../src/Kora/AgentProfileEditorView.cs) also uses the shared workbench and native supporting decision tabs. Complete save preview and final confirmation remain separate; hide/restore does not renew old review authority or discard independent edits ([hosted agent tests](../tests/Kora.Windows.IntegrationTests/AgentProfileHostedEditorTests.cs)).

The [instruction/prompt editor](../src/Kora/CustomizationView.cs) and
[owned-skill editor](../src/Kora/OwnedSkillEditorView.cs) now share that owner as well.
Their comparisons, save/conflict/rename/copy/delete/model decisions and source-preserving
Rebase use supporting reviews; genuine OS file selection remains external.
Unsent editor drafts survive presentation loss, but pending reviews and old native
callbacks do not revive on return ([instruction regressions](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.WorkbenchNavigation.cs),
[skill regressions](../tests/Kora.Windows.IntegrationTests/OwnedSkillAuthoringNativeTests.Workbench.cs)).
The exact already-display-reviewed Instruction Save question remains inline, using its
original native or activated-voice answer channel and the same authoritative writer
([channel regression](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/CustomizationWindowTests.VoiceClarification.cs)).

The [one-shot instruction-use review](../src/Kora/InstructionUseView.cs) and
[required prompt parameter form](../src/Kora/PromptParameterView.cs) also use supporting
tabs. Hidden unconfirmed instruction reviews cannot submit; hiding already confirmed
instruction work does not stop its admitted task or republish its late answer into the old
view ([instruction lifetime](../tests/Kora.Windows.IntegrationTests/InstructionUseHostedTests.cs)).
Leaving prompt preparation instead discards its temporary values, preview and retention
confirmation; fresh explicit preparation is required, with no autosave or target default
([prompt lifetime](../tests/Kora.Windows.IntegrationTests/ArtifactDiscovery/PromptParameterWindowTests.Workbench.cs)).

The [single-agent review](../src/Kora/AgentRunView.cs) and
[two-run surface](../src/Kora/AgentRunSetView.cs) also use supporting tabs, preserving
named/model-recommended source choice, declared reference consent and separate exact
invocation confirmation. Presentation loss retires unconfirmed reviews, not already
admitted execution. Each confirmed run remains owned until it joins; retained answers
stay in their original conversation and do not republish into restored old panels
([single-agent tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AgentWorkbench.cs),
[two-run tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AgentRunSetWorkbench.cs)).

[Named skill](../src/Kora/NamedSkillInvocationView.cs),
[saved owned-skill](../src/Kora/OwnedSkillInvocationView.cs) and
[shared instruction/web/MCP skill](../src/Kora/SharedSkillInvocationView.cs) reviews
also use supporting tabs. Opening an owned use review preserves its authoring
view rather than navigating it away. Original source/channel/target and separate
read/enable/approval/invocation checks remain unchanged; hiding a confirmed task is
not Stop and cannot republish its late private answer on return
([owned/shared regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.OwnedSkillWorkbench.cs),
[shared regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.SharedSkillWorkbench.cs)).

The [observation-workflow editor](../src/Kora/ObservationWorkflowView.cs) is hosted in
the main area, with complete package/Save/discard and independent step decisions in
supporting tabs. A lost review cannot approve an unseen step, disclose a late result
or claim partial success; the draft remains volatile
([full operation regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ObservationWorkflows.cs)).

The [session instruction scope view](../src/Kora/SessionInstructionScopeView.cs) uses
a supporting tab pinned to its original Active session. Presentation loss discards
pending review and physically joins source reads; reopening is fresh. Confirmed
applicability remains with the original session until explicit Stop or domain
revocation ([scope regressions](../tests/Kora.Windows.IntegrationTests/SessionInstructionScopeWorkbenchTests.cs)).

The [retained metadata catalogue](../src/Kora/AttachmentCatalogueView.axaml) uses the
main area, with stacked list/details when narrow. Query preparation and Find remain
metadata-only and read-free; presentation loss retires loaded rows and late reads
([catalogue regressions](../tests/Kora.Windows.IntegrationTests/AttachmentCatalogueWindowTests.Workbench.cs)).
The [exact retained-answer export review](../src/Kora/ExactAnswerExportView.cs) uses a
supporting tab, preserving separate original-UI consent, source revalidation,
destination staging and truthful cancellation/uncertain outcomes. Genuine OS save
selection remains external; an active writer remains owned until joined
([export regressions](../tests/Kora.Windows.IntegrationTests/ExactAnswerExportControllerTests.cs)).

The [shared file/folder/attachment reader](../src/Kora/LocalFilePreviewView.cs) now
uses supporting tabs. Complete metadata and separate capture/persistence/replace/remove
consent, retained source inspection, Find, wrapping, measurements, search, citations
and local answer controls share the actual shell owner; genuine OS pickers remain
external ([hosted retained operation](../tests/Kora.Windows.IntegrationTests/SessionAttachmentWindowTests.Workbench.cs)).
Leaving its presentation clears private source and retires old controls/results.
An ignoring retrieval remains owned until it returns, without late disclosure
([file/folder regressions](../tests/Kora.Windows.IntegrationTests/LocalFileCitationWindowTests.cs)).

The [clipboard snapshot view](../src/Kora/ClipboardPreviewView.cs) and
[knowledge-source management view](../src/Kora/KnowledgeSources/KnowledgeSourcesView.cs)
also use supporting tabs, with original source/consent/channel gates and genuine
folder selection preserved. Clipboard retirement revokes volatile snapshot review;
knowledge-source retirement is not deletion of its independently retained copies.
Actual source/model work joins before disposal and cannot publish a late private
answer ([clipboard regressions](../tests/Kora.Windows.IntegrationTests/ClipboardLiteralFindWindowTests.cs),
[knowledge-source regressions](../tests/Kora.Windows.IntegrationTests/KnowledgeSources/KnowledgeSourceAnswerWindowTests.cs)).

The [exact-name conversation choice](../src/Kora/NamedConversationChoiceView.cs),
[local routing advice](../src/Kora/SessionRouting/SessionRoutingAdviceView.cs) and
[acknowledged destination review](../src/Kora/SessionRouting/SessionRoutingView.cs)
use supporting tabs. They preserve original channels, exact metadata targets and
separate acknowledgment; hidden or switched reviews cannot disclose another history
or submit stale input ([navigation regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.NamedOpening.cs),
[routing regressions](../tests/Kora.Windows.IntegrationTests/SessionRoutingTests.Workbench.cs)).
The [MCP capability-preference editor](../src/Kora/McpCapabilityManagerEditorView.cs)
also uses a supporting tab; draft category/item edits still require complete review
and separate Save and confer no connection, content or execution authority
([preference regressions](../tests/Kora.Windows.IntegrationTests/McpCapabilityManagerTests.cs)).

Private Copilot and Claude sign-in views also use supporting tabs; Copilot shows a GitHub device code and never accepts a pasted token, while Claude uses masked key entry. Both save verified sign-ins in Windows Credential Manager. Hosted final sends have no disclosure tab; they are admitted automatically against current authority ([decision](Decision_Register.md#settings-routed-single-submit-and-automatic-hosted-disclosure---2026-11-27)). No credential enters session content; presentation retirement clears fields while actual authentication work stays owned ([account regressions](../tests/Kora.Windows.IntegrationTests/AccountWorkbenchTests.cs)).
The [handoff view](../src/Kora/ModelHandoffView.axaml) shares that owner, with exact envelope/evidence review, separate context approval and joined dismissal. Context approval grants no hosted send ([SQLite regressions](../tests/Kora.Windows.IntegrationTests/Storage/WindowsSqliteNativeHandoffReviewTests.Workbench.cs)).

Standalone adapters remain for direct compatibility tests. Update checks and
upgrades are part of **Settings > Maintenance** and open no window
([maintenance view](../src/Kora/MaintenanceView.axaml)). Some ordinary
specialist review routes remain outside this increment.
Knowledge sources, instructions and skill packages open from **Customizations**,
and permission grants from the **Permissions** view, not from Settings.
Microphone choice is inline in Settings and opens no window
([decision](Interaction_Fallback.md#delivered-inline-settings-microphone-choice---2026-11-29)).
This increment does not deliver the complete one-interactive-window budget.

### Explicit private workspace recovery

Lock, unknown desktop state and owner loss retire the composed session, compact, response and Details presentations. Successful joined retirement is required before a new explicit **Show Kora**, **Settings** or **Sessions** gesture can release the private presentation hold under current host ownership and authoritative unlocked-session checks ([recovery](../src/Kora.Application/ViewModels/MainViewModel.PrivatePresentation.cs), [native regression](../tests/Kora.Windows.IntegrationTests/DesktopLockRecoveryTests.cs)).

Unlock may restore only independently eligible voice-mode readiness; it does not reopen private windows or replay a denied earlier gesture. Reopened Sessions starts without a selected conversation, private page or unsent input. Select the exact conversation and explicitly Read/Open again to resolve retained content; recovery does not submit input, dispatch a provider or change grants or independent retention ([voice transition](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs), [recovery regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.PrivatePresentation.cs)).

### Session-command log and audit details

Reuse the same pane for bounded read-only log/audit records or query-result pages
explicitly requested through admitted session commands. The command reply can carry
a named detail reference on its own conversation entry; opening it uses the same
exact-target route as an earlier report or later diagram. It never reruns the command,
silently refreshes the query or follows an unbounded live log stream. A fresh query
or next page is an explicit admitted read with its own source/query binding.

The [Evidence contract](#evidence-mode) remains authoritative for retrieval,
pagination, filters, typed fields, source/authority labels, redaction and gaps.
Diagnostics remain observations, audit records retain their typed authoritative
outcomes, and neither is promoted to a conversation instruction or new action.
The pane reuses those owners rather than introducing a second evidence store,
query engine, raw log dump or grant/approval surface. It need not be Markdown when
typed native record presentation is more faithful.

Every result names its actual session/query scope. A session command does not
implicitly broaden to other sessions or the whole diagnostic corpus. Independent
[retention domains](Security_Data_Flows.md#retention-defaults) still apply:
a conversation link cannot preserve expired log bodies, recover deleted session
content from longer-lived audit rows or renew access. Expired/revoked/unavailable
results clear content and show their status; copy/export/model egress retain their
separate admission. The delivered fixed `show session logs` / `show session audit`
routes use existing Evidence queries for the selected session only. Diagnostic logs require original LocalUi admission. Committed session audit and the separately application-wide **show me the audit history** operation allow original native/typed and activated voice through the [shared channel rule](../src/Kora.Core/Diagnostics/EvidenceReadAdmission.cs). No invocation, model, automatic speech or channel relabelling is authorized.

### Delivery boundary

The [shared native reader](../src/Kora/DetailContentView.axaml) is composed into the
[expanded session surface](../src/Kora/SessionInteractionView.axaml) for exact
retained USER, separately retained full ASSISTANT, selected activity and ordinary
current-response details. The conversation/composer stays mounted. Minimum width
is 1040 device-independent units with minimum conversation/Details widths of
320/400; insufficient work area is explicitly unavailable. Hide/Escape releases
private reader/Find state, retains bounded memory-only reading positions and split
size, and permits explicit re-resolution. Show restores an eligible last choice
or presents a native chooser. Current-response details name their own original
source and are explicitly labelled as separate from the selected conversation.

Explicit native/typed/activated **Hide details** reveals the Conversation tab,
scrolls and focuses the exact original/answer link on the currently observed
page, falling back to the conversation when the origin is unavailable.
Ordinary session documents have no separate return action or footer close
button. Only the answer-context inspector and terminal-notice result offer
in-place return to their respective origins when both panes fit. Choosers,
activity, evidence and unrelated current responses do not invent a message
origin. Source/session/private retirement
fences delayed return without source reads, submission, session selection or
authority changes. These are deterministic native regressions, not installed
accessibility or provider qualification.

Completed complex answers expose a brief conversational projection and a native
offer. **Yes, show details** or `show me the detailed results` opens the exact full
answer without another model call; **Not now** declines only that offer. The
complete original answer remains unchanged. Generic prefix-free spoken Yes is
not an added question channel: activated voice uses the explicit details command.
Malformed/unstructured complex answers receive an honest availability notice,
not a fabricated or truncated summary. Ordinary speech caps still apply to the
complete brief response, host warnings and offer.

Session log/audit commands retain at most eight bounded, separately linked
in-memory result pages on the observed session page. Reopening revalidates their
exact source records, never substitutes a fresh query result. The visible evidence
page is also periodically revalidated; changed, removed, unavailable or newly
due source projections retire its displayed text. Session/private changes clear
pages and fence late completions. These HOST entries are not retained ASSISTANT
answers, durable conversation payloads, clipboard grants or a live log stream.
The [production-composed regressions](../tests/Kora.Windows.IntegrationTests/AdaptiveInteractionTests.Details.cs)
exercise same-window exact links, input preservation, source labels and retirement.

The smallest useful increment migrates the existing bounded passive native-text/
Markdown review into this shell, with exact-source fallback and no new producer,
automatic-routing implementation or renderer enablement. Mermaid, static HTML and
live websites use this placement only when their own capability/profile is admitted.
Live sites retain separately labelled native URL/navigation controls and an isolated
browser lifecycle; shared placement grants no Kora bridge, shared credentials or
implicit network/context permission.

The first integrated increment has no detachable content windows. Existing supporting
management and authoritative question/approval surfaces are unchanged. It does not
require migrating every specialized native preview or authoring workspace. Acceptance
is owned by the [information-display gate](Acceptance_Criteria.md#information-display-gate);
deterministic layout/navigation evidence is distinct from renderer enablement and
installed accessibility/display qualification.

## Delivered selected-conversation lexical search — 2026-10-13

Sessions and compact conversation share the selected session's bounded chronological conversation search and immutable message details. The [ordinary-search correction](https://github.com/roryprimrose/Kora/pull/428) preserves inclusive submitted-date bounds and meaningful observed task-state choices without restoring raw task/request IDs, sequence/count, generation or revision-range controls.

Explicit Search/Next uses current private/source admission and a query-bound continuation. Edits revoke results without reading, replacing unsent input, answering a question, resuming work or renewing activity ([conversation search](../src/Kora/SessionsViewModel.ConversationSearch.cs)).

Retained USER, optional ASSISTANT and typed HOST outcomes remain distinct inert data. Navigation to Details revalidates the original retained record; results are never promoted to instructions, approvals or execution.

## Delivered exact-session native composer — 2026-10-12

The [conversation owner](Interaction_And_Sessions.md#delivered-exact-session-conversationcomposer-foundation--2026-10-12) uses one in-memory unsent buffer per conversation, shared by Workbench and Chat window. Switching topics preserves the independent buffers without Save/Discard prompts.

Done retires the old controls and keeps ordinary unsent input hidden with that exact conversation. Restore makes it editable again in both views. Neither action sends the text, replaces unrelated buffers or restores approvals. Deletion and privacy/ownership retirement remain separate from [Done and Restore](Decision_Register.md#keep-unsent-text-through-done-and-restore---2026-12-27).

Worker-thread lifecycle notifications complete exact-source retirement on the native dispatcher before the mutation call returns. The shared window remains available for fresh admitted inspection; stale selected controls cannot execute ([native regression](../tests/Kora.Windows.IntegrationTests/SessionsWorkWindowTests.cs)).

Explicit discard requires confirmation. Voluntary last-view/application close saves unsent text privately, including text carried into Done, and asks to discard only text it cannot save. There is no separate draft-management surface ([buffers](../src/Kora/SessionsViewModel.Unsent.cs), [shutdown guard](../src/Kora/ConversationShutdownGuard.cs)).

Submission is a new admitted original-user turn, not a draft save, replay or grant. History reads do not implicitly read legacy saved text or start providers. Mandatory privacy/ownership/OS retirement and resource-quiescence rules remain independent.

## Delivered explicit expanded-prompt submission — 2026-10-13
The existing native required-input prompt window now also offers a distinct exact-session retention review. Refresh/Next navigates admitted bounded metadata, with no default selection. Separate native confirmation shows full expanded USER text and exact target/source observations; only that confirmed body enters the existing conversation authority.
This does not switch the Sessions window, voice focus, attention target or current composer, nor save/clear any existing draft. Review loses validity on edits, source/use/private/owner/target changes or focus loss. Known receipt retires the form; unconfirmed submission is held for conversation/task inspection, never retry. Preview and old Use remain ephemeral and generation stays unavailable.

## Product Goal and Ownership

Kora is a concurrent work-session application with voice, mouse, and keyboard interaction, not a single linear conversation with a transient answer popup.
The Chat window stays simple, but is a view into a durable selected session.
The larger **Sessions workspace contains the session list beside the selected session's full conversation**.
The [integrated content pane](#integrated-session-content-pane---2026-10-25) supports deeper result/script review without losing the conversation or current question; existing bounded Details windows remain delivered behavior until migrated.
This document owns cross-window layout/navigation; the interaction contract owns lifecycle, routing, concurrency, and typed question semantics.
Security controls constrain these workflows; they are not a substitute for designing the workflows.

Voice-only, UI-only, and mixed operation use the same services and retained state, subject to explicit call-origin/secure-workflow exceptions.
Every session/task/question/artifact control names its actual target; ambient animation, window focus, and selected session never supply execution authority.

The shared local-file inspection window provides [current-source literal Find](File_And_Folder_Ingestion.md#delivered-native-current-source-literal-find---2026-10-12). First/Next/Previous focus one inert exact match in that private window, never activate another window or retarget session/work/question/voice authority.

The [activated Literal Find grammar](../src/Kora.Core/Context/LiteralFindVoiceCommand.cs) uses one focused, visible, current native target: clipboard, displayed file, Details, owned buffer or comparison pane. Activity history is not a Find target. The same native host owns reveal; no cross-host registry or hidden-source search is added. Content-free readback precedes application; missing/ambiguous targets refuse, with no literal or match in history, transcript, audit payloads, diagnostics, model input or speech ([host route](../src/Kora.Application/ViewModels/MainViewModel.LiteralFindVoice.cs)).

Captured-folder selection and citation navigation clear the old Find subject/query. Retained Done files stay historical and passively revalidated.

### Exact selected-session provider review

The Chat model picker saves the selected conversation's model. A [one-message model command](Model_Providers_Memory_And_Knowledge.md#readable-request-only-model-selection) or [copy command](User_Configuration.md#exact-sparse-copy-between-sessions) has its own review and separate confirmation, not a picker action. Stale input never saves or retargets a review.

Individual reset commands restore one field from the chat's starting choices; resetting the whole session profile reviews replacing those choices with the current new-chat settings and clearing all four overrides. The same [exact typed/current-name activated service](Model_Providers_Memory_And_Knowledge.md#session-overrides-and-effective-resolution) owns commits. No selection means select a session, never app fallback.

The independent model/reasoning/context pickers change only one sparse field from the current effective tuple; reasoning/context options come from the effective model, not the separate complete-profile draft. Review displays the field, old/new whole effective tuple, sparse changes and revisions. Missing/incompatible tuples require complete-profile recovery; picker changes invalidate native confirmation and cancel writes nothing.

Production supplies no models, so model-dependent save controls are unavailable. Desired service selection remains unresolved and cannot authenticate, dispatch, increase an envelope or reroute the buffered local reasoner. Headless controls/private-store assertions do not qualify native hardware/accessibility/provider installation.

### Composer model picker - proposed 2026-12-04

Status: the chip, grouped popup, search, badges, detail view and direct pick are
implemented ([chip owner](../src/Kora/SessionsViewModel.ChatChoices.cs)).
**Pinned**/**Other** sections, pin toggles and Settings reuse are implemented
through the [shared picker rows](../src/Kora/Controls/ModelPickerList.axaml)
(MS4); the Sessions provider-override panel still uses its review combo boxes.
In a session restricted to on-device models, online groups stay listed with
disabled rows marked **Unavailable** and the reason in the group status and each
row's accessible name (implemented 2026-12-05). The
[provider contract](Model_Providers_Memory_And_Knowledge.md#per-provider-model-selection-increment---2026-12-04)
owns fields, direct-pick fences and unavailable reasons. This section owns
layout.

**Chip.** The [composer](../src/Kora/SessionInteractionView.axaml) bottom row
gains a model chip beside the permission chip on every named-session composer,
shared by Sessions and the compact surface. Its label is
`Service · Model · Effort`, for example **Claude · Sonnet 5.5 · High**. Context
size appears in the tooltip and detail view. Starting values are marked
"saved for this chat" in the tooltip. An unavailable effective profile shows a
warning glyph and **Unavailable**, and the accessible name includes the reason.
Auto-route shows no chip.

**Popup.** Opening the chip shows:

The popup reads the shared cached model list immediately; opening it never
fetches models or waits for background discovery. Initial loading is labelled
separately. Periodic refresh retains rows, search, focus and the current choice,
with an explicit failure message when a check fails. Expired or revoked rows
cannot be chosen.

- a search box that filters labels and IDs across all services locally, with no
  network request;
- service groups in fixed order Local, Copilot, Claude, each headed by
  account state (signed in, **Sign in**, or the unavailable reason with its
  recovery button) and a **Starting model** row naming that provider's saved model for this chat;
- within each group, **Pinned** then a collapsible **Other models (n)**. Each
  row shows label, badges (catalogue notice such as **Retiring**, cost
  multiplier such as **3×** or **0.33×**, **Starting model**, **Current**, **Online**
  or **On this device**), a pin toggle and a details chevron;
- **Reset pinned models** only when the saved pins cannot be read. There is no
  general action footer. Manual provider refresh is in **Settings > Models**.

Groups whose service is unavailable show the reason and recovery, never
invented rows. **Sign in** opens the existing native sign-in window.

**Detail view.** The chevron opens a detail view for one model: **Effort
level** lists exactly the advertised reasoning options with adapter labels (for
example Low, Medium, High, Extra High, Max); **Context size** lists exact
advertised options with token counts (for example 272K, 1M). A provider-managed
control is shown as fixed text. **Apply** stays unavailable until each control
whose current value is unsupported has an explicit choice. **Back** returns
without effect.

**Apply.** A row activation or detail-view **Apply** commits directly. Choosing an
online model also supplies this exact chat's processing decision for eligible
earlier USER messages, including messages previously processed locally;
local/unknown-source ASSISTANT answers and protected sources remain excluded.
No second confirmation, new window, automatic send or app-default mutation is
introduced; stale or withdrawn choices cannot apply. The chip updates from the
committed readback, not optimistically. Failure, drift or a held outcome keeps
the popup open with the reason. A running turn keeps its own response provenance.

**Keyboard and screen readers.** The popup is a grouped list with group
headings. Typing goes to search; Up/Down move; Enter applies; Right or the
chevron opens details; Escape closes without effect. A polite live region
announces the applied tuple or the failure reason.

**Shared control.** Settings > Models > **For new chats** uses an inline
provider selector, then a picker scoped to its confirmed provider. Switching
providers restores each provider's own model, options and **Pinned** rows.
The old **Default model** name and `settings.models.default-model` resolve to
the new group; public setting IDs are unchanged. Chat lists all eligible
models across providers, not only pins or the provider selected in Settings.
The Models overview shows enabled, connected services and
recovery for the saved default. GitHub Copilot, Claude and Ollama
remain discoverable as subsections even when unused. Each service shows its
own setup, availability, models and applicable limits. Settings rows are flat and
borderless, with a compact pin icon in a keyboard-accessible target at least
24 pixels square. These styles do not change the chat picker.

Browsing, search, pinning and cached publication never select a service or
save model settings. An explicit provider selection saves just that selection.
Only a model from that provider can change its tuple; missing required options
stay inline with no model write until complete. **For new chats** follows
confirmed readback. Existing chats keep their starting choices until an explicit
reset; opening a chat never picks the first available model. Unavailable saved choices stay
visible. Canonical field review, reset and suggestion routes are unchanged.
The separate new-session mode dropdown prepares its local static choices
while Models is shown; it grants no model, account or processing authority.
Pins remain shared with the Sessions and chat surfaces.

### Delivered Authoritative Sessions Work Surface - 2026-10-09

[Activity in Chat](../src/Kora/SessionInteractionView.axaml) observes an exact session's retained tasks, questions and queue receipts through the same [workspace service](../src/Kora.Application/Hosting/SessionWorkspaceService.cs) and validated private snapshot used by exact status commands. `open all work` selects its requests view, not a global snapshot.

New diagnostic enqueue/dispatch, prerequisite, reorder/replacement plans and fixed-read configuration controls are removed. Internal scheduler policy, stored identities/revisions/deadlines, audit and recovery are preserved; existing pending work can still be inspected and cancelled through its original host gate ([compatibility](Work_Management.md#delivered-deterministic-local-version-queue)).

Selected-subset cancellation retains exact current-run membership, complete review and separate atomic confirmation. It does not terminate running effects, replay work, retarget dependents, erase history or turn Unknown into success. Browsing status is not execution authority, meaningful activity or a voice/question target.

### Delivered Session Memory Scope Metadata Filter - 2026-10-15

Historical behavior of the retired pane follows. The [current memory view](../src/Kora/ChatMemoryView.axaml) uses conversation and Windows-account scopes instead. The original surface exposed exact GUID plus
**Scope**, **Review** and **Retention** metadata filters over its already-loaded
bounded snapshot. Each enum starts with visibly selected **Any**; all predicates
are AND. The 2026-10-16 exact scope identity GUID field (empty for Any) and inclusive
revision/created-time ranges compose with those predicates. Scope kind/identity
are row metadata, not permission, ownership, scope or provider authority.
The identity field has an explicit automation name and keyboard focus; Escape
clears every filter in place, while Clear returns focus to the memory ID field.
Edits retire selection,
inspection, draft and pending callbacks without reads; explicit **List** alone
refreshes the source. Undefined filters or malformed row metadata show no results
and explicit recovery, not a partial list. See the
[memory filter contract](Model_Providers_Memory_And_Knowledge.md#delivered-native-content-free-session-memory-filters---2026-10-14).
Headless keyboard/focus and automation checks are not installed accessibility qualification.

The 2026-10-16 extension exposes inclusive revision minimum/maximum and Created
From/Until UTC text fields, each empty for Any, with keyboard focus and explicit
automation names. Revisions are positive decimal Int64 values; Created input uses
`yyyy-MM-ddTHH:mm:ss.fffffff+00:00`. Equal endpoints are included; reversed or
malformed ranges show validation recovery and no rows. All predicates compose
with AND over the same frozen snapshot. Clear or Escape in any text filter clears
all bounds without I/O. Edits still retire inspection, draft, selection, mutation
readiness and pending callbacks, even when a row remains visible. No permission,
provider, memory-content or mutation authority is added.

### Delivered Retained Session Attachment Catalogue - 2026-10-11

The [attachment owner](File_And_Folder_Ingestion.md#delivered-retained-attachment-metadata-catalogue---2026-10-11) defines the retained native catalogue and exact source/copy disclosure boundaries. Browse/lifecycle/type/status/byte filtering and selected metadata Find remain; engineering identity/digest/generation-range query controls do not.

This surface is metadata observation, not original-file access, retained-byte integrity proof, execution, model context or egress consent. Actual Inspect repeats the existing private/source checks.

### Delivered Bounded Passive All Work / Attention Overview - 2026-10-11

The separate Work/Attention panel, standalone window and panel-only controls are
retired. The independently consumed [query service](../src/Kora.Application/Hosting/SessionWorkspaceService.WorkOverview.cs)
keeps full source validation, bounds, omissions and truthful unavailable status.
Sessions retains selected task/queue inspection and reviewed **Stop all work**.

Compact and expanded conversations reuse the live session request indicator.
Questions and permission requests in other sessions take priority over completed
reply/failure notices; their existing session badges remain. **Open next
conversation** and explicit typed/current-name-activated **open next request**
capture an exact original live target and repeat private/control/lifetime checks
through asynchronous lookup. They never substitute another request after
retirement, answer/approve, resume work, start audio or speak private prompt
details. Each session keeps its own unsent text. The original question owns full
review, authentication, spoken readback and input-channel restrictions.

### Delivered Native Exact-Session Retention Controls - 2026-10-10

Session search does not provide an ID-based retention action. The separate exact-address retention commands and selected-conversation review do not create implicit resume authority. Removed/purged observations are nonmutable.

**How long to keep this conversation** shows the check time, last use, archive date and deletion date in local time. It explains active holds and distinguishes removal with unconfirmed content deletion from completed deletion. Reading these dates is passive. **Keep this conversation** / **Use normal retention** first stage an exact ID/generation/state/audit-revision preview; **Confirm change** is a separate native action. Selection changes and close discard the preview.

Ordinary policy uses the displayed original due dates, never resets inactivity, and warns about soon/already-due background archive/delete. The session hold is explicitly not an operation grant, consent, memory, recall or execution. Observed work holds and unobserved copy/maintenance availability are distinguished. Stale/removed/purged, ownership/privacy/call changes and uncertain audit/commit/readback require fresh durable inspection, not blind checkbox-save or false rollback.

Browsing no longer invokes cleanup. Confirmed policy, copy inventory, due-candidate holds and source revisions remain read-time fail-closed checks; eligible due ordinary content waits for private background maintenance. See the [retention contract](Interaction_And_Sessions.md#r12-native-exact-session-retention-controls---2026-10-10) and [native/headless tests](../tests/Kora.Windows.IntegrationTests/SessionsRetentionViewModelTests.cs). No model, typed/voice mutation, apply-now or installed-native qualification is added.

### Delivered Passive Session-List Metadata Navigation - 2026-10-10

The [metadata service](../src/Kora.Application/Hosting/SessionWorkspaceService.ListSearch.cs) supports bounded browsing and exact source validation. These are internal operations, not selectable search modes. Duplicate names remain separate conversations; names never select action or approval authority.

Internal generation, name validation, current selection/source revision and authenticated continuation checks remain unchanged. The [live search field](Interaction_And_Sessions.md#cross-conversation-content-search-and-exact-match-navigation) retires stale results on edit without implicit selection.

Finite scanned/nonmatching/omitted counts remain truthful. Every candidate is validated, including excluded rows; zero matches with Next are not an exhaustive absence claim. Exact navigation preserves per-session unsent input and revalidates privacy/ownership/source.

### Delivered Passive Details Boundary

Receipt-history search has five separately labelled native choices with explicit
**Any**: receipt kind, task state, decision, question status and answer channel.
They narrow only the older exact-session interaction receipts, not adjacent
conversation, session-list or Evidence searches. All selected values AND-compose
with the lexical OR query. Missing metadata is not an exact match. Editing any
choice performs no read and retires old receipt selection/details/continuation;
Search is explicit. Clear and query-field Escape restore every choice to Any
and retain query focus. Source/private/subject changes and closure clear these
volatile values and fence late callbacks. Accessible names distinguish each
historical field from current identity, approval, question or task authority.
The [receipt contract](Interaction_And_Sessions.md#delivered-passive-exact-session-lexical-history-search---2026-10-09)
owns admission, digest, bounds and passive-only semantics; deterministic headless
checks do not claim installed-native accessibility qualification.

The [passive lexical increment](Interaction_And_Sessions.md#delivered-passive-exact-session-lexical-history-search---2026-10-09) originally exposed search beside a history ID. The [current Activity controls](../src/Kora/SessionInteractionView.axaml) use **Read activity**, **Find in activity**, **More activity** and **Selected activity details**. Searching does not retarget selected work or pending questions. Complete 64 KiB results and explicit scanned/gap/omitted counts distinguish an empty bounded page from an exhausted snapshot.

[Activity rows](../src/Kora/ActivityRowText.cs) present each recorded entry as a plain-English title (for example **Request failed**, **Question answered** or **Missing activity**) and its stable entry number. The title and any missing-text note come only from the entry's recorded kind, outcome and availability; history entries have no timestamp, so rows show none. Requests and decisions never record text, so their metadata-only state needs no note; gap, removed, too-large and earlier-unavailable states always say so and never imply success or fill in content. Each row's accessible name is that title, note and entry number only, never retained question/answer text or object dumps. Routine reading actions sit together; **Stop all work...** (every conversation) and **Stop work and delete this conversation...** sit in a separate group below them, each naming its scope and that a review comes first. Single-item actions stay with the selected activity or request.

The [selected-session receipt increment](Information_Display.md#delivered-immutable-selected-session-receipt-details---2026-10-09)
now composes this same viewer with the Sessions history page. Select a listed
receipt and explicitly open its immutable details; the exact history subject
must match the selected session. Fresh resolution uses authoritative retained
records only. The list shows sequence/kind/availability/exact event ID; native
chrome and read-only source expose receipt provenance without replacing work,
pending questions or their separately bound controls. Private copy retains
explicit disclosure confirmation. Owned session details retire before native
logical disposition and inventoried retention deletion. General artifact/
response/script bodies remain unavailable, not substituted from volatile
file/skill/lexical sources. No new rendering or persistence pipeline exists.

Documentation reads embedded pages directly without navigating to Sessions or
opening a second reader. A separate native Details window is bound to one host-admitted immutable
item/revision/digest, with trusted provenance and sensitivity outside its
content viewport. Rendered/Source, native search and exact-source Unicode
copy are passive controls. Reopening activates the exact reference's window;
a new revision never silently refreshes an existing viewer. At most eight
viewers are open.

The [delivered profile](Information_Display.md#delivered-native-profile---2026-10-06)
owns byte/block/node/nesting bounds and unsupported/error fallback.
The guide and grant document reuse that native pipeline. These viewers inherit
the shared theme, introduce no animation/topmost preference, and clear their
private content/selection on privacy closure. Closing one only releases its
presentation; it never delegates to response Dismiss, task cancellation,
session Done/delete or approval. Reading/search/copy do not call meaningful
session-activity notification.

The exact selected-session history receipt route above remains separate from
the guide and compact response History. The typed finalized-response handoff exists, but its
durable resolver, native response dispatch, shared question/offer targeting and
general artifact integration remain separately owned and uncomposed. Rich clipboard,
HTML, diagrams, source/diff language highlighting and export are not delivered.
Native visual/accessibility/DPI/multimonitor observations remain pending
separate approval.

## Window and Surface Map

### Delivered Bounded Question Window

The Settings > Readiness > Question diagnostics entry points were removed on 2026-12-02: they were a test hook with no user value. The local-version card has no product entry point and remains the native question window's contract-test fixture. Its return route restores the dismissed original current-run local-version window only while its host-owned original wait remains live. Close/Escape clears native controls, unsaved input and review, but does not submit, cancel or end that wait. The committed draft/current revision may return; there is no affirmative default.

Already-open exact presentation activates, independently of Sessions selection and voice/approval focus.

The original five-minute expiry continues without a window; return extends neither it nor meaningful activity. Exact task/wait/key/generation, live ownership/privacy and audited review must still agree. Expiry, cancellation, completion/Unknown, changed authority, storage/audit failure, closure or disposal removes eligibility and releases the host await/timers.

After restart, retained metadata is read-only **Unavailable** recovery with a fresh-request instruction, never old-task rehydration. No general question/approval composer or installed-native qualification is claimed.

The [synchronized terminal boundary](Interaction_Fallback.md#synchronized-native-terminal-publication---2026-10-12) keeps committed cancellation and original completion coherent without holding notifications under a lock. Later withdrawal still clears private controls after a receipt; late restore cannot undo withdrawal or a newer dismissal. Existing five-minute expiry, exact approval review and pre-dispatch privacy/source checks are unchanged.

Reviewing the local version opens one owned, non-topmost
window for the original durable local-version request. Opening another while
it is pending activates that same target, not the foreground session. The
window has explicit identity/generation/revision/expiry and purpose/source
chrome, labelled radio/check/text inputs, visible bounds, status/recovery, and
separate Review exact record, Save draft, Submit, Cancel question and Close.
Native tab order, labelled controls, polite status announcements and Escape
closure are contract-tested; actual assistive-technology acceptance is open.
Single/multiple/text use the shared component; the single-choice version
query has no shipped entry point.

Exact-record review reuses the bounded native plain-text renderer, with no
browser, resources, active content or automatic clipboard paths. Approval
chrome stays outside that reader. A rendered review must match the complete
host snapshot before approval becomes enabled. Reading and activation do not
approve, consume a grant, execute, mark Done or supply session authority.
Committed draft revisions invalidate previous review; revisiting or answering
a stale target disables it rather than silently following a newer revision.
Privacy/ownership loss clears private controls; timer/events are detached on
close. Presenter closure and durable question cancellation remain distinct.
The [interaction boundary](Interaction_Fallback.md#delivered-bounded-native-question---2026-10-07)
owns the exact service checks, audit outcomes and no-replay recovery limits.

These are UI roles, not a requirement to open every window or one window for every running session.
Shared native question/approval components can be hosted in compact or workspace views without creating separate copies of the underlying interaction.

| Surface | Primary content and controls | Relationship to session/work |
|---|---|---|
| Tray and ambient Presence | Tray: input status, Show Kora, Work in progress, New session, Sessions, Customizations, Disable listening, Settings, Help, Exit. Presence: actual listening/activity/attention | Tray has no Stop speaking, microphone choice or specialist inspector shortcuts; Presence is optional presentation, not the work registry ([tray](../src/Kora/SystemTrayController.cs)) |
| Compact session interaction | Selected session identity/state, concise latest interaction, pending native cards, Details/History, session switcher, typed composer | One lightweight selected-session view; showing/hiding/pinning never stops work or marks Done |
| Sessions workspace | Active/Done session list and search beside full selected conversation; per-session work/queue, questions, history, Evidence mode, and management controls | Primary multi-session and retained-evidence UI; responsive while independent sessions run |
| Detail/artifact viewer | Exact answer, Markdown/static HTML, citations, script/diff source, provenance/revision; search/copy/export/source controls | Bound to an immutable session/artifact reference; stays on that item when workspace selection changes |
| Skills management and review | Source-qualified skill catalogue, metadata/capabilities/dependencies, immutable revision/file tree, rendered instructions and exact source/diff tabs, enablement state | Purpose-built management surface; file content reuses passive detail renderers, while save/enable/test/revision actions stay native and revision-bound |
| Instruction management and editing | Source-qualified Kora/profile instruction catalogue, metadata, rendered content, exact source/diff, dirty/conflict state, voice/typed refinement, Save and applicability review | Reuses the skill authoring workspace without its package tree, fixtures, dependency tests, or skill capability-enablement controls; profile writes remain exact-file, identity/base-digest-bound native operations and changed guidance is not automatically applied |
| Permissions and Approvals | Native grant inventory by scope/applicability; inspect, request/edit/remove, linked use evidence | Global inventory with exact session/operation references; not deleted with a conversation's perpetual grants |
| Settings and setup/recovery | Typed preferences, output/call modes, retention/concurrency, devices/providers/readiness, consent and recovery | Shared application state; optional session scope is explicit; usable without voice/model |
| Documentation | Trusted embedded guide, help, feature availability | Existing guide stays distinct from generated conversation/artifact content |
| Optional speech text / isolated web viewer | Current eligible speech caption or explicitly requested supported web content | Independent adjuncts; neither replaces compact/workspace nor owns approvals |

Use existing single-instance settings/guide behavior and activate an existing surface rather than opening duplicate copies.
The default conversation experience has one Sessions workspace and one Chat window sharing selection.
Opening a retained detail activates the viewer for that reference; multiple explicit detail views may compare items, with distinct session/item titles and no composer or approval authority.
Do not open a new chat window automatically for each concurrent task.

Share passive content presenters, provenance headers, source tabs, search, copy,
and accessible renderer status across detail, documentation, skill review, and
evidence detail. Do not force their surrounding workflows into one generic
window: Sessions owns routing/lifecycle/queues, Skills owns revision/file-set
selection and save/enable state, and Permissions owns grant validation and
mutation. Rendered Markdown/HTML can explain those records but cannot provide
their authoritative buttons, forms, selection, or dirty state.

The delivered owned Instruction/Prompt editor adds per-kind metadata search and observed-use filters beside its existing native controls, not a new window or the planned full source/file-tree surface.
Digest/revision/observed-time query widgets are removed; those admitted values remain displayed and internally validated. Name/identity mode and observed use-state edits retire stale selection/details/page/Next and review callbacks without reads or replacing the open draft ([current controls](../docs/instruction-editor.md#search-observed-owned-metadata)).
List/Refresh reconciles the existing bounded source pipeline; query/filter/Next only projects its admitted immutable owned metadata snapshot. Complete labels/details are bounded to 64 KiB UTF-8 with explicit omissions and Next when needed.
Selection alone never opens another file, grants use or retargets an unsaved draft. Inspect revalidates the original kind/filename/digest/native revision and catalogue/private epoch. Stale choices require Refresh/reselection; failed reload clears availability, while the original/draft remains subject to existing privacy guards.
Private closure clears query/rows/selection/editor text and suppresses late publication. Keyboard-native controls and current exact List/Inspect commands share the editor; broader profile editing, source filters and accessibility/installed qualification remain deferred. See [owned inventory controls](../docs/instruction-editor.md#search-observed-owned-metadata).

The same editor has a separate native-only **Displayed owned buffer Find** toolbar: Ctrl+F, first/next/previous/clear, exact case-sensitive bounded literals, complete nonoverlapping count/ordinal and no wrap.
It selects only the exact occurrence in the existing displayed source control, including dirty drafts; metadata inventory selection and source editing/undo/accessibility stay native.
Buffer, chosen identity, loading and private/control lifetime changes retire matches and callbacks; focus failure reports recovery rather than a match.
No disk/discovery, mutation, validation, use or clipboard authority is added. See the [owning definition contract](Definition_Management.md) and [native buffer workflow](../docs/instruction-editor.md#find-in-the-displayed-owned-buffer).

The owned Instruction/Prompt editor's explicit **Compare** opens only a Close-only passive native viewer: frozen inspected baseline beside exact current memory draft, or labelled missing/new baseline. Raw source and separately labelled prepared-Save validation are distinct. Identity/input/source/private changes withdraw and clear it; it has no mutation, consent, copy/export or use-review authority. See [Compare source presentation](../docs/instruction-editor.md#compare-the-open-draft-without-saving); this is not the planned full profile/diff workspace or installed/accessibility qualification.

## Compact Session Interaction

### Delivered compact selected-session projection

The explicit [native compact surface](../src/Kora/CompactSessionWindow.axaml) shares one selected session and memory composer with Sessions.
No target is chosen on open. Explicit Read/Next uses admitted conversation pages; stored USER text and typed HOST outcomes never become assistant output. Metadata catalogue navigation still imports no body.

The [shared presentation owner](../src/Kora/SessionsPresentationOwner.cs) preserves the surviving view, serializes dirty decisions, and releases timers/events only when the presentation is revoked or its last view closes.
Switching sessions preserves each independent buffer without a discard prompt. Closing the last conversation view or exiting normally saves unsent conversation text privately. Private/source retirement releases both views' volatile text and fences callbacks ([shared input](../src/Kora/SessionsViewModel.Unsent.cs)).

The [shared controller](../src/Kora/SessionsWindowController.cs) keeps single-instance activation and exact navigation. Workspace provider/routine-quiet visibility remains workspace-owned.
Standalone question/approval/voice and legacy response presenters are unchanged. No per-task automatic popup, generation, relatedness, global/voice auto-routing, model context or new storage representation is added.

Maintained [shared-view tests](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.Compact.cs) and [controller tests](../tests/Kora.Windows.IntegrationTests/CompactSessionControllerTests.cs) cover this bounded projection, not full coordinated R14, installed accessibility, provider/hardware, physical-storage or STOP qualification.

### Workspace surface command evidence

The [typed navigation grammar](../src/Kora.Core/Commands/WorkspaceSurfaceCommand.cs) owns exact routes to existing surfaces, including adaptive Sessions and presented-page selection.
The [application event](../src/Kora.Application/ViewModels/MainViewModel.WorkspaceSurfaces.cs) precedes pending-answer routing and carries original admission; the [native adapter](../src/Kora/WorkspaceSurfaceCommandController.cs) rechecks epochs and compact presentation/selection before invoking the same composed controllers.
It uses a linked, content-free presentation activity, not model/session authority.

[Grammar tests](../tests/Kora.Core.UnitTests/Commands/WorkspaceSurfaceCommandTests.cs) cover exact/current-name routes, conflicts and malformed reserved input.
[Application tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.WorkspaceSurfaces.cs) cover recognition phrases, unavailable composition, busy input, pending-decision buffers and epoch retirement.
[Headless controller tests](../tests/Kora.Windows.IntegrationTests/WorkspaceSurfaceCommandControllerTests.cs) cover singleton reuse, shared dirty memory, inert opening, Done authority and queued source/ownership/closure/disposal.

Only consumed implementation contracts and deterministic fixtures are required. Model navigation remains unavailable: no bootstrap or six-read-only-descriptor expansion. No native-installed, hardware, provider, acoustic or containment qualification is claimed.
[Commands](../docs/commands.md#open-existing-workspace-surfaces) and [windows](../docs/sessions-window.md#workspace-surface-navigation) own user syntax and recovery.

### Compact layout illustration

Illustrative layout, not pixel dimensions or final styling:

```text
+-------------------------------------------------------+
| Kora | Session: Deployment notes v | Running | Sessions |
| Voice: listening          2 running / 1 needs attention |
|-------------------------------------------------------|
| Latest interaction / concise summary                  |
| "The draft is ready; the full result includes a table." |
| [Open details] [History]  Task: Prepare release notes   |
|-------------------------------------------------------|
| Question 1 of 2 - Choose destinations                 |
| [x] Team wiki     [ ] Email     [x] Release page        |
| [Add another answer...]                                |
| [Review answer] [Submit] [Cancel question]              |
|-------------------------------------------------------|
| Message Deployment notes...                   [Send]   |
| [New session] [Switch] [Work status] [Stop speaking]    |
+-------------------------------------------------------+
```

The session picker lists a bounded recent/active set plus All sessions; it is not an opaque task queue.
The checkmarks above illustrate a user-edited draft, not preselected consequential answers.
The header clearly distinguishes lifecycle, actual work state, listening/output state, and aggregate attention.
The latest response is concise, with retained full content behind a native Open
details action when the host presentation policy recommends detail; do not
stuff the entire transcript into this window. The action identifies and opens
the exact immutable item/revision, not whichever response is newest when it is
clicked. In a hands-free request, the same item can own one host question
asking whether to open it, without turning generated content into a control.
Question/approval cards have a dedicated interaction region that ordinary streaming/progress cannot overwrite.
Multiple pending cards expose count and explicit Next/Previous or a list, retaining each draft separately.
No presented approval or edited question disappears under the ordinary feedback auto-hide timer.
Unanswered/unseen items remain accessible through the workspace/attention entry even if the user explicitly hides the Chat window.
The composer always names its session; New session is separate from sending to the selected session.
Tray **New session** opens one fresh Chat. **Show Kora** still restores the existing presentation.
Explicit New session bypasses relatedness matching; a named-session composer never silently auto-routes elsewhere.
Unsent text and answer drafts belong to their session/question, not one global text box; switching away preserves them and switching back restores them.
Clear the composer only after the host has durably accepted the input; persistence/admission failure leaves the draft recoverable with an error.
Question/definition editing drafts retain their own explicit contracts. Existing legacy conversation text is read-only recoverable under retention; it is not new autosave or submission authority ([conversation compatibility](Interaction_And_Sessions.md#conversation-input-realignment)).

## Sessions Workspace

```text
+-------------------------+----------------------------------------+
| Sessions       [+ New]  | Deployment notes | Active | Running    |
| [Search sessions...]    | [Rename] [Done] [Delete...] [Details]   |
| Active | Done | All     | Voice answer target: named question    |
|-------------------------+----------------------------------------|
| > Deployment notes      | Full conversation and event timeline   |
|   Running | 1 question  | You: Prepare a release-note draft...   |
|   Repository cleanup    | Kora: Plan and source references...    |
|   Running | 2 updates   | Task: source read completed [Evidence] |
|   Budget analysis       | Kora: concise result [Expand]          |
|   Waiting for approval  | Question / approval card with controls |
|   Old investigation     | Accepted answer / action receipt...    |
|   Done | deletion due   |----------------------------------------|
|-------------------------| Session work: running task + queue     |
| 2/2 execution slots     | [Status] [Pause dispatch] [Cancel...]  |
| [Open next request]     |----------------------------------------|
| [Settings] [Grants]     | Message Deployment notes...     [Send] |
+-------------------------+----------------------------------------+
```

### Session List

Active rows keep their contextual **Mark done** tick. Done rows reserve
trailing space for **Restore session**, then **Delete session**, visible on
hover or keyboard focus without moving text. Mark done and Restore act on the
exact eligible row in one gesture without opening a different conversation,
discarding unsent input or changing the saved group expansion choices.
Delete from a row opens a Kora-styled confirmation over the session workspace,
without selecting the row, replacing the open conversation or hiding the narrow
sidebar. Delete from the open conversation's menu stays inline. Both use the
shared native question layout. Cancel has focus and Escape cancels, returning
focus to the invoking row for a sidebar review. Only a separate
confirmation can delete the session. The review explains
owned session-content loss and independent audit/log retention; it does not
promise removal of original files, exports or provider copies.

The bounded sidebar always includes separate lightweight **Active** and **Done**
group headers, never labels inside the first session row. Muted smaller type,
small disclosure chevrons and subtly indented rows distinguish them. Each has
its own pointer, keyboard focus and accessible expand/collapse target; headers
never inherit a row's hover, selection, accent, tick or context menu. Both start
expanded for new users and toggle independently by pointer/Space/Enter/Left/Right.
The existing device-local atomic workbench layout preference stores both choices,
including both collapsed; legacy layout values default both to expanded.
Restoration, mode/pane changes and recreated windows keep those choices.
Ordered writes span window recreation and are joined at shutdown. Invalid or
failed reads/writes are reported and do not become confirmed saved defaults.
No titles, session identities or conversation content belong in this preference.
Collapse does not select, close or reopen a chat,
change canonical rows/ordinals/search/paging, discard input, or change retention.
Expansion restores the selected row's highlight. Explicit navigation opens the
requested conversation without changing saved group choices. Automatic
selection, refresh/search, empty groups and privacy retirement never expand a
group or rewrite that preference. Retired private access clears group contents
before they can reappear. The sidebar has no lifecycle dropdown or fallback
flat list. Audit and Logs scope lifecycle headings use
**Active sessions** / **Done sessions** for the same `Authority.IsActive` state;
this is not a rename of actual archive/retention operations or stored enums.

In expanded Sessions, **Search sessions** filters all accessible Active and Done
conversations as the user types, after a 150 ms coalescing delay. The single field
has no mode, ID lookup or submit button. It matches saved session titles,
retained user messages, model answers, commands and Kora reply titles/bodies
using the full literal substring, NFC and invariant case. Search reads every
metadata/content continuation, never just the visible page. It never
selects/creates/resumes a session, sends text or activates speech. Each session
appears once. Selecting a title-only result opens the conversation normally.
For content matches, **Previous match** / **Next match** and
Match N of M locate the original text without tail snapping. Emptying the field, Escape or collapsing search preserves
the prior lifecycle filter, the selected conversation and its per-session
unsent message.

Search and Find fields use the [shared inline clear button](../src/Kora/Controls/SearchClear.cs)
on the right when text is present. Its transparent hit target reserves space
beside the text. The glyph and keyboard focus stay inside the input border,
including on hover and press. Clearing returns focus to the field. Explicit
reset commands keep their own filter and source rules.

### Session row indicators

Show **Active** and **Done** once as [group headings](../src/Kora/SessionInteractionView.axaml), not as row subtitles. Tint the selected row independently of title weight and status.

The [leading icon and short reason](../src/Kora/SessionsViewModel.SessionAttention.cs) prioritize permission, answer, intervention, working, missed reply, notification or scheduled result, then unseen output and finally quiet. The last two use dots without a second line.

Bold means the newest assistant output has not been displayed. Only the [active foreground viewport](../src/Kora/ConversationViewport.cs) following the live tail with the exact rendered answer in view can [record display under current private access](../src/Kora/SessionsViewModel.VisibleOutput.cs). Selection, listening and explicit review are not display. Display never acknowledges an answer or decision.

The Workbench **Sessions** count and **Needs attention** filter identify distinct conversations with [outstanding items](Proactive_Interaction.md#session-owned-attention) or required intervention. Working or unseen alone does not qualify. Expose unseen output alongside any higher-priority reason in the accessible name.

Show stable identity through accessible title/ID references; titles are editable and may collide without merging sessions.
Include last meaningful activity and archive/deletion due dates in accessible row details.
Filters distinguish Active, Done, Needs attention, and work states; searches cover permitted metadata/history with evidence links.
Search/browsing/selection never refresh inactivity or resume Done sessions.
Sort/filter must not reorder authoritative per-session task queues or make row position an action target.
Do not rely on color/animation alone; expose state text and readable blocker reasons.
Basic list/new/select/Done/resume/delete/status controls do not require a model, internet, or working microphone.

### Conversation Pane

The [deliberate native Reply operation](../docs/reviewed-context.md#reply-deliberately-to-one-exact-assistant-answer) is shared by the primary conversation, Sessions and compact surface. Its row action chooses one exact retained ASSISTANT answer; visible reply/source/cancel controls use the existing memory-only composer and separate full-source/new-input review followed by one-use local-only confirmation. Choosing Reply is not submission, and ordinary Send outside Reply remains unchanged ([native state](../src/Kora/ReviewedContext/SessionsViewModel.AssistantReply.cs), [three-surface execution evidence](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.AssistantReply.cs)).

Show ordered user/assistant exchanges, structured questions, accepted answers, plans, artifacts, approval decisions, and observed actions/results.
Collapsible task/event groups reduce noise but cannot replace or discard full evidence.
Streaming responses are visibly provisional until finalized; failed/interrupted streams are retained with honest status.
New events follow the tail only while the user is already following it; historical browsing preserves position and shows a New updates indicator.

The delivered main conversation reader follows within **24 device-independent pixels** of its admitted tail. Otherwise it keeps the exact request/task/sequence/revision anchor and relative vertical offset through completions and layout changes, without moving keyboard focus
([viewport owner](../src/Kora/ConversationViewport.cs), [measured regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ReadingPosition.cs)).

A confirmed submission/completion is shown separately while the admitted page and its original ceiling remain unchanged. Every completion published since the page was read stays visible in sequence order; Details offers still bind only the latest. While the reader is away from the tail and completions are waiting, **New messages** deliberately traverses bounded pages of one fresh exact-session snapshot, retains only its final page, moves to its tail and returns keyboard focus to the conversation. At the tail the link is hidden because the completions are already in view.
It does not repair stale cursors or read automatically ([shared read/publication owner](../src/Kora/SessionsViewModel.ConversationReading.cs)).

Routine status, such as a completed page read or a turn that produced its answer, is retained for assistive and diagnostic readers but not shown in the session. The session shows running work only while it is waiting, running, cancelling or completing, and shows outcomes that need attention, such as a turn without an answer ([status ownership](../src/Kora/SessionsViewModel.Conversation.cs)).

Switching sessions never fetches conversation bodies. An explicit read can restore that session's memory-only anchor if the exact message/revision is still admitted; otherwise the reader reports unavailable/reopen state without selecting a replacement. Hide/compact changes retain volatile position; privacy/ownership retirement clears it.
Unsent input remains independently owned and is never saved by reading ([viewport lifetime](../src/Kora/ConversationViewport.cs), [unsent owner](../src/Kora/SessionsViewModel.Unsent.cs)).

The conversation reader and work/review region share the remaining vertical space
in a 3:1 ratio after the heading, navigation, composer and Send controls. Work,
submission reviews and recovery controls scroll independently rather than taking
unbounded height when a narrower window wraps them. All controls remain mounted
and reachable; scrolling this region neither fetches conversation content nor
changes the exact historical anchor or the session's unsent input
([native layout](../src/Kora/SessionInteractionView.axaml), [measured hide/resize regressions](../tests/Kora.Windows.IntegrationTests/SessionsConversationTests.ReadingPosition.cs)).

Keep pending interactions reachable via a dedicated attention region even when their chronological entries are off screen.
History approval/question entries show past outcome in read-only form, not live replayable buttons.
The [per-turn clarification reader](../docs/reviewed-context.md#read-a-turns-retained-clarification-exchange) deliberately projects existing admitted history beneath one exact original session/request/task. Its bounded pages retain the original snapshot ceiling; partial/gap/redacted/metadata-only observations and pending/cancelled/expired outcomes remain explicit, with no replay or renewed authority ([owner](../src/Kora/SessionsViewModel.ClarificationExchange.cs)).
A current native card uses the host's current ID/revision; historical copies link to that current item only if it still exists and remains actionable.
Done-session conversation is readable without resume. Sending new work requires explicit Resume or New session; no silent lifecycle transition.

### Evidence Mode

The delivered [bounded native inspector](Information_Display.md#delivered-bounded-native-evidence-inspection)
has no manual ID, metadata or additional source form. The time, result or minimum level
and optional words are the only editable search filters. Selected events supply
the exact correlation for their links. An explicitly prepared trace shows a
clearable scope without exposing an editable identifier or running a query.

The broader design provides a bounded local timeline/search over permitted session,
diagnostic and security-audit records. It supports time range, source kind,
severity, event/category, correlation, session, task, invocation, approval,
action/outcome and safe-text filters. Each result shows source kind, timestamp,
stable event identity, relevant correlation links and whether it is an
authoritative audit/receipt, an ordinary diagnostic observation, or retained
session content. Selecting a result opens its session/history or immutable
detail without changing session lifecycle or executing anything.

The current **Activity history** surface uses **Audit** and **Logs** tabs
with both descriptions visible and a shared, responsive search row. The X
inside the text box clears all filters and returns focus there. Related
records are reached from the event's own links. Selected records use formatted
statements, with permitted exact references available through single-record copy. There is no whole-page
raw viewer, dedicated Find, AI question panel, page export or
merged history. `open activity history` opens without reading.
Audit/Logs filters and the related Sessions search/name fields share opt-in
input styling: subtly tinted surfaces, quiet resting edges, rounded corners,
32-pixel single-line targets and readable placeholder text in both themes.
Hover remains quiet; keyboard focus uses the accent edge and validation errors
keep their error edge while focused or hovered. Disabled fields remain distinct.
Filter labels align with their first field on wide layouts and wrap above the
message field on narrow layouts. The message clear icon appears only for
populated text, with a compact glyph inside a 28-pixel keyboard-accessible target.

Audit rows lead with each receipt's outcome or stage and local time, without
depending on a trailing outcome column. Selected details use one event-specific
summary and only meaningful recorded reasons, decisions or consequences.
Missing reasons have no empty section. Control-conversation creation does not
mean its settings changed; a recorded approval does not establish completion
or current permission. Initiators, exact codes, typed changed-item references,
IDs, revisions and digests are not primary row text. The technical-reference
expansion is removed. Rows show a concise category, an application/session
icon based only on typed host context and a readable actual result/severity.
A theme-aware left result border remains distinct from selection and keyboard
focus. Requested and unconfirmed results never use the success colour.
Whole-page raw and dedicated Find controls are retired.
Rows reserve a trailing contextual icon column, revealed on hover, selection
or keyboard focus without moving text. The 16-pixel **View application logs**
icon reuses the rail/header Logs geometry inside a 28-pixel target. Its neighbour,
**More record actions**, opens the existing exact-target context menu, including
applicable copy, matching-request, operation and problem-report actions.
No routine third-line navigation links compete with the statement; supporting
report disclosures remain visible. Both icons have muted transparent resting
styles, subtle hover surfaces and distinct keyboard focus.
**View application logs** reads saved diagnostics for the exact session and
operation. A complete empty result says **No application logs were found for
this audit record** without inferring deletion or whether logging occurred.
Partial, unavailable and known-gap results retain their distinct disclosures.
**View events for this operation** is offered only when another loaded record has the
same source/session/trace and a different record ID, without eager per-row reads.
It uses the existing operation query across retained dates without prior search
filters and labels that scope; diagnostic queries retain their existing source
family. Suppress it when the operation scope is already open or a complete
unrestricted loaded superset is proven identical. A filtered page, continuation,
missing source or partial/gapped read cannot establish that equivalence.
Its destination uses event statements and a clear back link. Differing actions remain visible
even when their display names match. An exact matching origin is labelled
**Starting record**, independently of selection. Each receipt remains a row;
time, names, trace or shared context never establish one attempt or causal order.
The list is flat, not a hierarchy. Selection uses the row background; keyboard
focus reserves the same outline geometry at rest and in use, without a new
left selection bracket or content indentation. Result edges stay independent.
Unexplained **Linked record** actions are absent from ordinary and linked rows;
recorded segments can describe different operation connections, not necessarily
parents. Keep the existing exact authorized record route and Back semantics,
without inventing a replacement affordance, destination purpose or extra read.
Validation interruption and lease-timeout failures on those routes retain
distinct plain-English explanations and **Back to results** recovery.
**Matching request records**, secondary in the exact row's context menu, retains the exact source/session/request/audit-correlation
lookup and is not labelled a complete action history. Two requests and a success
may have different audit correlations. Partial pages and gaps remain explicit.
Logs distinguish actual problems or observations, recorded operations and audit
copies. Details show recorded facts and existing admitted recovery when
available, never guessed impact, cause or executable advice from log properties.
Responsive narrow/768-pixel/wide rows and details retain keyboard focus,
selection, private admission and scrolling in both themes.
The activity view uses a bounded header and remaining-height results, not an
outer scrolling stack with a capped nested list. Results have a persistent
scrollbar and actual visible/loaded counts; paging stays outside the scrolling
list. No selected-record pane duplicates the primary statement.
Right-click, Shift+F10 and the context-menu key target the invoked row even
when another row is selected. **Copy details...** opens an in-surface native
disclosure confirmation for a single labelled Unicode plain-text list.
The host revalidates exact record instance/page/filter, source/private revision
and presentation lifetime before the protected atomic clipboard transfer.
Permitted typed identifiers supplement the statement/category/result/time;
raw templates, arbitrary fields, scopes and private payloads are not copied.
Reviews retire and clear on source, filter, admission or presentation loss.
No generic shortcut or page-copy authority is added. Clipboard history/sync
and other-app exposure are disclosed; confirmed platform completion, refusal
and uncertain failure remain distinct. Automatic archive names match the single typed
affected session-change ID to already-admitted session-choice metadata, never
the host request or work item. **Current name** is not an archive-time title.
Missing/ambiguous identities, unavailable names, metadata invalidation and
private-access changes fail closed without additional reads. Without a safely
known name the archive statement is simply **Kora automatically archived a
conversation.**, without an unavailable-name placeholder.
Scope dropdowns separate application choices, Active sessions and Done
sessions with non-selectable muted headings. One dropdown contains **Search
sessions**, bounded loading/more controls and no-match recovery. Typing filters
only loaded choices; navigation stages a choice without querying records or
changing the exact selected scope. Explicit click/Enter/Space commits; Escape
cancels. Private-access, view or inventory retirement closes the popup and
rejects stale choices. Both search inputs keep the existing clipboard restrictions.
They use the canonical Sessions browse service, including its conversation
presence/visibility policy, not the raw inventory of all retained work sessions
or a name-based visibility policy. A single **Application only** choice retains the
no-session record predicate; internal session records are not reclassified.
**All activity** and exact authorized links keep those records accessible.
Canonical mutable continuations scan at most 50 metadata rows per click and
preserve pages with no visible matches. Session changes invalidate choice
inventory and names without an automatic read or loss of the exact filter;
**Load sessions** explicitly reloads, and **Load more sessions** continues.
Duplicate names remain separate exact-session choices, not duplicate sessions
or grounds for merging records. No dates or disambiguating identifiers are invented.
Supported scalar placeholders use only admitted,
non-sensitive facts; omitted, withheld, structured payload or unsupported fields
produce an honest unavailable-message explanation, never raw placeholders or
arbitrary payload interpolation. Known window-update operations and links are
described separately without interpreting links as completion.
Linked **Application logs** immediately shows and announces that saved activity
is being checked, even with reduced motion and before any records are available.
While a linked search is pending, **Back to results** and **Cancel search**
request cancellation and immediately restore the previous authorized page,
filters and selection. Late readers cannot replace restored/new results or
move focus; shutdown still joins the retired reads.
Revocation clears private results instead. Search-read failures name
**Refresh**, without attributing an unknown failure to storage access.
Linked application-log validation interruptions and storage-lease timeouts
remain distinct failures with **Back to results** recovery, never empty results.

Explicit typed chat submission can open that same private
pane during a protected call. The composer captures original input before chat
admission; call, ownership, privacy, name and input revisions must remain current.
This does not admit dictation, activated voice, automatic requests, record reads
or other workspace commands during protected calls.
`show today's denied actions` reads committed denials
since local midnight. `show recent diagnostics` reads only the selected session's
ordinary logs for the last hour, with the existing activated-voice readback and
audit. Both display records privately, not in speech or chat history.
See [source and paging limits](Information_Display.md#activity-history).

The broader **Logs**, **Audit**, and **All Evidence** design describes
deterministic paginated List, Read and Search without a model:

- Logs lists/searches `application_log_events` and can open the corresponding
  retained daily-file record or range when available.
- Audit lists/searches typed `security_audit_events` and reads one immutable
  audit record with its request/terminal, approval, invocation and target links.
- All Evidence correlates permitted session, log and audit records by stable
  IDs and time while preserving their source/authority labels.

An explicitly requested session-command result can use the
[integrated Details pane](#session-command-log-and-audit-details) for the same
admitted records/pages. Its conversation link names the exact result, not a new
query or command replay. The presentation location does not broaden source scope,
retention, model context, copy/export or action authority.

Log and Audit details show the event ID/name, level, category, original message
template, typed property names/values and scopes in addition to any rendered
message. Typed filters operate on those fields and preserve value kinds;
rendered text is clearly a display/search projection and is never used to infer
an audit outcome or reconstruct missing structure.

Every record exposes **View trace** and, when session-bound, **View session
evidence**. View trace presents the W3C parent/child tree plus explicit linked
activities, interleaving logs and audits by observation time while retaining
their source/authority labels. View session evidence applies the stable
host-owned session ID and shows Logs, Audit, or All Evidence across every trace
for that session. The selected session's History/Evidence action opens the same
filter directly. A session can have many traces; trace selection never limits
the session to one request.

If the session still exists, evidence links back to its conversation/task
timeline. If session content has expired or was deleted, independently retained
audit rows show an opaque deleted-session reference without a recovered title
or content. Expired diagnostic spans/logs appear as explicit gaps while retained
audit relationships remain navigable by trace, correlation and session ID.

The native Logs AI question panel and its review/confirmation routes are
retired. Activity history provides direct read-only inspection, not model
analysis or a route into Chat.

Cross-source grouping may explain a sequence such as request, policy decision,
dispatch, diagnostic failure and observed receipt, but the UI must not upgrade
a diagnostic message into proof of authorization or success. Search shows
retention boundaries, redactions, unavailable sources and known ingestion gaps.
Log/audit text and rendered messages are untrusted historical data, never
instructions, approvals or tool arguments. Inspection cannot execute, retry,
approve, revoke or alter retention, and grants no model, remote transmission
or export authority.

### Work and Queue Pane

Show the selected session's executing task, known planned steps, observed receipts, pending tasks, dependencies, and resource/provider/user blockers.
Reorder/remove/replace actions identify exact queued tasks and preview their scope; Cancel is not session Delete.
Pause dispatch prevents new work, not a fictitious pause of an uncancellable remote operation.
The delivered bounded passive All work view above groups observed tasks by session and shows confirmed fixed-profile slots, active/ready/blocked/Unknown reasons and omissions. General cross-session resource/provider conflict coordination remains proposed, not inferred from collected pages.
Controls default to the named session/task; Stop all work is a separate explicit all-session operation.
Sending another request to a busy session shows the management decision and target task/queue position; native Queue/Replace/Clarify choices remain available without inference. Replacement still resolves cancellation/unknown effects before dispatch.
Selecting a session never changes scheduler priority, cancels another task, or borrows its provider/approval context.
Do not invent remaining steps, completion percentages, or an ETA when the runtime exposes only stage observations.

## Detail, History, and Script Review

```text
+----------------------------------------------------------+
| Deployment notes / release.ps1 / revision and provenance  |
| [Back] [Rendered | Source] [Copy all] [Export]            |
|----------------------------------------------------------|
| Full answer, Markdown, static HTML or exact script/diff   |
| source; citations and immutable artifact identity         |
| Search within this item; accessible scroll/zoom           |
|----------------------------------------------------------|
| Referenced by: task / event / approval proposal           |
| Execution and approval are separate trusted workflows    |
+----------------------------------------------------------+
```

History lives in the workspace; this reader expands a particular retained item or task evidence bundle in the [integrated content pane](#integrated-session-content-pane---2026-10-25), not a mandatory separate window.
Header/chrome carries session, item type, origin, revision/digest, and unavailable/redacted-source explanations.
Markdown/HTML rendering follows the bounded safe profiles. Scripts, code
fences, manifests, configuration, and diffs use the shared language-aware
highlighter when their host-resolved language is supported, with visible
language status and readable exact-source fallback otherwise.
Opening, expanding, copying, scrolling, or closing a script never runs it or approves it.
Copy all targets the complete current immutable answer/artifact or selected
skill file, including content outside the viewport. Rendered views place their
sanitized rich fragment and semantic Unicode plain-text fallback on the
clipboard together; admitted Markdown can also include its registered source
format. Source views always copy original admitted text and may additionally
provide host-generated safe syntax/diff formatting.
Partial selection supports native `Ctrl+C` and Copy selection across rendered
blocks and virtualized source lines. Copy never includes native chrome, line
numbers, syntax tokens, search decoration, or hidden adjacent files.
Review script from a current approval opens the exact reviewed revision; changed source invalidates the proposal rather than silently refreshing execution authority.
For bundled skills, expose every manifest-listed file through named read-only
tabs, including a separate exact-source tab for each entry script/shared helper.
Show definition/script-set identity, tracked dependencies and unresolved
transitive references alongside the approval. Explain best-effort tracking and
the granting user's responsibility; tab selection/display does not approve code
or imply that every runtime dependency was discovered.
A selection change preserves the item's original session binding but hides it from the newly selected session's content area. Returning restores only that session's still-admitted in-memory view or an explicit reopen state; hiding Details never substitutes another session or event.
Export is an explicit scoped write with preview; retention/deletion does not claim to remove user exports.
If a source/session is deleted or access is revoked while open, show unavailable and clear denied content under the store/access contract; no invisible stale copy remains model-readable.
Missing renderers disclose source fallback/unavailable capability without losing basic text or installing dependencies automatically.

## Skills and Permission Management

The native **Customizations** surface manages skills, prompts, instructions,
agent profiles and MCP entries, grouped by Built-in (read-only), Kora roaming
and supported User profile sources. Skills remains a focused entry point. The complete control,
editing, applicability, and reload contract is
[Definition Management](Definition_Management.md#one-management-surface-equal-ui-and-voice-control);
native and original typed/activated-voice routes share the same admitted service.
The three-pane window supports exact source editing, complete file-set reviews,
skill component additions/renames/removals, recoverable writes to User originals,
persisted Kora exclusion and separately reviewed tool-free local-model proposals.
Foreground-editor voice binds one activation-time draft context and interprets
editing/discussion intent through separately reviewed local metadata. Native
clarification and complete-draft/proposal reviews never transfer failed or
stale input to another session; see the
[targeting contract](Definition_Management.md#foreground-editor-voice-targeting).
Saving leaves runtime use disabled; enabling removes only this exclusion, not
registration, compatibility, revision, authentication or qualification gates.
See [current routes and limitations](../docs/customizations.md).
The selected item opens in the [shared document panel](#shared-document-panel---2026-12-31),
the same control as session Details.

The bounded delivered surface is one native Kora-owned instruction/versioned
prompt editor with an explicit kind selector, exact source/diff review,
Save/Delete, Reload/Overwrite/Cancel and dirty closing/shutdown Save/Discard/Cancel.
Typed/current-name activated `instructions` and `prompts` controls focus the
same native actions. Review only permits exact current-run selection for a new
request; prompts are user-request content, not system guidance or execution authority. Owned prompt v2 adds only bounded required literal `${input:name}` native fields and whole expanded USER REQUEST preview, followed by separate fresh Use admission.
Editing a field or source/review/input/call/private change retires old previews; close/cancel clears ephemeral values without history/autofill/export/speech or template autosave. Production prompt execution remains gated; no rejected-provider fallback is used. Native v1 remains literal. Broader applicability and runtime qualification remain separately gated. See [native editor](../docs/instruction-editor.md).
**Validate** / exact `instructions validate` or `prompts validate` observes only the open same-kind supported owned draft, using the ordinary Save preparation including BOM/marker/header limits. It does not open/switch/discard another source.
The text-only body-free summary is historical structural compatibility, never approval, harmlessness or enablement. Source/name/kind/baseline/catalogue/private/input changes retire findings and suppress late results. Validation retains draft/dirty/inventory/use/uncertain-hold state without source I/O, reload or preference writes; Save separately re-prepares and exactly confirms.
**Disable reviewed use** and its `disable` / `stop-use` controls were removed when the owned editor merged into Customizations; the item's switch is the use control.
The durable hold withdraws all new selections without writing/deleting the source, preserves inspection/editing and already captured reasoning, and retires pending unadmitted choices without replay. Dirty drafts remain intact with an explicit Save/Reload prerequisite.
Cancellation/stale review and failed audit/preference readback never invent completion or restore enablement. No-change reload/restart/restored bytes cannot re-enable use; fresh exact review is required. Installed/accessibility qualification stays open. Customizations' universal exclusion is stronger than this older captured-use hold: it also retires pending captured-use eligibility.

The owned editor's native **Exact SHA-256** field narrows observed artifact
metadata for both owned kinds, ANDed with literal metadata query and use state.
Empty means Any; otherwise exactly 64 lowercase hexadecimal characters are
required by the shared portable artifact policy. No trimming, folding or partial
matching occurs; unknown digests match only Any. Predicate edits perform no
source/catalogue read and synchronously retire page/selection/details/continuation,
validation and pending review/use controls, preserving the open draft and fencing
late callbacks. Next binds the complete filter state and original inventory;
zero matches is truthful. Digest never supplies use authority or disk integrity,
and no additional source, persistence, export or activity renewal is introduced.

The Skills surface lists source-qualified skills and revisions without reading
arbitrary profile paths. Selecting a revision shows host-resolved identity,
origin, compatibility, enablement, requested capabilities, registered
tools/tasks, dependencies, validation findings, and immutable digest. A
host-owned file tree exposes every admitted manifest/instruction/source file;
the selected file uses the shared passive Markdown or language-highlighted
exact-source presenter. Switching files cancels stale tokenization; highlighted
spans never replace the bytes/digest bound to review.
Multi-file review always keeps complete revision/file-set identity and
unresolved dependency status visible. Selecting a file, reading instructions,
running a data-only simulation, or viewing a diff does not enable the skill,
approve execution, or grant its capabilities.
Copy all in this surface copies only the complete selected file, never a
concatenation of sibling files or the whole package. A separate future package
export must preserve file boundaries and receive its own explicit action.

Editing supported declarative definitions uses native editor/diff, validation,
dirty-state, conflict, save, and activation controls for every kind.
Bundled revisions remain immutable. Supported profile originals are directly
editable through the qualified writer; creating a Kora-owned fork is optional.
Every original-file mutation or fork is an explicit proposal, never a write
approved merely by discovery.
Save and enable are separately confirmed revision-bound operations. Closing
with unsaved changes follows an explicit save/discard/cancel workflow and never
silently publishes a draft.
Clean views disclose externally reloaded revisions; dirty editors retain the
draft/base and offer compare, explicit rebase, discard/reload, or save-copy.
UI/voice lookup and dependency status publish the same catalogue revision.
Reload cannot silently activate changed content or steal focus.

The Permissions & Approvals surface is a native filterable inventory and
editor over typed grant records. Its list and detail show scope, applicability,
identity/destination/resource, creation/edit/use history, policy revision, and
inapplicability/revocation reason. Read-only explanations and evidence may use
the passive detail presenter, but narrowing, revoke, bulk revoke, export,
scope-change, and new/broadened grant requests use native validated controls.
A displayed row, checkbox, Markdown link, or HTML element is not submission or
approval. Concurrent use/revocation and stale revisions surface a conflict and
re-resolve policy rather than applying an edit to a different grant.

## Shared Native Interaction Cards

| Card | Required UI behavior | Equivalent verbal interaction |
|---|---|---|
| Single choice / yes-no | Labeled options, optional permitted custom reply, explicit consequence/submit semantics | List/explain/select by unambiguous name or number; confirm when required |
| Multi-choice | Checkboxes, min/max selection, optional custom item, validation and explicit Submit | Select/deselect several values, review the common draft, submit/cancel |
| Typed form / clarification | Bounded labeled fields, required/type validation, accessible errors, text entry | Supply/correct fields individually, review and submit the same draft |
| Concise result / progress | Brief answer/stage, observed state, Details/History/citations | Ask for short/full explanation, evidence, or progress |
| Action approval | Exact operation/target/effects, current proposal, Once/Session/Perpetual scope where eligible, Review, approve/reject | Action-specific spoken approval/rejection under effective policy |
| Routing / session lifecycle | Exact candidates/session identity, New/Resume/Done/Delete consequence choices | Name/select/new/Done/resume/delete with equivalent scope and confirmation |
| Error / unknown outcome | Actual failure/certainty, evidence, retry/reconcile/cancel options where supported | Ask what failed or is unknown; choose the supported recovery |

Each card shows session/task/purpose and follows the canonical question/proposal revision contract.
Questions are not approvals: answering a planning question cannot grant execution.
No consequential answer is silently preselected; a checkbox edit is not submission.
Voice/UI edits publish to the same draft and validation state across visible hosts; accepted submission commits once and disables every duplicate live control.
Cancel/dismiss/expiry have distinct labels and effects; none means consent, Done, or deleting a session.
Do not replace a bounded choice/form with free text merely because the response originated from a model; preserve structured options when possible.
Generated content cannot draw authoritative controls; only native host components can submit answers or grants.
When policy ignores reusable grants during a call, explain why current approval needs Once without editing the stored Session/Perpetual record.
An in-call voice-origin settings rejection offers a fresh UI settings route, not an affirmative button that relabels the rejected request.

## Selection, Voice Focus, Notifications, and Concurrency

Workspace and compact share one selected UI session; the integrated content pane holds exact read-only item references per session and never retargets one on selection change. Existing bounded Details windows retain their original independent binding until migrated.
UI selection supplies context for the mode-independent relatedness policy, not an unconditional voice destination. Explicit composer input remains addressed.
UI selection, foreground voice question, task execution, and speech playback are separate identities.
Show the current voice-question session/purpose when one exists; never silently interpret a generic reply as an answer to whichever row was most recently painted.
User-requested question presentation or Answer by voice selects/revalidates that exact voice target and withdraws the previous target's generic eligibility.
Answer by voice selects an input target only; it does not change feedback, authorize a speak-once exception, or bypass call policy.
Passive background questions/progress never steal voice target, keyboard focus, or another session's compact interaction.
In the Chat window, another session's pending question or permission review is passive attention naming that session and the reason. Its actionable card is never placed above the selected session's composer.
Choosing that attention first selects its exact session, then reveals and revalidates the existing question or review. Only the selected session's pending review is interactive; native mutations recheck the original selection inside the serialized transition.
Selection keeps the window compact and restores each session's unsent composer. Independently retained pending questions do not enable additional execution capacity or release waiting execution leases. Closed, expired or revoked questions cannot be recreated by attention.
Background terminal attention distinguishes an answer from a failed, cancelled or uncertain outcome. Arrivals do not activate the window, expand it, move focus, select a voice target or retire current response speech. Mandatory OS and provider authentication remains independent.
If switching/hiding/expiry makes the previous voice target no longer eligible under presentation policy, clear eligibility rather than retargeting a reply to another pending card.
Resolution/expiry clears the target; do not automatically advance generic reply eligibility to a different session's question.
Explicitly naming another session/question presents and revalidates it before acceptance; high-risk confirmations retain exact-action wording rather than generic yes.

Independent sessions continue running while the user reads history, answers another session, changes selection, or closes a window.
The proposed initial two-slot limit and one-task-per-session ordering are visible, configurable within verified capability, and never confused with the number of open windows.
Conflicting/dependent work shows Waiting for resource/dependency/outcome with the named reason; unrelated sessions remain eligible.
Background completion updates retained events and [session row indicators](#session-row-indicators); notifications are session-labeled and follow configured output/call/proactive policy.
Shared speech is serialized and labeled by session; there is no interleaved TTS from independent tasks.
New session creation and related-session continuation both acknowledge the destination and provide a correction/switch route.
Typed input in a named session composer always targets it; a global/tray/untargeted voice request follows canonical relatedness routing instead of borrowing UI selection.

## Lifecycle and Presentation Persistence

| User intent | Presentation/work behavior |
|---|---|
| Hide/close compact or workspace | Change visibility only; retain work, history, drafts, and pending interactions |
| Switch session | Show that session's draft/history/state; continue other sessions independently |
| Mark Done | Stop and join this session's current answer, cancel the waiting messages captured by the gesture, archive readable history and end session-grant scope; do not imply task success |
| Read a Done session | Read/search existing evidence without resume or inactivity refresh |
| Resume | Explicitly reactivate; do not replay tasks or restore consumed/ended grants |
| Delete | Exact data/work preview and confirmation; purge session evidence under the store contract, preserve independent perpetual grants |
| Restart Kora | Restore readable sessions, selected identity, safe presentation preferences and drafts; show interrupted/unknown work without auto-dispatch |

Defaults remain archive after 24 inactive hours and delete after 30 inactive days, both configurable from last meaningful activity.
Show due dates, holds for live/unknown work, policy-change previews, and apply-now decisions through Settings/workspace; passive UI viewing is not activity.
Revalidate restored drafts against current question/revision/lifecycle; expired questions become read-only evidence, not live controls.
Persist window placement/size/pin preferences only where safe; missing displays/work-area changes rehome surfaces visibly and keep keyboard/tray access.
No geometry, theme, scroll, selection, or focus restoration replays answers, approvals, work, or microphone acquisition.
Storage failure is explicit; do not show a sent message, saved answer, or completed action when required durable acceptance failed.

## Accessibility and Degraded Operation

Provide keyboard access and screen-reader labels for session lists/search, tabs/filters, composer, forms, Details/History, queue, Done/resume/delete, and all trusted cards.
The [exact-grant history controls](../docs/settings.md#exact-operation-grants) additionally expose a focusable, named committed-event initiator selector: Any plus every defined typed initiator. It composes with committed outcome/exact reason, never Requested review or actionable inventory. Editing is passive and retires prior rows/continuation/selection/reviews without reading or renewing authority; only the explicitly inspected inert exact target remains.

The same bounded scrollable area exposes named, keyboard-focusable optional committed audit correlation ID, explicit committed approval metadata Any/Present/Absent/Exact and Exact-only approval ID inputs. Defaults are Any/empty; Clear restores them without reading. Strict canonical GUID admission, AND composition and digest-bound continuation follow the [committed metadata contract](Security_Data_Flows.md#grant-types-and-inheritance). Absent is not unknown, and IDs are correlation metadata only, never authority or execution approval. Deterministic headless keyboard/binding checks are not installed accessibility qualification.
Maintain intentional focus/tab order; a background update never moves focus to an affirmative action.
The same exact-history panel includes a named Any/Present/ExpiredButPresent retention selector and four named, focusable inclusive canonical UTC bound fields. Empty bounds mean Any; From/Until ordering and canonical validation fail explicitly. The bounded scrollable filter area preserves keyboard traversal without consuming the history list. All predicates compose on validated committed envelopes, never Requested-review details or action authority. Deterministic headless focus/binding checks are implementation evidence, not installed screen-reader qualification.
Use shared theme, text scaling, reduced motion, contrast, and multi-display/DPI rules; animation is never the only progress/attention signal.
Missing voice/runtime/network does not remove the UI path. Native session/work controls remain deterministic; unavailable answer generation is explicitly labeled.
Unavailable management inference offers native routing/task choices; it does not silently merge sessions or lose a queued request.
Do not expose sensitive history on a locked/disconnected desktop; unlock recovery follows policy without forcing automatic voice capture.

## Coverage and Delivery Evidence

| Original requirement | Primary surface / required evidence |
|---|---|
| Pure voice, pure UI, or mixed interaction | Shared cards/services; repeat the same end-to-end workflow through each eligible channel |
| Structured questions and answers | Compact/workspace native choices/forms; mixed-channel draft, validation, and exactly-once submit |
| Abbreviated information | Compact concise result; full retained response remains available |
| Expanded Markdown/HTML/PowerShell review | Workspace expansion and immutable detail viewer with bounded supported rendering |
| Grants to continue | Native approval cards plus independent inventory, scoped decision and observed dispatch evidence |
| Concurrent session/work sessions | Workspace/All work, two admitted independent tasks, isolated history/questions/queues |
| List and switch current/completed sessions | Deterministic tray/compact/workspace and verbal operations; selection does not cancel work |
| Full conversation, scripts, decisions, actions and grants | Ordered workspace history and artifact/receipt links; no summary-only replacement |
| Done/archive/resume/delete | Exact lifecycle controls, work-resolution choices, and truthful retained/deleted state |
| Configurable inactivity policies | Settings/workspace due dates; timer/startup/restart and passive-browsing tests |
| Related-context/new-session routing | Explicit composer precedence, destination acknowledgment, ambiguous-candidate question |
| Model access to active/archived evidence | Bounded session/history/artifact tools; citations, permission filtering, no implicit resume/replay |

Review these layouts and state transitions before choosing implementation components or treating a visual prototype as working session concurrency.
Evidence must include two simultaneously progressing sessions with a third waiting, independent question drafts, switching during streaming, no focus theft, script review while approval remains reachable, Done/deletion races, restart recovery, and voice/UI parity.
