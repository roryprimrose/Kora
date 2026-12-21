# All settings

Use Settings to choose how Kora looks, listens, speaks and stores information.
Opening a page or editing a field does not itself approve a download, an action
or sending information to an AI service.

If a dot appears on **Settings**, follow the **!** marks in the settings tree.
Clear the search to see all affected sections. **Speech & audio > Input** shows
what to do if your microphone is unavailable. **Models > GitHub Copilot** shows
when you need to [sign in with GitHub](copilot-requests.md#sign-in-with-github).

**Find a setting:** [appearance](settings-appearance-and-voice.md#appearance), [speech and audio](settings-appearance-and-voice.md#speech-and-audio),
[response mode](settings-appearance-and-voice.md#responses), [calls](settings-appearance-and-voice.md#calls), [AI services](#models),
[approvals](#approvals), [session retention](#per-session-retention-status-and-hold),
or [setup](#readiness). For named local folders, see [Knowledge sources](knowledge-sources.md).
Appearance, speech, response and call settings are on
[Appearance, speech and call settings](settings-appearance-and-voice.md).

**Knowledge source limits:** in **Customizations > Knowledge sources**, select one source and use **Show limits**, **Lower limits** or **Reset limits** to set how many files and bytes its next refresh can copy. See [the controls and commands](knowledge-sources.md#lower-the-next-capture-limits-for-one-source). The new limits apply only when you next refresh that source, and only to that source.

**AI answers come from the on-device model or an online service you sign in to.**
On-device answers are labelled "Answered by the on-device model; check important
facts." Online models are available after you sign in under [Accounts](#accounts).
A saved preference is not proof that its model or service can run.

Every build offers the same features. On-device answers use the installed,
running Ollama model you choose in Settings and are labelled for you to check;
Kora downloads nothing and starts no runtime. Listening for "Kora" needs its
speech data downloaded and checked, and your permission to listen; Kora checks
the data again each time it starts. Wake accuracy isn't measured, and wake
doesn't work while Kora is playing sound. Built-in skills need PowerShell
prepared for them and your approval for each action. Forgetting the PowerShell
registration turns built-in skills off. Preparing speech data alone never
starts capture. **Listen for "Kora"**, beside **Microphone** and **Allow listening
on this device**, is the single automatic-listening control. With permission,
turning it on checks its data and starts name listening only when all checks
pass. Its status says whether Kora is checking, starting, listening, paused or
needs setup. Permission alone does not mean the microphone is listening.
Push-to-talk remains available when automatic listening is off.

Open Settings by:

- right-clicking the tray icon and selecting **Settings**;
- saying **"Kora, open settings"**; or
- entering **open settings** as a typed command.

Search by words or a setting ID. IDs start with `settings.` and follow the
sections on the left, for example `settings.appearance.startup.autostart`.
Enter a whole leading path such as `settings.appearance.presence` to show that
section only. `settings.readiness` opens Readiness. Old IDs no longer work;
your saved preferences are unchanged. Use **Copy Setting ID** in a setting's
cog menu to get its current ID.

Click a section row to show only its settings and expand its subsections.
Clicking the row again keeps it expanded. Use the arrow to collapse or expand
the section without changing the selected settings.

Only one Settings window opens at a time. Its title includes the running version.

Refresh and Reset actions are in the cog menu at the top right of the relevant
card or section, rather than taking up space beside the input. Refresh appears
first, separated from any reset actions. Cards with multiple reset actions list
each one separately, retaining its exact scope and availability. Opening the
menu changes nothing; select an action to use its existing workflow. Apply,
Save, Preview and Stop remain on the form.

Cog controls use a small, thin outline icon and have no button background or
border until you hover over them. Hovering shows a subtle border, and keyboard
focus has a distinct accent outline. The larger click target, setting-specific
tooltip and menu behavior are unchanged. When inspection is allowed but changes
are unavailable, Refresh remains accessible while Reset stays disabled.

**Automatic voice replies**, under **Speech and audio**, is one device-local
setting, default **On**, for eligible clarification replies and spoken send or
cancel after destination readback. An explicit saved **Off** in either former
setting is preserved as **Off**; never-set preferences become **On**. It never
listens during playback or automatically opens for typed request reviews.
Native controls remain available; this setting grants neither microphone
consent nor hosted disclosure approval.
See [the complete review interaction](session-routing.md#optional-spoken-send-or-cancel).

**Sending while an answer is running**, under **Speech and audio**, sets separate
device-local defaults for the **Send** button and for voice, both **Queue** by
default. **Stop and send** stops the running answer and sends the new message
next. The arrow beside Send, or a leading spoken "stop and …" or "queue this …",
chooses for one message. See [sending while an answer is running](#sending-while-an-answer-is-running).

**Suggest where voice requests go**, under **Speech and audio**, is a separate
device-local opt-in, default **Off**. When Kora has no foreground session, On permits
the unchanged voice request and one bounded permitted Active-session metadata page
to reach a qualified LOCAL model without tools, history or memory. The last
selected session is preferred when related; a more related Active session may be
proposed. The model also says whether the request is a self-contained one-off
question. Without a clear match, **Where voice requests go** decides between
the last selected session and New. Failures are shown, not reported as inference.
The destination review identifies inferred versus last-selected proposals;
acknowledgment and send are still required even for Approve all. Typed advice
keeps its per-request consent. Changes use the owning unlocked Settings view,
original-channel audit and atomic device preference storage; corrupt or
unconfirmed saved values leave advice unavailable. This preference grants no
microphone, hosted-provider, conversation-history or submission authority.
See [destination review](session-routing.md#choose-acknowledge-correct-submit).

**Where voice requests go**, under **Speech and audio**, balances continuing a
stale session against creating many small sessions. It applies only to voice requests
when no Kora session is foreground:

- **Continue the last session for** (default **30** minutes): within this time
  since the last selected session's last activity, that session is proposed.
- **Suggest a new session after** (default **60** minutes): beyond this time, New is
  proposed unless local advice finds a clear match. Between the two times, New
  is proposed only when advice finds the request unrelated.
- **One-off questions go to** (default **A new session**): when advice classifies
  the request as a one-off question that would otherwise start New, propose a
  new session, your single Active session named exactly **Quick questions** (created
  with that name when none exists), or the last selected session.

Both times accept 1 minute to 7 days, and the first cannot exceed the second.
Unknown activity times or unreadable settings keep the last selected session and
the review says why. Every proposal still needs acknowledgment. Saved values
use the same audited atomic storage; corrupt or unconfirmed values leave these
rules unavailable. See [untargeted requests](session-routing.md#untargeted-requests).
The two times share the row ID `settings.speech-audio.input.voice-routing-times`.
The separate destination row uses `settings.speech-audio.input.one-off`.
Use each row's **Copy Setting ID** action. Resetting either row preserves the other.

## Compact controls

Settings uses flat sections, compact inputs and quiet secondary actions. Numeric
settings place the label, value, unit and **Save** together when there is room;
the row wraps rather than clipping at narrower widths. List-management actions
use compact toolbars. These styles apply only to Settings, not approval or
recovery dialogs.

Seconds fields share a number-only input with visible up/down buttons. Their nearby help and accessible names identify seconds; units are not placed inside the editable number ([shared style](../src/Kora/Controls/SettingsEditorStyles.axaml), [controls](../src/Kora/SettingsView.axaml)).

Waiting/running task limits, volume, Windows voice speed and record-retention
periods use whole-number fields with the existing domain limits. Up and Down
adjust a valid number within its bounds. Blank, fractional, non-numeric and
out-of-range edits remain visible with a validation message and disable the
related Save or Preview action; they cannot save a previous valid draft.
Switching tabs preserves an unfinished edit; a newly published host value can
replace it after Refresh or another confirmed preference change.
Unselected preview periods remain unselected until a valid number is entered.

Numeric Save actions are emphasized when a valid draft differs from the
confirmed value; unavailable saved state is not treated as a default.
Editing is not saving. The existing explicit-save workflows, separate Refresh,
read-only Preview and cog reset actions retain their admission checks. Queue
changes still require a fresh Refresh from the cog menu before each Save or
Reset. Settings that already save a selection immediately retain that behavior.

## Default permission level for new sessions

In **Settings > Sessions**, select **Default permission level for new sessions**. The audited device-local choice initially uses Review all and applies only when a genuinely new session is created; existing sessions retain their independent policy ([preference](../src/Kora.Application/Configuration/SessionPermissionDefaultPreferences.cs), [creation boundary](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.cs)).

Choose Review all, Model review or Approve all. Approve all skips Kora-owned action, script, local MCP process, protected-control, result-continuation and data-disclosure prompts without evaluating, consuming or creating admission grants. Every automatic approval requires trusted session audit. Authentication, microphone, memory, hard denials and physical joins remain independent ([level guide](session-permission-levels.md)).

Session shows the level applied to its current session. Change an existing session independently through the native level controls or exact typed/activated-voice commands; changing the default does not change existing sessions, resume an ended policy or replay work ([session controls](session-permission-levels.md#typed-and-activated-voice-changes)).

Typed commands can inspect, review, confirm or cancel the new-session default; activated voice uses the current assistant-name prefix, for example "Kora, session permission default review approve-all" ([grammar](../src/Kora.Core/Commands/SessionCommand.Permission.cs)):

```text
session permission default status
session permission default review review-all
session permission default review model-review
session permission default review approve-all
session permission default confirm
session permission default cancel
```

Review identifies the old and proposed default and includes the Approve all warning when proposing that level. Voice must finish the complete readback through the speech/privacy policy; forbidden playback refuses the review. Confirm separately through the same original channel within 60 seconds, even when the current default is Approve all ([review owner](../src/Kora.Application/Hosting/SessionPermissionCommandService.cs)).

Changed preferences, source ownership, privacy or call state invalidate the review; voice is unavailable during protected calls. Confirmation uses the same validated, audited preference writer as Settings, preserves the voice audit channel and updates the displayed choice. No existing session policy changes ([shared setter](../src/Kora.Application/ViewModels/MainViewModel.Preferences.cs), [command admission](../src/Kora.Application/ViewModels/MainViewModel.Sessions.cs)).

## Ordinary turn check-in interval

Ordinary conversation turns never silently time out. Instead, after each check-in interval of active time, Kora asks in that conversation whether to keep going ([how check-ins work](#check-ins-while-a-turn-runs)).

In **Settings > Sessions**, use **Refresh** in the **Ordinary turn check-in interval** cog menu, then move the slider to **1-60 whole minutes**. The number beside it shows the interval. Release the pointer or arrow key to save. **Reset to 5 minutes** restores the default.
The status shows the confirmed saved/default value; moving the slider does not save until you release it ([shared controls](../src/Kora.Application/ViewModels/MainViewModel.OrdinaryTurnDeadline.cs)).

Typed or activated voice can use `get settings.sessions.execution.active-deadline-minutes`, `status settings.sessions.execution.active-deadline-minutes`, `set settings.sessions.execution.active-deadline-minutes to 10`, or `reset settings.sessions.execution.active-deadline-minutes`.
These routes use the same host admission, preference readback and required audit ([configuration owner](../src/Kora.Application/Configuration/OrdinaryTurnDeadlineConfigurationService.cs)).

An original local user can also select an exact retained model answer containing
`set settings.sessions.execution.active-deadline-minutes to 10` (canonical whole minutes 1-60), or
`reset settings.sessions.execution.active-deadline-minutes`, using **Review setting suggestion...**.
Read current saved/default and proposed values, then separately confirm or
cancel in that same current native conversation surface within 60 seconds.
Review is inert; only confirmed audited atomic write/readback changes the
future preference. A replaced source, returned surface, changed preference or
host/call authority requires fresh review. Unconfirmed saves require Settings
and audit inspection, not retry, rollback or a default success.
There is no model/voice write authority or interval undo
([complete workflow](setting-proposals.md)).

This preference applies only when an ordinary conversation turn dispatches, including its admitted read-only tools, for local and hosted (Copilot/Claude) requests.
Pending work has no running schedule; running turns keep the interval they started with when you save a new default.
Clarification turns and specialized source workflows keep their existing fixed limits ([scope](../Design/User_Configuration.md#delivered-future-ordinary-conversation-deadline)).

### Check-ins while a turn runs

When a running turn reaches the interval, its running status in that conversation shows a check-in with four choices:

- **Keep going for another N minutes** - check in again after another interval.
- **Keep going for these minutes** - choose 1-60 whole minutes before the next check-in.
- **Keep running until done** - no more check-ins for this turn. Stop stays available.
- **Stop this turn** - the same as **Stop this answer**: Kora cancels only this turn and waits for owned resources before showing its outcome.

The turn keeps running while the check-in is open; nothing is paused while you decide. If you never answer, the turn keeps running until it finishes and the check-in disappears.
You can also type or say (with the assistant name) **keep going**, **keep going for 10 minutes**, **keep going until done** or **stop this turn**. Kora reads back the exact turn before answering. It refuses if no check-in or more than one is waiting. During a protected call, spoken replies follow **Allow spoken approvals during calls** ([details](session-permission-levels.md#spoken-approvals-during-calls)).

**Permission cards pause the clock.** While a permission card for a running turn is open (for example a web page, MCP or hosted-request review), the turn waits for your decision with no time limit, and its check-in interval and other time limits pause until you decide.
Cancelling a turn does not prove a remote provider physically stopped ([lifecycle](../Design/Task_Lifecycle.md#defaults-and-bounds)).

## Start Kora when you sign in

In **Settings > Appearance > Start Kora when you sign in**, tick **Start automatically** to have Kora start in the background each time you sign in to Windows; untick it to stop. The checkbox shows whether Windows currently starts Kora, and the change applies as soon as you click. **Reset setting** in the cog menu turns it off and removes the saved choice ([Settings control](../src/Kora.Application/ViewModels/MainViewModel.LogonStartup.cs)).

If Kora can't use this setting, the checkbox is unavailable and a short reason appears below it, for example when Kora isn't installed through its installer or is turned off in Windows Startup apps. Kora never overwrites another startup entry ([Windows boundary](../src/Kora.Windows/Startup/WindowsLogonStartupRegistration.cs)). If a change can't be confirmed, Settings says so; close and reopen Settings to see the real state. A write may have persisted and is not rolled back or retried automatically.

Typed commands use `check start at logon`, `enable start at logon`, `disable start at logon`, or `reset start at logon`; then separately `confirm start at logon change` or `cancel start at logon review`.
For voice, use your current assistant name, for example **"Kora, enable start at logon"**, then **"Kora, confirm start at logon change"**. Reviews expire after 60 seconds; changed input, host state or installation requires a fresh review ([command grammar](../src/Kora.Application/Configuration/LogonStartupCommand.cs), [review owner](../src/Kora.Application/Configuration/LogonStartupConfigurationService.cs)).

Nothing launches when you change the setting. Starting at sign-in uses the ordinary launch with fresh host, storage, consent, privacy and audio checks. It does not enable listening or grant model/network permission.
What Kora shows when it starts is the separate choice below ([startup contract](../Design/Distribution_And_Updates.md#running-and-logon-startup)).

## When Kora starts

In **Settings > Appearance > When Kora starts**, choose what Kora shows when it starts, whether you open it or it starts when you sign in:

- **Nothing (tray icon only)** (default)
- **Chat window**
- **Workbench**

The choice saves as soon as you pick it. **Reset setting** in the cog menu returns to the default ([Settings control](../src/Kora.Application/ViewModels/MainViewModel.StartupPresentation.cs)).

Kora opens the window without choosing a conversation or taking keyboard focus. To type, choose a session or **New session**. In the Chat window, use the arrow at the top. Setup and permission messages can still appear when you choose the tray icon only.

In Debug builds, **Always show** under **Response visibility** also shows Chat
when you start with the tray option. Choose **Hide when idle** to turn this off.

Typed commands also support `review manual startup tray`, `review manual startup workspace` or `review manual startup reset`, followed separately by `confirm manual startup change` or `cancel manual startup review`. Activated voice uses the current name and complete speech-policy readback; unavailable playback refuses the spoken route. Model text cannot confirm it. Reviews expire after 60 seconds and retire when the originating channel, view or host/call/privacy state changes. These commands choose **Nothing (tray icon only)** or **Workbench**; **Chat window** is chosen in Settings ([review owner](../src/Kora.Application/ViewModels/MainViewModel.StartupPresentation.cs)).

The choice applies however Kora starts: from the Start menu, at sign-in, after setup or by running `Kora.exe` directly.

Either window opens without taking focus, selecting a conversation, reading saved content or restoring unsent text. If your PC is locked, a call is active or a decision is waiting, nothing extra opens and the choice is not replayed later. This setting does not enable listening, AI services, network access or permissions ([scope](../Design/User_Configuration.md#delivered-normal-manual-startup-presentation)).

## Conversational voice replies

In **Settings > Speech & audio**, the **Answer questions by voice** checkbox on the **Automatic voice replies** card controls eligible clarification replies and spoken send/cancel after destination readback. It is checked by default. Clear it to turn automatic reply windows off, or check it to turn them back on. Push-to-talk and explicit reply controls still work under their existing gates. This device-local preference does not grant listening permission or make an unavailable microphone or recognizer ready ([settings workflow](../src/Kora.Application/ViewModels/MainViewModel.ConversationalReplies.cs)).

This replaces the former **Enable conversational replies** and **Spoken send or cancel** opt-ins. If either has an explicit saved **Off**, the merged setting starts **Off**, even if the other was **On**. With no saved **Off**, including neither ever being set, it starts **On**. Existing choices are read without an unaudited startup write; the next confirmed change saves one atomic preference, which then takes precedence over the old choices. Malformed or unconfirmed migration input is rejected, not treated as a default.

For a new unique foreground host clarification, Kora speaks the exact question with the microphone closed. Only after that playback finishes can you answer without another click or activation name ([question voice owner](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).
You have **15 seconds to start**, then at most **60 seconds of speech**. The visible reply status distinguishes playback, awaiting reply and capture; **Cancel reply** closes capture while keeping the native question answerable.

Only one answer matching that question's schema is submitted. Approval and transmission-consent dialogs never open automatic capture ([reply admission](../src/Kora.Application/Interaction/HostQuestionVoiceReplyService.cs)).
Silence, cancellation, failure, changed settings, lost foreground or changed privacy/device/ownership retire the attempt without retry or rearm.
**Answer by voice**, **Hear question, then answer by voice** and native answer controls remain available under their existing gates. Merely displaying a card does not start transcription ([native question controls](../src/Kora/NativeQuestionViewModel.cs)).

Automatic replies remain unavailable if the saved preference or required audit is unconfirmed; inspect saved state and audit before recovery. Audio and raw transcripts are not saved or logged ([storage](../src/Kora.Application/Configuration/AutomaticVoiceReplyPreferences.cs)).
This feature does not enable ambient name listening, capture during speech playback, barge-in, a new speech provider or unqualified hardware/acoustic profiles ([scope and qualification](../Design/Interaction_And_Sessions.md#opt-in-exact-playback-conversational-replies)).

## Enter sends the message

In **Settings > Speech & audio > Input**, **Enter sends the message** is on by default.
Press **Enter** to use the same **Send** action as the button. **Shift+Enter** adds a new line without sending.
Turn the setting off to make plain **Enter** add a new line instead. The change applies immediately
to the chat, Workbench, Sessions management and legacy compact conversation composers, and is saved for the next launch.
The cog menu's **Reset** turns Enter-to-send back on without changing the Send or Voice queue choices.

**Ctrl+Enter** still sends in either mode. Enter with Alt or Windows, or Ctrl+Enter with any extra
modifier, does not use this shortcut. Composing text with an input method does not send it.
Pasting multiline text remains an edit, not a send. Existing send availability, session, privacy and approval checks still apply.

## Sending while an answer is running

When you send a message while the same conversation is still answering, Kora either **queues** it or **stops the running answer and sends** it. In **Settings > Speech & audio**, the **Sending while an answer is running** card sets two device-local defaults, both **Queue** until you change them:

- **Send button** - used by **Send**, **Ctrl+Enter** and plain **Enter** when Enter-to-send is on.
- **Voice** - used by push-to-talk dictation into a conversation and by spoken requests routed to a conversation.

**Queue** waits for the running answer and any earlier queued messages, in the order you sent them. **Stop and send** stops the running answer and sends your new message next; earlier queued messages keep their order behind it. Choosing Stop and send is your consent to stop that answer; there is no extra confirmation ([decision](../Design/Decision_Register.md#send-while-an-answer-is-running---2026-11-29)).

The small arrow beside **Send** offers both choices for one message without changing the default. To override the Voice default for one spoken request, start it with:

- "stop and …", "stop this and …" or "instead, …" to stop the running answer and send;
- "queue this …", "queue, …", "after this, …" or "when you're done, …" to queue.

Kora removes only that leading phrase; the rest of your request is sent unchanged. The routing review shows which choice applies before you send.

If stopping is not accepted (for example the answer is already finishing), your message stays queued behind it and the status says so; use **Stop this answer** if you still want to cancel it. A stopped answer that fails for another reason, and any manual or recovery hold, still holds queued messages until you choose **Resume**. If the saved defaults are unavailable, **Send** refuses and asks you to choose from the arrow or repair the setting; nothing is guessed ([preference owner](../src/Kora.Application/Configuration/PromptSubmissionConfigurationService.cs)).

## Independent ordinary conversations

In Settings, **Conversations working at once** lets you choose a maximum of **1** or **2** (default **2**). The choice applies when changed.
Refresh is in the card's top-right cog menu, named **Ordinary conversation execution maximum actions** for accessibility. Its **Refresh ordinary conversation execution maximum** action keeps the same private-host admission as Review; an unavailable preference leaves the controls disabled. Opening the menu changes no preference. Reviewing or saving starts no work and cancels no work ([shared preference workflow](../src/Kora.Application/Configuration/ConversationExecutionConfigurationService.cs)).

Equivalent original typed or activated commands are `get settings.responses.execution.execution-maximum`, `review settings.responses.execution.execution-maximum to 1` (or `2`), `confirm settings.responses.execution.execution-maximum`, and `cancel settings.responses.execution.execution-maximum`.
Confirmation must use the original review's channel and current private host admission; call restrictions still apply. Assistant answers cannot confirm this preference ([command route](../src/Kora.Application/ViewModels/MainViewModel.ConversationExecution.cs)).

This is **desired demand, not qualified effective capacity**. A saved two does not make an unavailable provider ready or prove independent transports, account capacity or hardware readiness.
Each explicitly submitted Active conversation still requires its own current host/provider/resource admission. Unknown resource costs stay exclusive; the production composition does not supply two-transport qualification ([resource contract](../Design/Work_Management.md#ordinary-session-resource-allocation-implementation)).

Submit an original request explicitly in each independent Active session. Its running-work panel reports factual host waiting/running status, including the last resource check's configured/captured maximum, qualified/effective ceiling, lease/wait counts and blocker.
These are admission observations, not model text or completion estimates. **Cancel** addresses only that displayed request; **Cancelling** is not terminal until its actual provider resources join ([conversation status](../src/Kora/SessionsViewModel.ConversationCancellation.cs)).

A lower maximum never cancels executing work. Waiting requests use the smaller of their captured maximum and the current confirmed maximum; raising the setting does not expand old captured budgets.
An earlier reservation cannot bypass that maximum if another session started first. Cancelling work still counts as executing until its provider physically joins.
There remains one executing turn per session, with the existing pending FIFO unchanged. Failed or unconfirmed preference evidence holds new admission until explicit inspection/refresh, without releasing active resources ([allocator](../src/Kora.Application/Dependencies/RuntimeResourceAllocator.cs)).

## Local records and privacy

Kora keeps task records, diagnostic records and security records on this device.
Diagnostic and security records do not include your content.

These record files are **not encrypted**. Administrators and other apps running
under your Windows account may read them, and copies remain readable. Windows
protects saved credentials separately; that does not encrypt the record files.

Storage limits apply to new records only. Existing records keep their recorded
dates, and cleanup may happen later than the selected limit. Security, task and
session records are not automatically deleted. A storage limit is not
confirmation that records have been removed.

## Preference Changes and Recovery

### Undo the last registered settings change

Settings has no undo buttons; you can change a preference back directly on its Settings page. For registered appearance/presence preferences, summary caps, Kora volume, ordinary response mode and response timeout, you can also type **undo the last settings change** to review the exact current and previous preference, saved/default source and shared device-local scope. Then separately type **confirm settings undo**, or **cancel settings undo** to write nothing. Activated voice uses the current name, for example **"Kora, undo the last settings change"**. Review lasts 60 seconds ([shared undo workflow](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs), [command route](../src/Kora.Application/ViewModels/MainViewModel.RegisteredSettingUndo.cs)).

There is only one candidate from this run: the last confirmed registered appearance/presence, summary-cap, Kora-volume, ordinary response-mode or response-timeout change. Restoring a default removes the saved override; summary limits restore the exact previous pair. Undo is unavailable after restart or privacy/lifecycle closure, and cannot overwrite externally changed or unconfirmed preferences. A successful undo is a new audited save, consumes that candidate and offers no redo ([registered settings](../src/Kora.Core/Configuration/RegisteredSettings/RegisteredSettingRegistry.cs), [undo validation](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

Review by voice and confirm by typing, or review by typing and confirm by voice, without starting over. Appearance/presence undo requires complete spoken setting/current/prior saved-or-default readback through speech policy before voice confirmation; forbidden or failed readback refuses the spoken route. Voice-originated review keeps its consent, call restrictions and typed voice audit when confirmed by typing. Changed state requires fresh review ([shared owner](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

Only future eligible output changes. Undo does not replay speech, call an AI, restore microphone consent, listening, permissions or grants, change providers/devices/retention/security, or reverse external actions. If a save is unconfirmed, inspect the saved preference and audit before explicit recovery; Kora does not guess whether to retry or roll back ([scope and recovery](../src/Kora.Application/Configuration/RegisteredSettings/RegisteredSettingUndo.cs)).

Confirmation owns the write before audit or preference callbacks can run. Closing Kora waits for that write to finish; it does not promise rollback. If the original private host or native review closes during a failure, the late error does not replace the retired response or privacy-recovery panel. Inspect saved state and audit under fresh private admission ([operation lifetime](../src/Kora.Application/ViewModels/MainViewModel.RegisteredSettingUndo.cs)).

Settings uses plain-language labels and short status summaries. For example,
**Logging** describes diagnostic and security record storage without naming the
database, and **Models** shows AI service and model choices rather than raw
configuration data. Saved values, defaults, unavailable settings and recovery
instructions remain distinct. Advanced typed commands retain their existing
option IDs and structured output.

### Review an assistant appearance suggestion

In a local UI conversation, ask for a theme, native reader text scale or presence
suggestion. An admitted model can answer with one exact `set settings.appearance.theme-and-reading.theme
to dark` (also `system` or `light`) or `set settings.appearance.theme-and-reading.reader-text-scale to 125`
suggestion, using the registered reader percentage range. For a less distracting
presence, the complete answer can be `set settings.appearance.presence.movement-speed to 50` or
`set settings.appearance.presence.show to false`. The existing presence timeout,
size, dot size/density, speech scaling and speech scale amount are also supported;
see the exact [registered IDs, types and bounds](setting-proposals.md).
Presence answers require exact lowercase IDs and syntax, canonical decimal
integers or `true`/`false`; no aliases, batches or commentary.
Experimental renderer selection is excluded. This answer is inert
text, never a command or permission to write. Other answers remain readable
but cannot be used as appearance suggestions.

Choose **Review setting suggestion...** on that exact assistant answer in
Sessions or the compact conversation. The native review shows the exact current
value, whether it is saved or default, proposed value, units and shared
device-local scope. Separately choose **Apply setting change** to
save just that option, or **Cancel setting review** to change nothing.
Successful saves use the same shared validation, audit, persistence and live
appearance refresh as Settings, including hiding a disabled presence and updating
its existing animation settings. Speech scaling changes animation only, not
speech output or permission. Failed or stale saves are reported; review
again rather than automatically retrying.

The exact active original session, answer source, private host ownership and
local input must remain eligible. Switching sessions, changing the source,
closing the presentation, privacy/ownership changes or call-policy changes
revoke review. Native controls retain their source restrictions; the [exact per-setting commands](setting-proposals.md#exact-per-setting-commands) additionally support original typed/current-name voice review with policy readback. Protected calls refuse those command routes; UI confirmation does not relabel a voice
request. Unqualified or unavailable models remain unavailable and cannot
produce a reviewable successful answer. No provider is enabled by this feature.

The same [registered-setting review](setting-proposals.md) handles the existing
spoken-summary and Kora-volume suggestion families without expanding settings
or granting model write authority. Only one native review is active at a time.

For one supported preference, a retained answer may also propose exactly `reset <exact ID>`, with no default value supplied by the model.
The same review shows the owner's actual reset outcome and provenance before a distinct fresh confirmation; see [single Reset proposals](setting-proposals.md#propose-one-reset). It does not reset a category, consent, providers/devices, grants or retention.

### Review a response-timeout suggestion

Ask for the existing response-window hide delay in an Active conversation. One admitted answer is `set settings.appearance.response-window.response-timeout to 15`: an exact canonical integer from 1 through 60 seconds, default 5. This is not a provider/request deadline ([preference](settings-appearance-and-voice.md#independent-visibility-timeouts), [registered values](setting-proposals.md)).

Choose **Review setting suggestion...** on that exact answer in either conversation window, or type `review response timeout suggestion` for the host-pinned successful answer. Activated voice uses the current name, for example **"Kora, review response timeout suggestion"**. Review shows current/proposed seconds, saved/default provenance and shared device-local scope; it saves nothing ([shared review](../src/Kora.Application/Configuration/AppearanceSuggestionReview.cs)).

Separately choose **Apply setting change**, or use `confirm response timeout change`. Use **Cancel setting review** or `cancel response timeout review` to write nothing. Reviews expire after 60 seconds and recheck source, preference, host/privacy and original-channel call admission. A UI click cannot relabel a voice request as native authority ([command route](../src/Kora.Application/ViewModels/MainViewModel.ResponseTimeoutSuggestions.cs)).

Always show, presence timeout, questions, approvals and response action links retain their existing visibility behavior. No response is regenerated or replayed, and no provider deadline, microphone consent or other setting changes. Unconfirmed saves require explicit Settings/audit inspection, not automatic retry or a rollback claim. A confirmed change supports the [shared one-change undo](#undo-the-last-registered-settings-change).

### Navigate without changing a preference

The [seven exact Settings-tab commands](commands.md#open-an-exact-settings-tab) select Appearance, Speech & audio, Responses, Sessions or Calls in this same singleton window.
`open microphone settings` and `open audio settings` only navigate to Speech & audio; microphone choice, consent, listening, provider Refresh and all Save/Apply actions remain separate explicit native controls ([controller](../src/Kora/SettingsWindowController.cs), [named tabs](../src/Kora/SettingsWindow.axaml)).

Opening Calls does not activate manual-call mode. Opening Responses does not replay or reveal retired private content.
Navigation preserves unsaved fields and pending questions/approvals; unavailable or stale admission is reported in the transcript without opening a substitute tab ([workflow](../src/Kora.Application/ViewModels/MainViewModel.SettingsSectionNavigation.cs), [tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.SettingsSectionNavigation.cs)).

Admitted exact/native preference workflows show saved/default/unavailable
provenance, desired/effective values and revisions. Highlighting or opening
a control is not Save. Writes require current original-user/host/session/
privacy/call admission, required audit, atomic persistence/readback and
completed control evidence. Protected/Unknown original-voice mutations need
a new eligible typed/native request; later UI confirmation cannot relabel them.

Stale choices need fresh inspection. Corrupt/inaccessible/unconfirmed saved
state is unavailable, not a default. A write can precede failed terminal
evidence: inspect saved state and receipts, explicitly repair, then refresh.
Do not retry blindly, claim rollback or use ordinary Refresh to clear an
unconfirmed marker. Reset affects only the named option. No preference change
grants consent/approval, replays retired speech or enables a gated capability.
Legacy process-local overrides are labelled separately below.

Appearance controls persist preferences and requested/terminal audits on background workers, with confirmed values published back to the UI. Rapid edits retain only the latest pending absolute value for each option ([appearance workflow](../src/Kora.Application/ViewModels/MainViewModel.Appearance.cs)).

Pending changes recheck their original private-host admission before persistence; handoff refuses during an active write and normal exit awaits it. A queued value is not a saved preference ([commit admission](../src/Kora.Application/Configuration/AppearanceConfigurationService.cs), [exit](../src/Kora.Application/ViewModels/MainViewModel.cs)).

During an owned save, new reader admission waits for confirmation. Existing Evidence content keeps its last confirmed typography with private-content checks still active ([Evidence](../src/Kora/EvidenceWindow.axaml.cs)).

Captions temporarily hide without reviving a retired source. Unavailable or failed preference evidence still retires presentation ([captions](../src/Kora/SpeechCaptionWindowController.cs)).

Window placement, response-window options, muted-output fallback and legacy model-preference writes now await worker-side atomic persistence and required audits. Native changes coalesce by control, so a queued absolute position replaces an older queued position, not an unrelated option ([preference workflow](../src/Kora.Application/ViewModels/MainViewModel.Preferences.cs)).

Model execution and reusable grants remain unavailable during a model-preference commit ([model gates](../src/Kora.Application/ViewModels/MainViewModel.Communication.cs)).

An unconfirmed write holds model admission for the run; inspect saved state and receipts before restarting. No rollback or automatic retry is claimed ([preference admission](../src/Kora.Application/ViewModels/MainViewModel.Preferences.cs)).

Response text and settings remain responsive while bounded audio endpoint discovery runs on a worker ([output discovery](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).

Closing the host or changing topology retires an in-flight discovery without publishing its late metadata or starting playback. Disposal still joins the worker; retirement alone is not a discovery failure ([lifecycle regressions](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.AsyncBoundaryFailures.cs)).

Playback waits for discovery and rechecks privacy and response identity. Voice-only window reveal waits for the observed output fallback; a late result cannot reveal a newer or locked response ([response workflow](../src/Kora.Application/ViewModels/MainViewModel.cs)).

Grant and power-proposal preparation awaits requested audit persistence before exposing an actionable proposal. Retirement removes UI authority immediately; grant publication and consequential dispatch still await successful terminal audit ([approval workflow](../src/Kora.Application/ViewModels/MainViewModel.cs)).

New input, Hide, cancellation, concurrent revocation or changed admission can retire a preparation or continuation while its receipt is pending. A completed receipt cannot restore a newer revocation ([race tests](../tests/Kora.Application.UnitTests/ViewModels/MainViewModelTests.ApprovalResponsiveness.cs)).

Voice-consent persistence runs on a worker. Withdrawal invalidates capture and starts device release before waiting for disk; a later explicit withdrawal is serialized after an earlier grant and cannot be overwritten by its late UI continuation ([consent workflow](../src/Kora.Application/ViewModels/MainViewModel.VoicePrivacy.cs)).

## Read-only audit shortening preview

In **Settings > Logging**, explicitly select **Proposed security record storage
days**, then **Preview affected security records**. The value
must be 30–365 days and shorter than the current confirmed saved/default value.
Selecting or previewing does not Save or change existing records.

The result separately reports required-authority audit and diagnostic-audit
projection status, newly-due count and affected committed/proposed-due UTC
ranges. Newly due means the proposed deadline is at or before the fixed preview
cutoff while the original deadline is still later. Already-due records are not
counted again. A complete zero has no range. Incomplete or Unavailable is not
zero; no truncated count is shown. No event content or identities are displayed.

Edits, Refresh, saved preference/store changes, private/lock/owner/desktop/call
changes, cancellation, failure and closing Settings retire the preview. It also
expires after 30 seconds; explicitly Preview again. There is no automatic scan.
**Apply-now, audit deletion and pruning remain unavailable.** Existing future-only
Save/Reset controls are separate and unchanged.

## Routine notice quiet mode is run-only

In the already-open **Sessions** window, select an exact session and use **Mute routine notices until Kora closes**. This one choice suppresses first Work/Maintenance notices before fatigue accounting and hides their notice rows. **Unmute routine notices** and **Reset routine quiet to Off** clear it. Default is Off on every Kora restart; there is no saved setting or scheduled duration.

Status reports On/Off, omitted routine rows and suppression/no-replay reasons separately. Failures, Attention, mandatory safety/recovery output, questions/approvals and authoritative work/queue/status/citations remain unchanged.
Clear admits future new notices only; old muted records can be passive `RoutineSuppressedNoReplay` status, never deferred backlog or speech. Unknown/private/closed/stale/audit/storage state refuses with explicit recovery.

This does not change speech/listening/captions, call/privacy policy, approval authority or work. Quiet-hour schedules, multi-session reminders, proactive speech and broad model/typed quiet settings remain unavailable. Existing [exact event commands](commands-records-and-devices.md#trusted-local-events) remain separate; a suppressed routine event cannot be deferred into a replay.

## Per-session retention status and hold

### Read-only hypothetical policy preview

In **Settings > Sessions**, change the archive or deletion days. The sessions the new limits would affect are previewed under the fields, and the change is saved when you press Enter or leave the field. The proposal must have archive before deletion, within the existing 1-365 day policy bounds ([proposal controls](../src/Kora/SettingsWindow.axaml)).

Complete separates hypothetical newly due archive/delete counts from already-due recorded deadlines and kept, work-held, unknown-hold and removed exclusions. Deletion takes precedence over archive.
Question status is not read from private payloads, so retained questions are conservatively excluded as unknown. These are not cleanup eligibility or storage-removal forecasts ([aggregation and metadata reader](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.RetentionPlanner.cs)).

Incomplete or Unavailable means **no aggregate**, not zero. The bounded metadata scan has finite candidate/encoded-byte/time limits.
It expires and retires on edits, source/policy/preference or private/owner/control changes, refresh, close, cancellation or timeout. Explicitly Preview again; there is no automatic replay ([planner lifecycle](../src/Kora.Application/Configuration/SessionRetentionPlannerService.cs)).

Preview never saves/resets policy, changes recorded deadlines, archives/deletes/holds sessions or revokes sources. Current policy remains future-only; implementation and deterministic validation do not enable broader capabilities or claim E/Q qualification ([implementation boundary](../Design/User_Configuration.md#read-only-hypothetical-session-retention-planner)).

Say `Kora, session retention preview archive 2 delete 30` to preview a proposed global policy without saving it. Replace Kora with the current assistant name. Use canonical integer days: 1 <= archive < delete <= 365 ([grammar](../src/Kora.Core/Commands/SessionCommand.Retention.cs)).
Kora speaks the proposed and current limits, estimated newly due archive/delete counts and already-due counts. No conversation titles or content are spoken. Counts are estimates, not a promise of cleanup. No confirmation is needed because nothing changes. To save, use **Settings > Sessions** or the separate policy review below ([preview route](../src/Kora.Application/ViewModels/MainViewModel.SessionRetentionCommands.cs)).
Forbidden speech, protected calls or changed private access, ownership, controls, source or policy refuse the voice result. The preview expires after 30 seconds; request a fresh preview or inspect it in **Settings > Sessions**. There is no replay ([planner lifecycle](../src/Kora.Application/Configuration/SessionRetentionPlannerService.cs)).

### Review and save the future policy by voice

Say `Kora, session retention policy review archive 2 delete 30`, or `Kora, session retention policy review default` to restore archive after 1 inactive day and deletion after 30. Replace Kora with the current assistant name. Days must be canonical integers with 1 <= archive < delete <= 365.

Kora reads back the current and new days and the estimated newly due archive/delete counts. If counts are unavailable, Kora says so; unavailable does not mean zero. No conversation titles or content are spoken. Nothing has changed yet.

Reply exactly `session retention policy confirm` or `session retention policy cancel` in the automatic reply window. With **Automatic voice replies** off, say the full command with the current assistant name. You can also type the exact confirmation for the open review. The review is single-use and expires after 60 seconds. A generic "yes" does not confirm.

Saving applies to future runs only: new sessions use the policy, and existing deadlines change only after activity. Saving does not run cleanup or immediately archive or delete conversations. Changed policy, private access, ownership or call state, forbidden or incomplete readback, and protected calls refuse confirmation. Start a fresh review after restoring access. Confirmation keeps the original review's voice audit channel even when typed; native Settings controls are unchanged ([policy review](../src/Kora.Application/ViewModels/MainViewModel.SessionRetentionPolicyVoice.cs)).

### Exact existing session controls

These are **Sessions** controls, not global preferences:

- Refresh retention / Read exact ID retention - Recorded activity/due/kept/purged/hold metadata only; never resumes, renews activity or cleans up
- Keep this session / Use ordinary retention - Exact ID/generation/date review followed by native confirmation or policy-admitted spoken confirmation; ordinary retention retains original due dates
- Preview confirmed policy for this conversation / Confirm apply-now and disclosed action - One ordinary idle conversation; old/new local-time deadlines and immediate action review, then separate native or policy-admitted spoken confirmation
- Attach / inspect / replace / remove retained attachment - One immutable UTF-8 text/Markdown file per session, 256 KiB including BOM, sixteen retained profile files, no eviction

Keep stops automatic archive/delete only, not execution or egress checks.
For voice, say `Kora, session retention review <session-id> keep` (or `ordinary`), then `Kora, session retention confirm <session-id> <review-id>` using the returned exact IDs within 60 seconds.
With one conversation selected in Sessions, use `session retention status selected`,
`session retention review keep selected` (or `ordinary`),
`session retention confirm selected` or `session retention cancel selected`.
The selected confirmation uses only that conversation's held review, not a
newer GUID review. Voice requires the current assistant-name prefix and a
complete spoken readback; missing or changed selection refuses. Typed
confirmation retains the existing native review rather than silently changing
the hold ([selected routing](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedWork.cs),
[retention confirmation](../src/Kora.Application/Hosting/SessionRetentionCommandService.cs)).
For voice, Kora opens the native review and reads back the session name, ID, hold choice and unchanged archive/delete dates in local time before committing on the original voice channel.
Forbidden or incomplete speech, protected calls, changed source/state or expiry refuse the spoken change; the native review remains available. Confirmation is one-shot, with no automatic retry or apply-now cleanup ([confirmation workflow](../src/Kora.Application/Hosting/SessionRetentionCommandService.cs)).
For apply-now, first refresh confirmed session preferences in Settings, then select one conversation (or read its exact ID retention metadata). Preview is read-only. Confirmation changes only that conversation's policy/deadlines from its original activity; any reviewed due archive or deletion executes now, not on an unreviewed later tick ([single-conversation workflow](../src/Kora/SessionsViewModel.RetentionApply.cs)).

For voice apply-now, refresh that conversation's retention metadata, then say `Kora, review session retention-apply <canonical-D-guid> <positive-generation> <nonnegative-metadata-revision>`. Use its exact ID, generation and current metadata revision, not its name or list position ([command grammar](../src/Kora.Core/Commands/SessionDispositionReviewCommand.cs)).
Alternatively, select that conversation in Sessions and say `Kora, review session retention-apply selected`, using your current assistant name. Kora reads the selected conversation's name before opening its exact preview. No selection, selection changes, window closure or model replacement refuses the capture; no name matching is used ([selected target](../src/Kora.Application/ViewModels/MainViewModel.SessionSelectedTarget.cs)).
Confirm separately with `confirm session retention-apply selected` for the same open review, with the current assistant name outside the automatic reply window. Typed selected forms are also accepted; the GUID forms and all retention safeguards remain available ([review and confirmation](../src/Kora.Application/ViewModels/MainViewModel.SessionDispositionReview.cs)).
With **Automatic voice replies** on, Kora reads the complete native preview aloud: the conversation ID, action (`DeadlinesOnly`, `Archive` or `Delete`), old/new archive and deletion deadlines, fixed cutoff, expiry and affected inventory. Dates match the local-time display. A deletion readback includes what is removed and which independent copies remain ([native preview](../src/Kora/SessionsViewModel.RetentionApply.cs)).
Confirm separately with `confirm session retention-apply <same-id> <same-generation> <same-metadata-revision>` in the one reply window, or say the full command with the current assistant name. You can also click **Apply now** on the same reviewed plan after complete voice readback. With automatic replies off, the explicit voice confirmation reads the preview before applying it. A native review remains available ([voice review and confirmation](../src/Kora.Application/ViewModels/MainViewModel.SessionDispositionReview.cs)).
Forbidden or incomplete speech, a protected call or a changed review refuses voice confirmation. No conversation content is spoken. The review expires after 30 seconds; confirmation is single-use and keeps the voice audit channel, including when you click to confirm a voice-opened review ([application gate](../src/Kora.Application/Hosting/SessionRetentionApplyService.cs)).

Kept, removed, live/queued/question/Unknown/unavailable work, held unsent input or uncertain resource/copy state cannot be confirmed. Changed policy, source, inventory, selection, private ownership/call state, expiry or due-action cutoff requires a fresh review. Cancel makes no changes. Unknown commit/copy completion needs durable inspection, not retry or rollback assumptions. Perpetual grants, audit/diagnostics and original/external files have independent lifetimes ([scope and recovery](../Design/User_Configuration.md#explicit-single-conversation-apply-now)).
When ordinary inactivity deletion becomes due, completion includes rebuilding
owned SQLite content previously freed by older revisions and clearing its
committed journal. A storage/copy-verification failure after revocation leaves
deletion incomplete, not rolled back; the existing maintenance path retries
cleanup without replaying work. This does not erase exports, provider copies,
independent audit/diagnostics or unowned data, and is not forensic erasure.
Unknown/removed/purged state refuses; stale or uncertain commits need fresh
inspection/review. Original files are never modified. Attachment replacement
has a new source identity; uncertified committed copies remain held.
See [Sessions and lifecycle](windows-and-tray.md#minimal-durable-sessions),
[attachment commands](commands-records-and-devices.md#attach-one-text-file-to-an-exact-session-native-only)
and [retained metadata](windows-and-tray.md#retained-session-attachments-metadata-only).
No typed/voice/model attachment capture, global keep, bulk apply-now or forced cleanup
is delivered; [single-conversation apply-now](#exact-existing-session-controls) uses a separate exact review and confirmation.

## SQLite diagnostic retention

**Settings > Logging** provides **Refresh diagnostic settings** and **Save
diagnostic storage limit**; the card's top-right cog offers **Reset diagnostic
storage to 30 days**. The single `settings.logging.diagnostics.sqlite-diagnostic-retention-days` option accepts
an exact integer **1–365**, default/reset **30**. Discovery/status shows saved or
default provenance, desired/effective days, fresh revisions and explicit recovery.
The [exact typed/current-name activated commands](commands-records-and-devices.md#sqlite-diagnostic-retention)
call the same host workflow; configuration is not a model tool or effect grant.

Only newly committed **ordinary SQLite** logs, completed spans and their owned
links use the confirmed policy. Existing deadlines never change, including
across restart. **Apply-now and immediate deletion are unavailable.** Saving
or resetting does not run pruning or change cleanup scheduling.

Independently configured audit retention, daily files **30 days/30 files**,
session/session/history, every approval and every grant are unchanged by this option.
Perpetual grants never expire or undergo time retention/eviction. Future
session/history suggestions are not current configuration options.

Writes require original local input, owning unlocked host/privacy/call/input
revalidation, independent host-resolved diagnostic session/generation, exact
proposal/revisions, required typed audit and atomic durable save/readback.
Closing/replacing the native surface invalidates its callback; no pending exact
question/approval is answered or replaced. Corrupt or unconfirmed preferences
stay unavailable across restart: inspect saved state and audit/intent receipts,
explicitly repair and refresh. No silent default or automatic marker clearing.
Ordinary SQLite delivery reports an explicit gap while independent file and
required audit paths remain separate.

The separate **Preview a shorter diagnostic storage period** section lets you
choose fewer days and select **Preview affected diagnostic records**. Choosing
days alone does not scan or save. The preview separately counts diagnostic
records, activity records and activity connections that would become due at the
preview time. Security records and sessions are excluded. Incomplete or
unavailable checks show no count for that source; the preview expires after
30 seconds and can be cancelled or cleared. It never saves settings or deletes
records, and does not guarantee complete conversations or permanent removal
from storage. Save and Reset still affect new records only.

Diagnostic and security-record previews stop observing changes for presentation
once their scan or result has been retired. Background log writes must not
continually refresh Settings or schedule more UI activity. Source changes still
invalidate an active scan or result immediately; a new preview requires an
explicit action.

## Future-only audit retention

**Settings > Logging** also provides **Refresh security record settings** and
**Save security record storage limit**; the card's top-right cog offers
**Reset security record storage to 90 days**. `settings.logging.security-audit.audit-retention-days` admits
canonical integers **30–365**, default/reset **90**; typed/current-name
ACTIVATED get/status/set/reset use this same workflow. `list logging settings`
reports both complete admitted options and saved/default/effective provenance.

Only NEW committed required authority audit and independently qualified SQLite
diagnostic audit projections use the confirmed days. Their source identities
remain distinct; neither diagnostic projections nor daily files become
permission authority. Existing audit deadlines, payloads, hashes and citations
stay exactly unchanged across restart and migration. **Apply-now, immediate
deletion and audit pruning are unavailable.** Save/reset never runs cleanup.

REQUESTED and terminal preference receipts use the prior policy; activation
follows required audit, atomic save/exact readback and durable intent outcome.
The separate durable unconfirmed marker prevents activation after lost
evidence or late admission/confirmation failure. Corrupt/unknown/pending data
refuses, never silently falls back to 90. Inspect saved state and audit/intent
receipts before explicit repair and refresh. At startup, unconfirmed audit
policy refuses authority recovery/writes; in-run failure shows held native
status without replay. Native hide/reopen/dispose invalidates old callbacks.

Audit days are not grant lifetime. All grant records and existing
validity/scopes remain; Perpetual records have no expiry/retention/eviction.
Session/session/history, approvals/tasks/questions, ordinary SQLite
**1–365/default-reset 30**, daily files **30 days/30 files**, resource/call/audio
behavior and cleanup schedules are unchanged. No full retention-cleanup,
forensic/encryption or installed/native/acoustic qualification is claimed.
See the [canonical bounded contract](../Design/User_Configuration.md#delivered-bounded-future-only-audit-retention-r10r04).

## Release maintenance (notify-only)

Open **Settings > Maintenance**. Update-check settings apply when changed.
This is metadata review/browser navigation, not an installer or updater.

- Production / Preview - Stable only / explicit published-beta opt-in; no drafts
- Public metadata checks for this run - Off by default, unsaved; separate network permission
- Check canonical releases - Initial check, then six hours plus jitter and failure/rate-limit backoff; respects the current deadline
- Review this exact verified release - Displays version/source/architecture/digest/canonical page and unsigned disclosure
- Open reviewed canonical release page - Requires fresh exact review; browser navigation is not download/install approval
- Snooze this version (24h) - Current run and exact fresh Available notice only, never safety/approval prompts

Failed/expired/changed/private/call-held results retire review and cannot open.
Unavailable/Unknown/RateLimited are not verified current; a prior success stays
historical and becomes stale after six hours. Recovery does not replay checks.
Only bounded metadata/manifest bytes are fetched, not application/source/setup.
Hashes are not publisher signatures; x86 has no installer qualification.
See [cached command/status reference](commands-records-and-devices.md#exact-cached-release-maintenance).
Cached status/review/snooze cannot grant network permission or perform Check/Open.
Activated voice can separately review **maintenance open**, **maintenance refresh**, **maintenance checks on/off**, **maintenance channel production/preview** and **maintenance interval 1-168 hours**, then say **maintenance confirm** in another utterance within 60 seconds.
Complete readback includes the exact external version/URL for Open, or the network host for checks; forbidden speech or changed privacy, ownership, call policy or target refuses the action. Settings remain run-only until saved natively ([voice review owner](../src/Kora.Application/Maintenance/MaintenanceCommands.cs), [readback and actions](../src/Kora.Application/Maintenance/MaintenanceViewModel.cs)).

## Models

Open **Settings > Models > For new chats** to choose a provider, then a model.
Each provider remembers its own model and options. Existing chats keep their
choices. In any chat, use the model picker to choose another available model
from any enabled provider, whether pinned or not. The overview shows
connected services you allow and keeps your saved choice visible if it stops
working. Expand **Models** in the sidebar to find **GitHub Copilot**, **Claude**
or **Ollama**, including services you haven't set up. If a saved service is no
longer supported, choose another provider explicitly. Kora won't switch for you.

The model-location controls set where Kora is allowed to use AI:

- **Allow on-device models** under **Ollama** is on by default. Answers come from the installed
  Ollama model chosen under **For new chats** or in a session's model picker, while Ollama is
  running. Turning it off cancels an in-flight local request and prevents
  later requests from reaching Ollama.
- The on-device service lists the models already installed in the running
  Ollama. In **Models > Ollama**, choose **Open readiness settings** to check
  the on-device setup, even if you haven't chosen a default model. Opening
  Readiness doesn't install anything. **Readiness > Install** downloads **qwen3:1.7b**. Use **Refresh Ollama models** in
  the **Ollama** cog menu after installing or removing a
  model. Listing reads only `127.0.0.1:11434`; it never downloads or starts a
  model. If the chosen model isn't installed, on-device answers are
  unavailable until you choose an installed one; Kora never picks another
  model or service for you. No model has passed Kora's answer-quality checks,
  so every on-device answer is labelled
  "Answered by the on-device model; check important facts."
- **Allow online models** under **For new chats** is off by default. This switch affects all chats. Sign in to Copilot or Claude under
  [Accounts](#accounts); Kora then sends their requests automatically and
  records each send. Enabling this permission neither signs in nor sends data,
  and there is no automatic cloud fallback.
- **Longest reply the on-device model can write** and **Longest reply Claude
  can write** set how much that model can write in one conversation reply:
  its answer, any script it offers to run, and the part of the script's
  output that goes back to it. Choose **Small (4 KB)**, **Medium (8 KB)**
  (the default), **Large (32 KB)** or **Extra large (64 KB)**; the choice
  applies when you change it and **Reset** in the row's cog menu returns it
  to Medium. A script the model writes can use up to half of the size, and
  up to a quarter of it goes back to the model from running the script; the
  whole report is still shown in the conversation
  ([Scripts the model offers to run](tools-and-built-in-skills.md#scripts-the-model-offers-to-run)).
  An answer can use the whole size, and the conversation keeps it whole.
  With Claude, each request may also be as large as the conversation needs
  at that size, up to the model's own limit. Larger sizes can use more of
  your Claude usage and make on-device answers slower. For the on-device model, Extra large works the
  same as Large: a 32 KB script and result beside the conversation wouldn't
  fit in the on-device model's memory. Each message uses the size saved when
  it starts, so a change applies from your next message. Copilot answers
  aren't affected. If a saved size can't be read, the row shows no choice
  and that model's messages stop with an error until you choose a size
  again ([preferences](../src/Kora.Application/Configuration/LocalModelReplySizePreferences.cs),
  [sizes](../src/Kora.Core/Dependencies/ModelReplySizes.cs)).

These device-local choices are applied immediately and retained across
restarts. Exact built-in commands remain available when both choices are off.
Use **which models are enabled**, **enable/disable local models**, or
**enable/disable hosted models** as typed or activated voice commands to read
or change the same settings. Model-setting writes are security audited.

The **For new chats** provider and model controls save your preferred service and
model. They do not install a runtime, enable answers or approve transmission.
Reviews for a provider switch, memory use or file-based answers retain their
own availability and consent requirements.
Enabling a model location is not permission to upload clipboard/file
previews, persist memory or bypass action approval. There is no automatic
provider fallback or confidence-based handoff.

### Accounts

In **Settings > Models**, select the service in the sidebar to see its sign-in status and available actions.
If that service is allowed and has no current model list, Kora checks it when
you open its page. Online checks use the service's saved sign-in. You don't
need to set a default first. A saved sign-in doesn't guarantee a list can be
retrieved. The page shows when it's checking, the result and the last check time.

For **Ollama**, **Ready** in Readiness means the installation check passed.
Kora separately verifies the running app and its installed models before offering
them. If that check fails, the list is unknown, not necessarily empty. Check
**Open readiness settings**, then use **Refresh Ollama models** in the cog menu.
Neither check starts Ollama, downloads a model or sends it a request for an answer.

- **Claude**: **Sign in to Claude** opens a private window where you paste a Claude API key. Kora checks it with Anthropic, then saves it in Windows Credential Manager for your Windows account. When signed in, the button becomes **Sign out of Claude**, which deletes the saved key. See [Claude sign-in](claude-requests.md#sign-in-to-claude).
- **GitHub Copilot**: Choose **Sign in with GitHub** and approve the request in your browser. If the code expires, choose **Sign in with GitHub** again. If the CLI is missing or too old, choose **Install GitHub Copilot CLI** or **Update GitHub Copilot CLI**, then **Install and verify** first. When signed in, Kora shows your GitHub username beside **Sign out**. **Sign out** immediately removes the sign-in from this PC and stops Copilot in all chats. See [Install the GitHub Copilot CLI](copilot-requests.md#install-the-github-copilot-cli) and [Sign in with GitHub](copilot-requests.md#sign-in-with-github).

Sign-in and sign-out require your clicks. The `sign in settings.providers.default-service` command opens the GitHub Copilot page in Settings or the Claude sign-in window. It never signs you out or starts GitHub authentication. When a session uses an online service, Submit sends its requests automatically and records each send in the audit log.

### App default service and desired profiles

**Settings > Models > For new chats** starts with **On-device (Ollama)** if Kora detects a supported installation, otherwise **Not selected**. Detecting Ollama does not mean a model is ready or give Kora permission to use it.

1. Under **For new chats**, choose a **Provider**. Kora saves that choice and shows the model, thinking level and conversation size you last saved for that provider. If there is no saved model, Kora won't pick one for you.
2. Expand your current model or **Choose a model**. Search this provider's models and pin any you want to find quickly in chats. Pinning, searching, opening a provider's setup page and refreshing never select a provider or model. If pins can't be read, use **Reset pinned models** in the chat picker.
3. Pick a model. Kora keeps your saved thinking level and conversation size when offered, otherwise uses the only option or the provider's marked default, such as **Provider default (Medium)**. If there are several options without a default, choose one below. Kora saves the model once the choice is complete and marks it **For new chats**. When a conversation size publishes its limit, the page shows its maximum input size.

Kora checks model lists every 15 minutes while private access and model settings allow it. The overview and model picker use that list without starting another check.

Typed [individual edits](commands.md#inspect-or-change-app-provider-profiles) retain the saved other fields, app default service and other service tuples. A model edit never replaces incompatible reasoning/context IDs: use the complete draft/save above to choose all dependents explicitly. Missing/stale complete bases and changed selection/ownership/privacy/call/session/generation/app/account/catalogue state reject confirmation. No individual app field reset exists; selected-service tuple reset remains unresolved, not a substitute.

For ordinary on-device conversations, **Model default** lets the chosen model
use its own supported thinking behavior. It does not force thinking on for a
model that does not support it. **Off** still requests no thinking; models that
cannot honor that request may fail. Thinking and the answer share Kora's existing
limits, so a model can exhaust the limit before producing an answer.

When a conversation is visible, Kora upgrades old forced-Off settings only if it
can verify the same model and its original binding. It saves the upgrade through
the normal audited settings path without changing the model, other settings or
this session's online-processing permission. Older settings without that proof
stay unchanged; choose **Model default** explicitly to change them. An explicit
Off choice made with the new model settings remains Off. Strict skill, agent and
definition-authoring operations still require their supported Off profile.

To check one service, use its cog, for example **Refresh GitHub Copilot models**.
This doesn't switch providers. **Refresh selected service** in the **For new chats**
cog checks the current selection. Existing rows and your choice stay visible while it runs. If the
check fails, Kora explains it and keeps the previous list available only while
it is still valid for the same account. Nothing is selected or sent by refresh.

**On-device (Ollama)** offers the models installed in the running Ollama; choose one as the on-device default model or in a session's model picker. Copilot and Claude models appear after you sign in under [Accounts](#accounts); see the [complete Copilot guide](copilot-requests.md). Sign-in never reuses ambient machine credentials and does not qualify the runtime for production.

Status separates saved choices from models that are ready to use. Unknown, expired, retired, cross-service, changed-account or changed-catalogue values do not select replacements. **Reset default service** re-observes Local-if-installed/otherwise-Unset and retains all service tuples. **Clear model settings for this service** removes only that tuple and leaves it unresolved.

An unavailable saved default stays visible until you explicitly change it. Choosing an online default does not change **AI service mode for new sessions**, model access switches, or an existing chat's processing permissions. The mode dropdown loads its three choices automatically when Models is shown; it does not contact a provider or save anything.

This is independent of the unchanged **LocalOnly** `settings.providers.default-mode` safety default and existing bootstrap local-model switches. Only subsequent eligible provider-neutral policy turns consume profiles; app edits never reroute/cancel/retry an admitted turn or change the buffered local bootstrap reasoner.

Durable session inheritance/overrides use the separate Sessions controls below. Generic unscoped “Use Claude” and one-turn directives remain deferred; existing [app-scoped commands](commands.md#inspect-or-change-app-provider-profiles) never alias session changes. Larger context choices cannot override Kora's limits. Failed/unconfirmed writes require inspecting saved state and audit/control receipts before explicit repair and refresh, not automatic retry.

Saving a Claude profile doesn't send anything. Settings-routed Claude answers are buffered; the implemented stream runtime requires separate exact-profile stream evidence, which signing in never supplies. See [Claude streaming runtime](claude-requests.md#native-text-streaming-runtime).

### Exact session provider overrides

In **Sessions**, select a chat, expand **AI service for this session**, then **Refresh** to see its saved choices and availability.

Reset a single field to the chat's starting choice, or select **Apply current new-chat settings once** to replace the chat's starting choices and clear all four overrides. Review the changes, then choose **Confirm**. Cancel or close to keep the previous choices. Later changes in Settings don't affect this chat. Chat choices never change Settings.

Choose one model, thinking level or conversation size at a time. The other two choices come from the chat's current model settings. If they aren't compatible, choose a complete model and options in the chat picker. Changing a picker invalidates confirmation.

A provider can remain selected even when unavailable. Model changes require a current list, available for Copilot and Claude only after signing in under [Accounts](#accounts). Changing the provider alone uses that provider's starting choices for this chat. If the account, available models or chat changes during review, Kora refuses the change rather than choosing a replacement.

Later edits affect future admitted provider-neutral turns only. Existing LocalOnly/handoff/envelope boundaries and the buffered local bootstrap reasoner are unchanged; no authentication, network/model call or egress is enabled. [Exact commands and recovery](commands.md#inspect-or-change-an-exact-session-provider-profile) share the same private durable session-policy workflow.

**Review pending exact provider handoff** opens local volatile original-user review of actual audited host-issued offers, never sample/model-supplied envelopes. Production has no qualified offers and reports unavailable. Choose an offer, then **Show full details** before explicitly approving context only, declining, cancelling or removing evidence.

Removal requires fresh review; close/expiry/privacy/ownership changes never approve. Complete context, evidence lineage/classification, identities/revisions, reason and destination are inert and bounded. No copy/export, content persistence/logging, grant or provider enablement is added ([handoff review](../src/Kora.Application/Dependencies/ModelHandoffReviewSession.cs)).

With the original conversation selected, **Kora, review provider handoff** opens the same review without taking focus and speaks only destination/provider/model/account, evidence count/kinds and reason, never evidence content. Separately **confirm provider handoff** or **decline provider handoff**; **remove handoff evidence 1,3** requires a fresh review. Protected calls and unavailable private speech refuse the voice route ([full interaction](commands-records-and-devices.md#native-exact-handoff-review)).

## Approvals

Exact-operation grants are managed in the **Permissions** view of the main window, not in Settings.
The legacy named model-action list, session/always preferences, verbal-approval
setting and model-action review controls are retired
([settings view](../src/Kora/SettingsView.axaml)).

An existing device-local `model-approvals.json` is ignored, whether valid or
malformed. Startup does not read, import, convert, overwrite or delete it; its
contents never become exact grants
([composition](../src/Kora/Program.cs),
[bootstrap regressions](../tests/Kora.Windows.IntegrationTests/DesktopBootstrapIntegrationTests.cs)).
Exact operation grants and session permission levels remain separate and unchanged.

## Permission grants

Open the **Permissions** view from the main window's side bar. It manages exact operation grants and device-local URI permission rules, distinct from legacy model-action preferences or Markdown named-action lists. Opening it does not import or promote those preferences.

It shows active **Always** grants and device-wide URI rules. Choose **Permissions...** in a selected session to additionally see that exact session's active grants, never another session's grants. **Show history** explicitly includes revoked/consumed records; Once records are available only in the selected-session history view. Changing this option clears the old results and requires Refresh.

Exact page retrieval and HTTPS MCP reviews offer **Once**, **This session** and **Always**. A matching saved grant is reused without another approval question. Always is not tied to the original request or session; This session is. Changed destination, delegated account, schema, arguments or implementation needs matching authority again. Revocation, ownership/privacy, authentication, current source and dispatch checks still apply; a saved grant does not make an unavailable operation available.

### Script permissions

When a script asks to use a program or website, or before a script runs, you
choose **Never**, **Allow once**, **Allow in this session** or **Always allow**
([how scripts ask](tools-and-built-in-skills.md#scripts-and-their-permissions)).
**Always allow** and **Never** choices are listed here, named by the program,
website or script they cover, with type **Program**, **URI pattern** or
**Tool** (a script). Scripts can't use files or folders yet, so they never ask about them;
file access rules are described under
[Script file-access rules](#script-file-access-rules). A **Never** choice shows the stored
scope **Never**. Choices for this session appear when you open
**Permissions...** from that session. Revoke a record to have Kora ask
again next time; revoking doesn't undo anything a script already did. In a
session set to **Approve all**, scripts aren't asked about, but **Never** choices
still refuse.

**Group permissions by** offers **None** (default), **Artefact type**, or **Artefact scope**. Scope here means **Built-in**, **Kora**, or **User**, not an operation grant's Once/Session/Perpetual lifetime. Grouping rearranges only the loaded exact-grant page and the URI rules shown alongside it, without reading more pages, changing policy or selecting whole groups. Changing grouping clears prior selection, inspection, history and revocation confirmations.

New host-issued records retain target metadata where known. Older or unclassifiable records appear under **Unknown**, without guessing from names or current files. URI patterns have type **URI pattern** and Unknown artefact scope: an external address has no local artefact ownership. Group labels/counts describe this displayed inventory, not global applicability or running work.

### URI permission rules

The shared inventory replaces the separate Network address list. Existing saved patterns, typed/voice commands, validation, audit and matching behaviour are preserved; no saved rule is converted to an exact operation grant. The common management model delegates enforcement and persistence to each grant kind's existing policy.

Enter an absolute HTTP/HTTPS pattern and choose **Add URI rule**, for example `https://*.example.com/*`. Host wildcards must occupy a complete DNS label; credentials and fragments are forbidden. Select exactly one URI row to inspect its canonical pattern, then choose **Remove selected URI rule**. Removing a URI rule does not revoke exact operation grants, stop running work or roll back effects. URI rows cannot join exact-grant revocation batches; mixed selections enable neither batch revocation nor URI removal.

**Clear all URI rules** preserves the former Network control: it clears only device-local address patterns, never exact operation grants or a selected group.

URI rules remain device-local, bounded to 64 patterns / 16 KiB total pattern bytes. Adding/removing requires the same owning unlocked host and no pending question/approval as the former Network controls. URI matching does not enable web access or bypass mandatory consent: local page retrieval still requires its separate exact permission grant. Exact-grant filters and Next do not filter or paginate URI rules. Storage/policy failures remain explicit; missing exact inventory is not presented as a successful partial refresh.

### Script file-access rules

Script file access is not available yet: no script can run in a qualified contained worker, so Kora never shows a file-access request and no file-access rule can be created. When it becomes available, the rules a request creates appear here as **File access** rows.

Each row shows the path, whether it covers one item or a folder and its contents, the script and source, the access (read, write or delete) and the answer: **Allow** (this run, this session or always), **Never allow** or **Denied this session**. Always-allow rows apply to that exact script revision; Never-allow rows apply to any revision of the script.

Select one row, then:

- **Remove selected file-access rule** ends that rule now. Removing a **Denied this session** row lets the request be asked again.
- **Narrow to a folder inside it...** opens the folder dialog at the rule's folder. Choose a folder inside it to limit the rule in place. Choosing the same folder, a wider folder or another location changes nothing; a wider rule needs a fresh request.

Removing or narrowing stops new file handles. A file or folder a script has already opened stays usable until the script closes it or its run ends. Only the first 50 file-access rules are listed, and Kora says so when more exist. File-access rows cannot join exact-grant revocation batches.

The removal workflow is implemented but remains unavailable until contained scripts
can create real rules. In the open private Permissions view, select only file-access
rows and choose **Review selected file-access rules**, or say **Kora, file access
rule batch removal review**. The frozen numbered review contains only the count,
access kinds, effects and exact-item/folder coverage, never paths or script names.
Separately choose **Confirm file-access removal** or say **Kora, file access rule
batch removal confirm**; **Cancel file-access removal** or **Kora, file access rule
batch removal cancel** discards the review. Either user channel may answer a review
prepared through the other channel. A spoken answer first requires a complete
permitted readback and a separate exact confirmation. If any selected rule changed
or ended, none are removed. A single selected rule also supports **Kora, file access
rule removal review**, followed separately by **confirm** or **cancel** in that same
command family. Voice requires original-user activation, private presentation and
permitted speech/call policy. Models and script invocations cannot use this route.
The existing single-rule **Remove** and **Narrow** controls are unchanged.

## Exact operation grants

Within **Permissions**, exact operation records retain their existing bounded inspection, history and explicit revocation controls ([native window](../src/Kora/ExactGrantsWindow.axaml)).

Optional native **Stored scope** defaults to **Any** within the current Settings/session view. **Stored status** is fixed to Active until **Show history** is selected, then defaults to Any. Empty **Action ID** and **Session ID** mean any recorded value within that view. **Clear filters** explicitly restores these defaults; Refresh is still required. All specified predicates must match; they search successive bounded storage pages, not merely the displayed page, and cannot widen the session boundary.

ActionId is exact ordinal/case-sensitive lowercase ASCII (letters/digits/dots/hyphens, 1–128 characters). Origin is an exact nonempty canonical lowercase D GUID. Do not add spaces, uppercase, shortened GUIDs or names: invalid values are explicitly refused, not normalized or replaced with an unfiltered read. Source and skill labels are not authority or inferred ActionIds.

The inventory summary shows matches, validated candidates, advanced predicate omissions, advanced-through ID and Next/end. Each request advances at most **50 stored rows**, validates at most **51 candidates including deferred lookahead**, and returns **50 matches / 64 KiB serialized record metadata** at most. Byte-deferred matches are not skipped; empty pages can have Next.

Next is signed for the exact filter digest, current private store lifetime, original committed audit sequence/hash and predecessor. Any audit-head change or invalid/foreign cursor requires explicit Refresh, never a silent reset. Restart needs a fresh query. Malformed/oversized/duplicate rows and invalid provenance fail even when excluded by your filters.

Changing any filter retires current results/selection/history and single/batch previews/confirmations immediately, cancelling and suppressing late old queries. Fresh inspection and separate explicit confirmation remain mandatory. Original-session filtering is correlation only; independent Perpetual records remain searchable after origin removal. Stored Active does not mean allowed or executed.

1. **Refresh** reads a bounded page (at most **50 records / 64 KiB**) from the current private store. **Next page** continues only that unchanged store snapshot; if it changes, refresh instead.
2. Select the exact approval ID and choose **View selected permission**. Review the current ID/revision, capability/source/skill, scope/original session/generation, creator/time/status, use count/last use/reason and SHA-256 binding identities. No raw parameters, scripts, credentials or provider bodies are shown.
3. For an Active record only, tick **I reviewed the exact displayed ID and revision** and press **Confirm: revoke this exact inspected ID/revision**. Only that unchanged exact record is revoked, audited and read back. Selection/close/privacy/ownership/control changes retire the confirmation; stale or already terminal records require fresh inspection.

For an explicit batch, select exact IDs from the current page with Ctrl/Shift, then choose **Review selected permissions**. Review EVERY enumerated ID/revision/scope/action/status and its safe binding/provenance. The complete serialized preview, including its identity, must fit **50 records / 64 KiB**; excess is refused, not truncated.

After inspecting one actual retained record, **Show history for this permission** opens a separate read-only list. **Next history page** scans the same finite committed snapshot, including zero-match pages. Limits are **50 envelopes / 64 KiB complete output**, **4096 scanned prefix rows / 5 seconds per request**, and **15 minutes** for the signed exact-ID/viewer/store continuation. Source, record, cursor or predecessor failures are explicit; refresh and inspect, never assume empty success.

History has its own **Committed event outcome** filter: **Any**, Requested, Succeeded, Failed, Denied, Cancelled or Unknown. **Committed event initiator** offers **Any**, System, LocalUser, TypedCommand, VoiceCommand or ModelSuggestion. Empty **Exact ReasonCode** means any; otherwise it must be an exact case-sensitive canonical lowercase ASCII audit identifier (letters/digits/dots/hyphens, 1-128 characters). Unknown enums/labels, numeric enum input, whitespace/case repairs and overlong reasons are refused, never normalized or treated as Any. All three predicates are AND and match only the authoritative committed `SecurityAuditEvent`; they do not search formatted rows, request origin or separately retained Requested review details. A Requested review paired with a Denied terminal event matches Denied, not Requested. Every loaded entry and its provenance/prefix are validated before exclusion.

Editing or clearing history filters performs no read. It immediately cancels old work and retires rows, Next, actionable inventory selection and single/batch review. Only the previously explicitly inspected inert exact target is retained; choose **Show history for this permission** again. **Clear history filters** restores Any/empty without reading. The summary distinguishes scanned prefix rows and nonmatching scanned rows; zero matches can still have Next. Continuation authenticates the outcome/reason/initiator digest, exact inspected grant digest/store identity, complete native viewer, read-admission identity/control revision, finite ceiling/digest and predecessor. Filter values stay volatile, never entering logs, preferences, database rows, activity tags, audit payloads, model/tool/speech context, clipboard or export. No review, approval or activity lifetime is renewed.

Only authoritative retained audit entries with exact typed grant membership are listed, including each atomic batch member's requested and committed revision/digest references. Rows show safe IDs, source/schema/sequence, time/deadline, action/outcome, explicit committed event initiator and original provenance, not scripts, parameters or provider/user bodies. The committed initiator is separate from request origin; separately retained Requested-review initiators and reasons are not displayed. Unrelated batch references are omitted with counts. Original sessions are provenance, not your current read authority.

**Retained envelope state** adds **Any**, **Present** or **ExpiredButPresent**; missing/unknown/unavailable segments are not complete committed envelopes. Optional **Committed from/until UTC** and **Due from/until UTC** bounds are inclusive and AND-composed with every other history predicate. Empty bounds mean Any. Nonempty bounds must be exactly `yyyy-MM-ddTHH:mm:ss.fffffff+00:00` (for example `2026-10-16T00:00:00.0000000+00:00`), with From <= Until independently for each range. `Z`, alternate offsets/precision, whitespace and repaired input are refused. Times come from the complete validated committed envelope, never Requested review or current grant creation time. Retention describes the retained deadline at the page's observation time, not deletion or current applicability. All five fields participate in the authenticated continuation query digest and the same passive edit/clear/cancellation/privacy rules above; they grant no grant, renewal, revocation, target, approval or execution authority.

**Exact committed audit correlation ID** is optional; empty means Any. **Committed approval metadata** explicitly selects **Any**, **Present**, **Absent** or **Exact**. Exact requires **Exact committed approval ID**; that field must be empty for all other choices. Both IDs require a nonempty canonical lowercase hyphenated D GUID, for example `12345678-1234-1234-1234-123456789abc`. Zero GUIDs, alternate formats, uppercase, whitespace and repaired values are refused. These predicates AND-compose with outcome/reason/initiator/retention/time on complete validated committed envelopes, and every choice/ID binds the continuation digest. Exact approval matches only the committed event carrying that exact ID, not requested grant references or separately retained Requested review. Absent means a validated committed event with no approval ID, not unknown/unavailable metadata. The same passive edit/clear/retirement/cancellation/privacy rules apply. Audit correlation and approval IDs are committed correlation metadata only: they cannot identify authority by themselves, approve, grant, renew, revoke, retarget or authorize execution.

Requested review is not a committed grant change, and committed use is not proof an action executed. Stored creation/last-use/count metadata does not create missing rows. Unlinked reviews/failed attempts, exhaustive history, current applicability and execution remain unavailable or unknown. Expired-but-present is a retained deadline, not physical removal; the observed snapshot is not forensic or tamperproof evidence.

**Exact committed request session ID**, **Exact committed request ID** and **Exact committed request task ID** are optional independent history fields. Empty means Any.
Each nonempty value must be a nonzero canonical lowercase D GUID (exactly 36 characters); uppercase, whitespace, alternate forms, malformed and overlong values are refused without repair ([authoritative parser](../src/Kora.Core/Authorization/ExactGrantHistoryQuery.cs)).

All three AND-compose with outcome/reason/initiator/retention/time/audit-correlation/approval filters and bind the complete continuation digest.
They match only retained committed envelope `HostRequest` metadata, not your current viewer, the original grant proposal/origin, separately retained Requested review or other changes.
Validation precedes exclusion; unavailable request metadata is not guessed ([committed reader](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ExactGrantHistory.cs)).

Typing or **Clear history filters** performs no read and immediately retires old rows/detail/Next and single/batch review.
Clear restores all three to empty/Any; choose explicit **Show history for this permission** to validate and read again. Errors use the operation status, without echoing entered IDs.
These are passive historical correlation, never session selection or approve/grant/revoke/renew/retarget/replay/execute authority ([history lifecycle](../src/Kora.Application/Interaction/ExactGrantsViewModel.HistoryFilters.cs)).

**Other committed changes Min/Max** and **Other requested grant references Min/Max** are independent inclusive count ranges. Empty means Any; all four bounds AND-compose with every existing history predicate and bind the versioned authenticated full-query digest ([query](../src/Kora.Core/Authorization/ExactGrantHistoryQuery.cs)).
Enter ASCII nonnegative integers from 0 through 2147483647, with Min <= Max per range. Negative/sign/whitespace/decimal/separator/undefined/overflow input fails explicitly without repair; the Int32 entry domain, not a new arbitrary cap, owns the upper limit ([entry](../src/Kora.Core/Authorization/ExactGrantHistoryEntry.cs), [shared parser](../src/Kora.Core/Storage/OptionalUnsignedDecimal.cs)).
These are counts of collateral change/review references on the complete validated committed envelope, not their identities/details/disclosure, execution, completeness, authority or grant/revoke/approve/replay permission ([disclosure](../src/Kora.Core/Authorization/ExactGrantHistoryPage.cs)).

Typing, **Clear history filters** or **Escape** retires rows/detail/selection/Next and review readiness without reading. Clear/Escape restore empty/Any, retaining only the inert inspected target; explicit Read is required.
Complete envelope/audit-prefix/provenance/count validation runs before exclusion, including beyond a full result budget within the same bounded prefix. Deferred matching rows are not skipped by continuation ([reader](../src/Kora.Windows/Storage/WindowsSqliteHostInteractionStore.ExactGrantHistory.cs)).
Existing cancellation/privacy/owner/control/source/stale fences remain; no persisted setting, new schema/source reads/logging or audit mutation is added ([filter lifecycle](../src/Kora.Application/Interaction/ExactGrantsViewModel.HistoryFilters.cs)).

Reading/selecting history does not execute, replay, export, copy, speak, approve or cancel anything, or renew session activity. It clears single/batch revocation review; **View selected permission** again before a new explicit confirmation. Closing/privacy/ownership/control/selection changes clear held rows and suppress late output.

Tick the separate **I reviewed EVERY displayed exact batch ID** confirmation and press **Confirm: revoke entire reviewed exact batch**. All unchanged Active targets and requested/terminal audit commit atomically, or NONE are revoked by the batch. A stale, missing, foreign, terminal or changed target requires fresh inventory/review. Reordering selection, changing pages or current control, privacy/ownership loss and closing the window invalidate the batch and late output.

Stored Active is **not** proof that an operation is currently allowed. Current applicability and already-running work are **unknown** in this window. Revocation denies subsequent exact-grant consumes; it does **not** stop or roll back an already-running effect. Missing/inapplicable data is not guessed. Failure or lost receipt certainty requires closing/reopening and fresh current inspection before any retry; no rollback is promised.

Perpetual records have no expiry/retention/eviction and remain inspectable/revocable independently after origin-session retirement, using a fresh CURRENT native control session. Removed scoped records are unavailable. No global **revoke all** scan, creation/edit/broadening, revival, export, current allow-decision explanation, tool/model invocation or generic voice/typed management is available. Direct lock/power and named-action gates are unchanged.

Filters are read-only native controls, not new tool execution descriptors or model/voice/typed commands. Resource/identity/destination/source/skill-name and current-applicability filters remain unavailable. Reads cannot mutate use counts or raw rows, change history membership, select/revive approvals, copy/export/speak/send content, renew session activity or trigger retention cleanup.

## Readiness and required tools

The setup queue checks local storage, setup record storage (SQLite internally), PowerShell 7 (`pwsh.exe`), and
Ollama/model inference on startup and refresh even when local model execution
is disabled, so readiness remains visible before it is re-enabled. A missing or unhealthy PowerShell
runtime shows a PowerShell setup task. The Readiness page shows each requirement once, with a
status marker such as **Ready** or **Missing**, without requiring an approval prompt. The
PowerShell and on-device AI model cards show a settings menu (the cog) with **Install** only when
they need action. **Install** in PowerShell 7's menu explains
the per-user winget installation and asks for explicit consent; installation
and a no-profile health check run only after approval. **Install** in the on-device AI model's menu
separately asks permission to install Ollama and download the pinned
qwen3:1.7b model; Kora checks its digest and actual inference before using
it. Setup shows an indeterminate progress bar while Winget and the runtime are
starting, then a percentage bar with readable MB/GB transfer totals while the
model downloads. After transfer, the same area explicitly reports local
finalization, digest verification, inference testing and readiness refresh.
A newly installed package gets a bounded grace period to start its own runtime;
transient startup timeouts are retried before Kora starts a fallback owned
server. Terminal success or failure replaces the current phase in the same
status area. When Kora starts, it checks this tab in the background after the
window opens: on-device answers count as ready when Ollama is running and the
model is installed. PowerShell readiness
does not gate local reasoning or the current C# built-ins. Scripts a model
writes run with the PowerShell 7 shown here; if it isn't ready they don't run.
Neither setup button grants permission to run a script: each script still asks
first.
The **GitHub Copilot CLI** card shows whether the CLI that runs GitHub Copilot is
installed, verified and a supported version. When it is missing, its menu offers
**Install GitHub Copilot CLI**, which installs GitHub's package for your Windows
account with Windows Package Manager. When an older verified 1.x CLI is installed,
the menu offers **Update GitHub Copilot CLI**, which runs that CLI's own update to
the latest stable release. Both explain what happens and run only after you select
**Install and verify**; Kora then checks the publisher (**GitHub, Inc.**) and
version before reporting it ready. A CLI that isn't signed by GitHub is never run,
even to update it. The same action is available under
[Accounts](#accounts) in Models. Setting up the CLI doesn't sign in or send anything.
The optional Kokoro speech provider is offered separately and is not a
required queued setup task.

## Readiness

Shows each dependency as Ready, Unavailable, or needing attention, with an
explanation. Status labels use readable text such as **Needs configuration**.
Readiness checks again each time you open it. Select **Refresh** in the page's
settings menu (the cog beside the heading) to check again while it is open, for example after installing
something outside Kora. Checking never opens the microphone.

Select **Open Windows microphone settings** to manage Kora's Windows microphone
permission without navigating through Windows Settings manually.

## Sessions: diagnostic queue controls retired

Normal **Settings > Sessions** no longer exposes diagnostic-only pending capacity, slots or waiting/running lifetime controls.
Former fixed-read settings commands report retirement without writing preferences or changing existing records.
Session retention and actual task/response policies remain separate ([settings](../src/Kora/SettingsWindow.axaml), [input boundary](../src/Kora.Application/ViewModels/MainViewModel.cs)).

Internal scheduler configuration remains validated, including malformed/unknown persisted-state refusal.
Retirement neither rewrites saved settings nor changes captured pending/active deadlines, automatically dispatches work or qualifies new execution paths ([configuration service](../src/Kora.Application/Configuration/SessionQueueConfigurationService.cs), [scheduler](../src/Kora.Application/Hosting/SessionQueueService.cs)).

## Where settings are stored

Device-local settings are written under:

`%LOCALAPPDATA%\Kora\Preferences`

They do not roam with documentation or user content. Reusable instructions,
prompts, skills and agent profiles have separate stores and review workflows;
they are not preference files. See [Customizations](customizations.md).
